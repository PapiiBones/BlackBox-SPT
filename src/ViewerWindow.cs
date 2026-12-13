using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx.Logging;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.UI;

namespace BlackBox
{
    // Full-screen in-game replay viewer. The map and markers live on a Unity UI canvas (that is what
    // can draw the vector map sprite); the side panel and bottom bar are immediate-mode GUI on top.
    class ViewerWindow : MonoBehaviour
    {
        const float PanelW = 380, BarH = 56;
        static readonly float[] Speeds = { 1, 5, 15, 60 };

        ManualLogSource log;
        GameObject root;
        RectTransform viewport, mapRect;
        Unity.VectorGraphics.SVGImage mapImage;   // not Image: Image drops the vector sprite's vertex colours and draws it all white
        Overlay overlay;

        Playback pb;
        string loadedJson;
        float now, zoom = 1;
        Vector2 pan, lastMouse;
        bool playing, dragging, showOthers;
        int speed = 2;
        Vector2 raidScroll, eventScroll;

        public bool IsOpen { get { return root != null && root.activeSelf; } }

        public static ViewerWindow Create(ManualLogSource log)
        {
            var go = new GameObject("BlackBoxViewer");
            DontDestroyOnLoad(go);
            var w = go.AddComponent<ViewerWindow>();
            w.log = log;
            w.Build();
            return w;
        }

        void Build()
        {
            root = new GameObject("Canvas");
            root.transform.SetParent(transform, false);
            var canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 32000;           // above every Tarkov menu
            root.AddComponent<GraphicRaycaster>();

            // Full-screen backdrop: also swallows clicks so nothing reaches the menu underneath.
            var bg = Child("Backdrop", root.transform).gameObject.AddComponent<Image>();
            bg.color = new Color32(0x0f, 0x13, 0x16, 0xff);
            Stretch(bg.rectTransform, 0, 0, 0, 0);

            viewport = Child("Viewport", root.transform);
            Stretch(viewport, PanelW, BarH, 0, 0);
            viewport.gameObject.AddComponent<RectMask2D>();

            mapRect = Child("Map", viewport);
            mapRect.anchorMin = mapRect.anchorMax = mapRect.pivot = new Vector2(0.5f, 0.5f);
            mapImage = mapRect.gameObject.AddComponent<Unity.VectorGraphics.SVGImage>();
            mapImage.raycastTarget = false;

            overlay = Child("Overlay", mapRect).gameObject.AddComponent<Overlay>();
            overlay.raycastTarget = false;
            Stretch(overlay.rectTransform, 0, 0, 0, 0);

            root.SetActive(false);
        }

        static RectTransform Child(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        static void Stretch(RectTransform r, float left, float bottom, float right, float top)
        {
            r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one;
            r.offsetMin = new Vector2(left, bottom); r.offsetMax = new Vector2(-right, -top);
        }

        // --- open / close / load ----------------------------------------------------

        public void Open()
        {
            Library.Rebuild(log);
            if (Library.Rows.Count == 0) { log.LogInfo("BlackBox: no replays yet"); return; }
            if (root == null)
            {
                // Something destroyed the canvas (seen after returning to the menu): build it again,
                // and reload so the new map image gets its sprite.
                log.LogWarning("BlackBox: viewer canvas was destroyed; rebuilding it");
                Build();
                pb = null;
            }
            root.SetActive(true);
            // Show the newest raid, unless nothing new was saved since last time: then resume where you were.
            string latest = Library.Rows[0].json;
            if (pb == null || latest != latestSeen) { latestSeen = latest; Load(latest); }
        }

        string latestSeen;

        public void Close() { playing = false; dragging = false; root.SetActive(false); }

        void Load(string json)
        {
            try
            {
                var raid = JsonConvert.DeserializeObject<Raid>(File.ReadAllText(json));
                MapTransform map = null;
                mapImage.enabled = false;
                var info = MapArt.Find(raid.map, BepInEx.Paths.GameRootPath, log);
                if (info != null)
                {
                    try
                    {
                        string svg = MapArt.SvgText(info);
                        map = MapArt.Transform(info, svg);
                        if (map != null) { mapImage.sprite = MapArt.Sprite(info, svg); mapImage.enabled = true; }
                    }
                    catch (Exception e) { log.LogWarning("BlackBox: map art not drawn: " + e.Message); map = null; }
                }
                pb = new Playback(raid, map ?? MapTransform.Fit(raid));
                loadedJson = json;
                zoom = 1; pan = Vector2.zero; playing = false;
                var death = pb.Events.FirstOrDefault(e => e.kind == "death");
                now = death != null ? Math.Max(0, death.t - 30) : 0;
            }
            catch (Exception e) { log.LogError("BlackBox: could not open replay " + Path.GetFileName(json) + ": " + e); }
        }

        // --- per frame ------------------------------------------------------------------

        void Update()
        {
            if (!IsOpen || pb == null) return;
            if (Input.GetKeyDown(KeyCode.Escape)) { Close(); return; }
            if (Input.GetKeyDown(KeyCode.Space)) TogglePlay();

            if (playing)
            {
                now += Time.unscaledDeltaTime * Speeds[speed];
                if (now >= pb.Raid.duration) { now = pb.Raid.duration; playing = false; }
            }

            // Zoom around the cursor and drag to pan, only over the map area.
            Vector2 mouse = Input.mousePosition;
            bool overMap = mouse.x > PanelW && mouse.y > BarH;
            var centre = new Vector2(PanelW + (Screen.width - PanelW) / 2f, BarH + (Screen.height - BarH) / 2f);
            float wheel = Input.mouseScrollDelta.y;
            if (overMap && wheel != 0)
            {
                float z = Mathf.Clamp(zoom * (wheel > 0 ? 1.2f : 1 / 1.2f), 1, 40);
                var c = mouse - centre;
                pan = c - (c - pan) * (z / zoom);
                zoom = z;
            }
            if (Input.GetMouseButtonDown(0) && overMap) dragging = true;
            if (!Input.GetMouseButton(0)) dragging = false;
            if (dragging) pan += mouse - lastMouse;
            lastMouse = mouse;

            // Fit the map into the viewport keeping its aspect, then apply zoom and pan.
            float vw = Screen.width - PanelW, vh = Screen.height - BarH, aspect = pb.Map.Aspect;
            float h = Math.Min(vw / aspect, vh) * 0.95f;
            mapRect.sizeDelta = new Vector2(h * aspect, h) * zoom;
            mapRect.anchoredPosition = pan;

            overlay.Show(pb.At(now, showOthers), pb.Path);
        }

        void TogglePlay()
        {
            playing = !playing;
            if (playing && now >= pb.Raid.duration) now = 0;
        }

        // --- side panel and bottom bar ---------------------------------------------------

        GUIStyle label, small, rowBtn, header;
        Texture2D panelTex;

        void Styles()
        {
            if (label != null) return;
            label = new GUIStyle(GUI.skin.label) { fontSize = 15, wordWrap = true, richText = true };
            label.normal.textColor = new Color32(0xd8, 0xdd, 0xe0, 0xff);
            small = new GUIStyle(label) { fontSize = 13 };
            header = new GUIStyle(label) { fontSize = 20, fontStyle = FontStyle.Bold };
            rowBtn = new GUIStyle(GUI.skin.button) { fontSize = 14, alignment = TextAnchor.MiddleLeft, wordWrap = true, richText = true };
            panelTex = new Texture2D(1, 1);
            panelTex.SetPixel(0, 0, new Color32(0x17, 0x1d, 0x21, 0xff));
            panelTex.Apply();
        }

        void OnGUI()
        {
            if (!IsOpen || pb == null) return;
            Styles();
            GUI.DrawTexture(new Rect(0, 0, PanelW, Screen.height), panelTex);
            GUI.DrawTexture(new Rect(0, Screen.height - BarH, Screen.width, BarH), panelTex);

            GUILayout.BeginArea(new Rect(12, 10, PanelW - 24, Screen.height - BarH - 20));
            GUILayout.BeginHorizontal();
            GUILayout.Label("BlackBox replays", header);
            if (GUILayout.Button("Close (Esc)", GUILayout.Width(100), GUILayout.Height(28))) Close();
            GUILayout.EndHorizontal();

            raidScroll = GUILayout.BeginScrollView(raidScroll, GUILayout.Height((Screen.height - BarH) * 0.3f));
            foreach (var r in Library.Rows)
            {
                string mark = r.json == loadedJson ? "<b>> </b>" : "";
                string colour = r.outcome == "Survived" ? "#81c784" : "#ef5350";
                if (GUILayout.Button(mark + "<b>" + r.map + "</b>  " + r.started + "  (" + r.minutes + " min)\n<color=" + colour + ">" + r.outcome + "</color>", rowBtn, GUILayout.Height(44)))
                    Load(r.json);
            }
            GUILayout.EndScrollView();

            GUILayout.Space(8);
            GUILayout.Label(pb.Verdict, label);
            showOthers = GUILayout.Toggle(showOthers, " Show other people's kills", small);
            GUILayout.Space(4);

            eventScroll = GUILayout.BeginScrollView(eventScroll);
            foreach (var e in pb.Events)
            {
                if (e.kind == "other" && !showOthers) continue;
                string col = e.t <= now ? "#5f6a71" : Colour(e.kind);
                if (GUILayout.Button("<color=#8a959c>" + Playback.Fmt(e.t) + "</color>  <color=" + col + ">" + e.text + "</color>", rowBtn))
                    now = Math.Max(0, e.t - 5);
            }
            GUILayout.EndScrollView();
            GUILayout.EndArea();

            float y = Screen.height - BarH + 12;
            if (GUI.Button(new Rect(12, y, 80, 32), playing ? "Pause" : "Play")) TogglePlay();
            if (GUI.Button(new Rect(98, y, 60, 32), Speeds[speed] + "x")) speed = (speed + 1) % Speeds.Length;
            float clockW = 140;
            now = GUI.HorizontalSlider(new Rect(172, y + 10, Screen.width - 172 - clockW - 360, 20), now, 0, pb.Raid.duration);
            GUI.Label(new Rect(Screen.width - clockW - 340, y + 4, clockW, 28), Playback.Fmt(now) + " / " + Playback.Fmt(pb.Raid.duration), label);
            GUI.Label(new Rect(Screen.width - 330, y + 6, 320, 28),
                "<color=#4fc3f7>you</color>  <color=#e57373>pmc</color>  <color=#ffb74d>scav</color>  <color=#ba68c8>boss</color>  <color=#f06292>raider</color>  <color=#9e9e9e>other</color>", small);
        }

        static string Colour(string kind)
        {
            switch (kind)
            {
                case "hit": return "#ff7043";
                case "kill": return "#ffd54f";
                case "death": return "#ef5350";
                default: return "#8a959c";
            }
        }
    }

    // Draws the replay markers (paths, dots, crosses, shot lines) over the map, in screen pixels so they
    // stay the same size when zoomed.
    class Overlay : MaskableGraphic
    {
        Frame frame;
        List<P2> path;

        static readonly Color Me = Hex(0x4fc3f7), Kill = Hex(0xffd54f), Death = Hex(0xef5350), HitC = Hex(0xff7043), Grey = Hex(0x9e9e9e);
        static readonly Dictionary<string, Color> Dots = new Dictionary<string, Color>
        {
            { "pmc", Hex(0xe57373) }, { "scav", Hex(0xffb74d) }, { "boss", Hex(0xba68c8) },
            { "raider", Hex(0xf06292) }, { "player", Me }, { "other", Grey }
        };

        static Color Hex(int rgb) { return new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255); }

        public void Show(Frame f, List<P2> p) { frame = f; path = p; SetVerticesDirty(); }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (frame == null) return;
            var r = rectTransform.rect;
            Func<P2, Vector2> at = p => new Vector2(r.xMin + p.x * r.width, r.yMax - p.y * r.height);

            var faint = Me; faint.a = 0.18f;
            for (int i = 1; i < path.Count; i++) Line(vh, at(path[i - 1]), at(path[i]), 2f, faint);
            for (int i = 1; i < frame.Walked && i < path.Count; i++) Line(vh, at(path[i - 1]), at(path[i]), 3f, Me);

            foreach (var s in frame.Shots) { var c = HitC; c.a = s.alpha; Line(vh, at(s.from), at(s.to), 2f, c); }

            foreach (var d in frame.Deaths)
            {
                var c = d.kind == "death" ? Death : d.kind == "kill" ? Kill : Grey;
                var p = at(d.at);
                float s = d.kind == "other" ? 5 : 9;
                Line(vh, p + new Vector2(-s, -s), p + new Vector2(s, s), 3f, c);
                Line(vh, p + new Vector2(-s, s), p + new Vector2(s, -s), 3f, c);
                if (d.hasFrom) Dashed(vh, at(d.from), p, 1.5f, c);
            }

            foreach (var b in frame.Bots)
            {
                Color c; if (!Dots.TryGetValue(b.kind, out c)) c = Grey;
                Disc(vh, at(b.at), 6.5f, Color.black);
                Disc(vh, at(b.at), 5f, c);
            }

            if (frame.HasMe)
            {
                Vector2 m = at(frame.Me), dir = at(frame.Heading) - m;
                if (dir.sqrMagnitude > 0.001f) Line(vh, m, m + dir.normalized * 18f, 2.5f, Me);
                Disc(vh, m, 8.5f, Color.black);
                Disc(vh, m, 7f, Me);
            }
        }

        static void Line(VertexHelper vh, Vector2 a, Vector2 b, float w, Color c)
        {
            Vector2 d = b - a;
            if (d.sqrMagnitude < 0.0001f) return;
            Vector2 n = new Vector2(-d.y, d.x).normalized * (w / 2);
            int i = vh.currentVertCount;
            vh.AddVert(a - n, c, Vector4.zero); vh.AddVert(a + n, c, Vector4.zero);
            vh.AddVert(b + n, c, Vector4.zero); vh.AddVert(b - n, c, Vector4.zero);
            vh.AddTriangle(i, i + 1, i + 2); vh.AddTriangle(i, i + 2, i + 3);
        }

        static void Dashed(VertexHelper vh, Vector2 a, Vector2 b, float w, Color c)
        {
            float len = Vector2.Distance(a, b), step = 6;
            Vector2 dir = (b - a) / Math.Max(len, 0.001f);
            for (float s = 0; s < len; s += step * 2) Line(vh, a + dir * s, a + dir * Math.Min(s + step, len), w, c);
        }

        static void Disc(VertexHelper vh, Vector2 c, float rad, Color col)
        {
            const int N = 12;
            int start = vh.currentVertCount;
            vh.AddVert(c, col, Vector4.zero);
            for (int k = 0; k < N; k++)
            {
                float a = k * Mathf.PI * 2 / N;
                vh.AddVert(c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * rad, col, Vector4.zero);
            }
            for (int k = 0; k < N; k++) vh.AddTriangle(start, start + 1 + k, start + 1 + (k + 1) % N);
        }
    }
}
