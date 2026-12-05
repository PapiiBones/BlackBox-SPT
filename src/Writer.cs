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
            var map = MapArt.Find(raid.map, root, log);
            if (map != null)
            {
                svg = MapArt.SvgText(map);
                mapCfg = new JObject { ["name"] = map.Name, ["rotation"] = map.Rotation, ["bounds"] = map.Bounds }.ToString(Formatting.None);
            }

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
