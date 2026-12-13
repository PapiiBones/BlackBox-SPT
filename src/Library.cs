using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using BepInEx.Logging;
using Newtonsoft.Json;
using UnityEngine;

namespace BlackBox
{
    // Builds BlackBox\index.html (one row per saved raid) and opens replays in the browser.
    static class Library
    {
        static string Dir { get { return Path.Combine(BepInEx.Paths.GameRootPath, "BlackBox"); } }
        public static string IndexPath { get { return Path.Combine(Dir, "index.html"); } }

        public class Row { public string file, json, map, started, outcome; public int minutes, kills; }

        // Newest first; refreshed by Rebuild. The in-game viewer lists these.
        public static List<Row> Rows = new List<Row>();

        // Parsing a replay's JSON is the slow part, so each file is read once per game session.
        static readonly Dictionary<string, Row> cache = new Dictionary<string, Row>();

        public static void Rebuild(ManualLogSource log)
        {
            if (!Directory.Exists(Dir)) return;
            var rows = new List<Row>();
            foreach (var json in Directory.GetFiles(Dir, "*.json"))
            {
                string html = Path.ChangeExtension(json, ".html");
                if (!File.Exists(html)) continue;
                Row row;
                if (!cache.TryGetValue(json, out row))
                {
                    try { row = Summarise(JsonConvert.DeserializeObject<Raid>(File.ReadAllText(json)), Path.GetFileName(html)); }
                    catch (Exception e) { log.LogWarning("BlackBox: skipped " + Path.GetFileName(json) + ": " + e.Message); continue; }
                    row.json = json;
                    cache[json] = row;
                }
                rows.Add(row);
            }
            // File names start with yyyy-MM-dd_HH-mm-ss, so name order is time order.
            rows.Sort((a, b) => string.CompareOrdinal(b.file, a.file));
            Rows = rows;
            File.WriteAllText(IndexPath, Page(rows));
        }

        static Row Summarise(Raid r, string file)
        {
            var row = new Row
            {
                file = file,
                map = MapName(r.map),
                started = r.started,
                minutes = (int)(r.duration / 60),
                kills = r.deaths.Count(d => d.killer == r.me && d.victim != r.me),
                outcome = "Survived"
            };
            var mine = r.deaths.FirstOrDefault(d => d.victim == r.me);
            if (mine != null)
            {
                string who = mine.killer >= 0 && mine.killer < r.people.Count && mine.killer != r.me ? r.people[mine.killer].name : null;
                string gun;
                if (mine.weapon == null || !r.names.TryGetValue(mine.weapon, out gun)) gun = null;
                row.outcome = who == null ? "Died (" + mine.cause + ")" : "Killed by " + who + (gun != null ? " with " + gun : "");
            }
            return row;
        }

        static string Page(List<Row> rows)
        {
            var sb = new StringBuilder();
            sb.Append(@"<!doctype html><html><head><meta charset=""utf-8""><title>BlackBox replays</title><style>
body{background:#14161a;color:#d8dbe0;font:14px system-ui,sans-serif;margin:0;padding:24px}
h1{font-size:20px;margin:0 0 4px}p{color:#8a919c;margin:0 0 16px}
table{border-collapse:collapse;width:100%;max-width:960px}
th{text-align:left;color:#8a919c;font-weight:500;border-bottom:1px solid #2a2e35;padding:8px}
td{padding:8px;border-bottom:1px solid #1f2228}tr:hover td{background:#1c1f25}
a{color:#7fb4ff;text-decoration:none}.dead{color:#ff7a6b}.ok{color:#7ad48a}.n{text-align:right}
</style></head><body><h1>BlackBox replays</h1><p>");
            sb.Append(rows.Count).Append(rows.Count == 1 ? " raid" : " raids").Append(". Click a map to open its replay.</p>");
            sb.Append("<table><tr><th>Map</th><th>Date</th><th class=n>Length</th><th class=n>Kills</th><th>Outcome</th></tr>");
            foreach (var r in rows)
            {
                sb.Append("<tr><td><a href=\"").Append(Uri.EscapeDataString(r.file)).Append("\">").Append(E(r.map)).Append("</a></td>")
                  .Append("<td>").Append(E(r.started)).Append("</td>")
                  .Append("<td class=n>").Append(r.minutes).Append(" min</td>")
                  .Append("<td class=n>").Append(r.kills).Append("</td>")
                  .Append("<td class=").Append(r.outcome == "Survived" ? "ok" : "dead").Append(">").Append(E(r.outcome)).Append("</td></tr>");
            }
            sb.Append("</table></body></html>");
            return sb.ToString();
        }

        static string E(string s) { return WebUtility.HtmlEncode(s ?? ""); }

        public static string Latest()
        {
            if (!Directory.Exists(Dir)) return null;
            return Directory.GetFiles(Dir, "*.html")
                .Where(f => !string.Equals(Path.GetFileName(f), "index.html", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(f => Path.GetFileName(f), StringComparer.Ordinal)
                .FirstOrDefault();
        }

        public static void Open(string path, ManualLogSource log)
        {
            if (path == null || !File.Exists(path)) { log.LogInfo("BlackBox: no replays yet"); return; }
            Application.OpenURL(new Uri(path).AbsoluteUri);
        }

        static readonly Dictionary<string, string> maps = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "bigmap", "Customs" }, { "factory4_day", "Factory" }, { "factory4_night", "Factory (night)" },
            { "Interchange", "Interchange" }, { "laboratory", "The Lab" }, { "Labyrinth", "Labyrinth" },
            { "Lighthouse", "Lighthouse" }, { "RezervBase", "Reserve" }, { "Shoreline", "Shoreline" },
            { "Sandbox", "Ground Zero" }, { "Sandbox_high", "Ground Zero" }, { "TarkovStreets", "Streets" },
            { "Woods", "Woods" }
        };

        public static string MapName(string id) { string n; return id != null && maps.TryGetValue(id, out n) ? n : id; }
    }
}
