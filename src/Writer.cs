using System;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Logging;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace BlackBox
{
    static class Writer
    {
        public static void Save(Raid raid, string pluginDll, ManualLogSource log)
        {
            string root = BepInEx.Paths.GameRootPath;
            string outDir = Path.Combine(root, "BlackBox");
            Directory.CreateDirectory(outDir);
            string stamp = DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss") + "_" + raid.map;

            FillWeaponNames(raid, root, log);
            string data = JsonConvert.SerializeObject(raid);
            File.WriteAllText(Path.Combine(outDir, stamp + ".json"), data);

            string mapCfg = "null", svg = "";
            FindMap(raid.map, root, log, ref mapCfg, ref svg);

            string template = File.ReadAllText(Path.Combine(Path.GetDirectoryName(pluginDll), "viewer.html"));
            string html = template
                .Replace("/*BB_DATA*/null", Script(data))
                .Replace("/*BB_MAP*/null", Script(mapCfg))
                .Replace("<!--BB_SVG-->", svg);
            string file = Path.Combine(outDir, stamp + ".html");
            File.WriteAllText(file, html);
            log.LogInfo("BlackBox: replay saved to " + file);
        }

        // JSON goes inside a <script> block, so "</" must not close it early.
        static string Script(string json) { return json.Replace("</", "<\\/"); }

        static void FindMap(string location, string root, ManualLogSource log, ref string mapCfg, ref string svg)
        {
            string dm = Path.Combine(root, "BepInEx", "plugins", "mpstark-dynamicmaps");
            string maps = Path.Combine(dm, "Maps");
            if (!Directory.Exists(maps)) { log.LogWarning("BlackBox: Dynamic Maps not found; replay will have no map art"); return; }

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
                if (layer == null) return;

                string svgPath = Path.Combine(dm, ((string)layer["ImagePath"]).Replace('/', Path.DirectorySeparatorChar));
                string text = File.ReadAllText(svgPath);
                int start = text.IndexOf("<svg", StringComparison.OrdinalIgnoreCase);
                svg = start >= 0 ? text.Substring(start) : text;

                mapCfg = new JObject
                {
                    ["name"] = cfg["DisplayName"],
                    ["rotation"] = cfg["CoordinateRotation"] ?? 0,
                    ["bounds"] = layer["ImageBounds"] ?? cfg["Bounds"]
                }.ToString(Formatting.None);
                return;
            }
            log.LogWarning("BlackBox: no Dynamic Maps entry for " + location);
        }

        static void FillWeaponNames(Raid raid, string root, ManualLogSource log)
        {
            var ids = raid.deaths.Select(d => d.weapon).Concat(raid.hits.Select(h => h.weapon))
                .Where(w => !string.IsNullOrEmpty(w)).Distinct().ToList();
            if (ids.Count == 0) return;
            string locale = Path.Combine(root, "SPT_Runtime", "SPT_Data", "database", "locales", "global", "en.json");
            if (!File.Exists(locale)) return;
            try
            {
                var all = JObject.Parse(File.ReadAllText(locale));
                foreach (var id in ids)
                {
                    var name = (string)all[id + " ShortName"] ?? (string)all[id + " Name"];
                    if (name != null) raid.names[id] = name;
                }
            }
            catch (Exception e) { log.LogWarning("BlackBox: weapon names unavailable: " + e.Message); }
        }
    }
}
