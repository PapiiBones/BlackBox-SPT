using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using BepInEx.Logging;
using Newtonsoft.Json.Linq;
using Unity.VectorGraphics;
using UnityEngine;

namespace BlackBox
{
    // One map's art as Dynamic Maps describes it: SVG file, rotation and game bounds of the default layer.
    public class MapInfo
    {
        public string Name, SvgPath;
        public float Rotation, MinX, MinY, MaxX, MaxY;
        public JToken Bounds;   // as written in the Dynamic Maps config, for viewer.html
    }

    // Finds map art in Dynamic Maps' folder (read-only; we never call its code) and turns it into
    // a Unity sprite the same way Dynamic Maps does.
    static class MapArt
    {
        public static MapInfo Find(string location, string gameRoot, ManualLogSource log)
        {
            string dm = Path.Combine(gameRoot, "BepInEx", "plugins", "mpstark-dynamicmaps");
            string maps = Path.Combine(dm, "Maps");
            if (!Directory.Exists(maps)) { log.LogWarning("BlackBox: Dynamic Maps not found; replay will have no map art"); return null; }

            foreach (var file in Directory.GetFiles(maps, "*.jsonc", SearchOption.AllDirectories))
            {
                JObject cfg;
                try { cfg = JObject.Parse(File.ReadAllText(file)); } catch { continue; }
                var names = cfg["MapInternalNames"] as JArray;
                if (names == null || !names.Any(n => string.Equals((string)n, location, StringComparison.OrdinalIgnoreCase))) continue;

                int level = (int?)cfg["DefaultLevel"] ?? 0;
                JObject layer = null;
                foreach (var prop in ((JObject)cfg["Layers"]).Properties())
                    if ((int?)prop.Value["Level"] == level) { layer = (JObject)prop.Value; break; }
                if (layer == null) return null;

                var b = layer["ImageBounds"] ?? cfg["Bounds"];
                return new MapInfo
                {
                    Name = (string)cfg["DisplayName"],
                    SvgPath = Path.Combine(dm, ((string)layer["ImagePath"]).Replace('/', Path.DirectorySeparatorChar)),
                    Rotation = (float?)cfg["CoordinateRotation"] ?? 0,
                    Bounds = b,
                    MinX = (float)b["Min"]["x"], MinY = (float)b["Min"]["y"],
                    MaxX = (float)b["Max"]["x"], MaxY = (float)b["Max"]["y"]
                };
            }
            log.LogWarning("BlackBox: no Dynamic Maps entry for " + location);
            return null;
        }

        // The <svg ...> element onwards (drops the XML prolog and comments before it).
        public static string SvgText(MapInfo info)
        {
            string text = File.ReadAllText(info.SvgPath);
            int start = text.IndexOf("<svg", StringComparison.OrdinalIgnoreCase);
            return start >= 0 ? text.Substring(start) : text;
        }

        static readonly Regex viewBoxRx = new Regex("viewBox\\s*=\\s*\"([^\"]+)\"", RegexOptions.IgnoreCase);

        public static MapTransform Transform(MapInfo info, string svg)
        {
            var m = viewBoxRx.Match(svg);
            if (!m.Success) return null;
            var vb = m.Groups[1].Value.Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(v => float.Parse(v, CultureInfo.InvariantCulture)).ToArray();
            if (vb.Length != 4) return null;
            return MapTransform.FromBounds(info.Rotation, info.MinX, info.MinY, info.MaxX, info.MaxY, vb[2], vb[3]);
        }

        // Building a sprite from a big SVG takes a moment, so keep one per map for the session.
        static readonly Dictionary<string, Sprite> sprites = new Dictionary<string, Sprite>();

        public static Sprite Sprite(MapInfo info, string svg)
        {
            Sprite s;
            if (sprites.TryGetValue(info.SvgPath, out s)) return s;
            SVGParser.SceneInfo scene;
            using (var r = new StringReader(svg)) scene = SVGParser.ImportSVG(r, 0f, 1f, 0, 0, false);
            var opts = new VectorUtils.TessellationOptions { StepDistance = 10f, MaxCordDeviation = 0.5f, MaxTanAngleDeviation = 0.1f, SamplingStepSize = 0.01f };
            var geoms = VectorUtils.TessellateScene(scene.Scene, opts, scene.NodeOpacity);
            // Sprite rect = the SVG viewport, so the sprite's edges match the viewBox that MapTransform uses.
            s = VectorUtils.BuildSprite(geoms, scene.SceneViewport, 1f, VectorUtils.Alignment.TopLeft, Vector2.zero, 128, true);
            sprites[info.SvgPath] = s;
            return s;
        }
    }
}
