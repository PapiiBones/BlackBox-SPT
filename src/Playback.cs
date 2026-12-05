using System;
using System.Collections.Generic;
using System.Linq;

namespace BlackBox
{
    public struct P2 { public float x, y; public P2(float x, float y) { this.x = x; this.y = y; } }

    // Game (x, z) -> map fractions (0..1, y down). Dynamic Maps draws each map's art rotated by
    // CoordinateRotation, so rotate the game point the same way, then scale the rotated bounds
    // onto the image. Same maths as viewer.html.
    public class MapTransform
    {
        public float Aspect;   // map width / height
        double c, s, umin, umax, vmin, vmax;
        float x0, z1, size;    // fallback fit
        bool fitted;

        public static MapTransform FromBounds(float rotation, float minX, float minY, float maxX, float maxY, float width, float height)
        {
            double a = rotation * Math.PI / 180;
            var m = new MapTransform { Aspect = width / height, c = Math.Round(Math.Cos(a), 6), s = Math.Round(Math.Sin(a), 6) };
            var us = new List<double>(); var vs = new List<double>();
            foreach (var p in new[] { new[] { minX, minY }, new[] { maxX, maxY }, new[] { minX, maxY }, new[] { maxX, minY } })
            {
                double u, v; m.Rot(p[0], p[1], out u, out v); us.Add(u); vs.Add(v);
            }
            m.umin = us.Min(); m.umax = us.Max(); m.vmin = vs.Min(); m.vmax = vs.Max();
            return m;
        }

        // No map art: fit everything recorded into a plain square with 20 m of margin.
        public static MapTransform Fit(Raid raid)
        {
            var xs = raid.path.Select(p => p[1]).Concat(raid.bots.SelectMany(f => f.p.Select(q => q[1]))).ToList();
            var zs = raid.path.Select(p => p[3]).Concat(raid.bots.SelectMany(f => f.p.Select(q => q[3]))).ToList();
            if (xs.Count == 0) { xs.Add(0); zs.Add(0); }
            float x0 = xs.Min() - 20, x1 = xs.Max() + 20, z0 = zs.Min() - 20, z1 = zs.Max() + 20;
            return new MapTransform { Aspect = 1, fitted = true, x0 = x0, z1 = z1, size = Math.Max(x1 - x0, z1 - z0) };
        }

        void Rot(double x, double z, out double u, out double v) { u = x * c - z * s; v = x * s + z * c; }

        public P2 ToMap(float x, float z)
        {
            if (fitted) return new P2((x - x0) / size, (z1 - z) / size);
            double u, v; Rot(x, z, out u, out v);
            return new P2((float)((u - umin) / (umax - umin)), (float)((vmax - v) / (vmax - vmin)));
        }
    }

    public class ReplayEvent { public float t; public string kind, text; }   // kind: hit | kill | death | other
    public class Dot { public P2 at; public string kind, name; }
    public class Shot { public P2 from, to; public float alpha; }
    public class Mark { public P2 at, from; public bool hasFrom; public string kind; }

    // What to draw at one moment of the replay.
    public class Frame
    {
        public bool HasMe;
        public P2 Me, Heading;          // Heading: the point 10 m in front of you
        public int Walked;              // how many of Playback.Path you have walked so far
        public List<Dot> Bots = new List<Dot>();
        public List<Shot> Shots = new List<Shot>();
        public List<Mark> Deaths = new List<Mark>();
    }

    // Everything the in-game viewer needs from a Raid, without Unity. Ports viewer.html's playback.
    public class Playback
    {
        const float ShotFade = 4f;

        public readonly Raid Raid;
        public readonly MapTransform Map;
        public readonly List<P2> Path;
        public readonly List<ReplayEvent> Events = new List<ReplayEvent>();
        public readonly string Verdict;
        readonly Death myDeath;

        public Playback(Raid raid, MapTransform map)
        {
            Raid = raid; Map = map;
            Path = raid.path.Select(p => map.ToMap(p[1], p[3])).ToList();
            myDeath = raid.deaths.FirstOrDefault(d => d.victim == raid.me);

            foreach (var d in raid.deaths)
            {
                string kind = KindOf(d);
                string text = kind == "death" ? "You died: " + NameOf(d.killer)
                            : kind == "kill" ? "You killed " + NameOf(d.victim)
                            : NameOf(d.killer) + " killed " + NameOf(d.victim);
                string w = Weapon(d.weapon);
                Events.Add(new ReplayEvent { t = d.t, kind = kind, text = text + (w != null ? " (" + w + ", " + d.part + ")" : " (" + d.part + ")") });
            }
            foreach (var h in raid.hits)
            {
                int? m = Dist(h.at, h.from);
                Events.Add(new ReplayEvent { t = h.t, kind = "hit", text = "Hit by " + NameOf(h.by) + ": " + Math.Round(h.dmg) + " to " + h.part + (m != null ? ", " + m + " m" : "") });
            }
            Events = Events.OrderBy(e => e.t).ToList();
            Verdict = MakeVerdict();
        }

        public Frame At(float t, bool showOthers)
        {
            var f = new Frame();
            f.Walked = Raid.path.Count(p => p[0] <= t);

            float[] me = MeAt(t);
            if (me != null && !(myDeath != null && t > myDeath.t))
            {
                f.HasMe = true;
                f.Me = Map.ToMap(me[1], me[3]);
                double yaw = me[4] * Math.PI / 180;
                f.Heading = Map.ToMap(me[1] + (float)Math.Sin(yaw) * 10, me[3] + (float)Math.Cos(yaw) * 10);
            }

            var dead = new HashSet<int>(Raid.deaths.Where(d => d.t <= t).Select(d => d.victim));
            foreach (var q in BotsAt(t))
            {
                int who = (int)q[0];
                if (dead.Contains(who)) continue;
                f.Bots.Add(new Dot { at = Map.ToMap(q[1], q[3]), kind = Kind(Person(who)), name = NameOf(who) });
            }

            foreach (var h in Raid.hits)
            {
                if (h.from == null || h.t > t || h.t < t - ShotFade) continue;
                f.Shots.Add(new Shot { from = Map.ToMap(h.from[0], h.from[2]), to = Map.ToMap(h.at[0], h.at[2]), alpha = 1 - (t - h.t) / ShotFade });
            }

            foreach (var d in Raid.deaths)
            {
                if (d.t > t) continue;
                string kind = KindOf(d);
                if (kind == "other" && !showOthers) continue;
                var mark = new Mark { at = Map.ToMap(d.at[0], d.at[2]), kind = kind };
                if (kind != "other" && d.from != null) { mark.hasFrom = true; mark.from = Map.ToMap(d.from[0], d.from[2]); }
                f.Deaths.Add(mark);
            }
            return f;
        }

        // Dot colour category; same rules as viewer.html.
        public static string Kind(Person p)
        {
            if (p == null) return "other";
            if (!p.ai) return "player";
            string role = (p.role ?? "").ToLowerInvariant();
            if (role.StartsWith("boss") || role.StartsWith("follower") || role.StartsWith("sectant")) return "boss";
            if (role == "pmcbot" || role == "exusec" || role.StartsWith("arena")) return "raider";
            if (role.StartsWith("pmc") || p.side == "Usec" || p.side == "Bear") return "pmc";
            if (p.side == "Savage") return "scav";
            return "other";
        }

        public static string Fmt(float t)
        {
            t = Math.Max(0, t);
            return (int)(t / 60) + ":" + ((int)(t % 60)).ToString("00");
        }

        // --- helpers ----------------------------------------------------------

        string KindOf(Death d) { return d.victim == Raid.me ? "death" : d.killer == Raid.me ? "kill" : "other"; }

        Person Person(int i) { return i >= 0 && i < Raid.people.Count ? Raid.people[i] : null; }

        string NameOf(int i)
        {
            var p = Person(i);
            if (p == null) return "unknown";
            return p.ai && !string.IsNullOrEmpty(p.role) ? p.name + " (" + p.role + ")" : p.name;
        }

        string Weapon(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            string n; return Raid.names != null && Raid.names.TryGetValue(id, out n) ? n : "unknown weapon";
        }

        static int? Dist(float[] a, float[] b)
        {
            if (a == null || b == null) return null;
            double dx = a[0] - b[0], dy = a[1] - b[1], dz = a[2] - b[2];
            return (int)Math.Round(Math.Sqrt(dx * dx + dy * dy + dz * dz));
        }

        string MakeVerdict()
        {
            int kills = Raid.deaths.Count(d => d.killer == Raid.me && d.victim != Raid.me);
            if (myDeath == null)
                return "Survived (or left the raid). " + kills + " kill(s), " + Raid.hits.Count + " hit(s) taken.";
            var before = Raid.hits.Where(h => h.t >= myDeath.t - 10 && h.t <= myDeath.t).ToList();
            var shooters = before.Select(h => NameOf(h.by)).Distinct().ToList();
            string w = Weapon(myDeath.weapon);
            int? m = Dist(myDeath.at, myDeath.from);
            return "Killed at " + Fmt(myDeath.t) + " by " + NameOf(myDeath.killer) + (w != null ? " with " + w : "")
                 + " (" + myDeath.part + (m != null ? ", " + m + " m" : "") + "). In the last 10 s you took " + before.Count
                 + " hit(s), " + Math.Round(before.Sum(h => h.dmg)) + " damage, from "
                 + (shooters.Count > 0 ? string.Join(", ", shooters) : "no one recorded") + ".";
        }

        float[] MeAt(float t)
        {
            var p = Raid.path;
            if (p.Count == 0) return null;
            int i = p.FindIndex(q => q[0] > t);
            if (i == -1) return p[p.Count - 1];
            if (i == 0) return p[0];
            float[] a = p[i - 1], b = p[i];
            float f = (t - a[0]) / (b[0] - a[0]);
            return new[] { t, Lerp(a[1], b[1], f), Lerp(a[2], b[2], f), Lerp(a[3], b[3], f), b[4] };
        }

        List<float[]> BotsAt(float t)
        {
            var F = Raid.bots;
            if (F.Count == 0) return new List<float[]>();
            int i = F.FindIndex(fr => fr.t > t);
            if (i == -1) return F[F.Count - 1].p;
            if (i == 0) return F[0].p;
            BotFrame a = F[i - 1], b = F[i];
            float f = (t - a.t) / (b.t - a.t);
            var next = new Dictionary<int, float[]>();
            foreach (var q in b.p) next[(int)q[0]] = q;
            return a.p.Select(q =>
            {
                float[] n;
                return next.TryGetValue((int)q[0], out n) ? new[] { q[0], Lerp(q[1], n[1], f), Lerp(q[2], n[2], f), Lerp(q[3], n[3], f) } : q;
            }).ToList();
        }

        static float Lerp(float a, float b, float f) { return a + (b - a) * f; }
    }
}
