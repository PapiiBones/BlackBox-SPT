using System;
using System.Collections.Generic;

namespace BlackBox
{
    // Builds a Raid from plain data. Knows nothing about Unity or EFT, so it can be driven by tests.
    // Usage: Start, then Tick every frame plus Died/Hit as they happen, then Finish.
    public class Recorder
    {
        const float PlayerInterval = 1f;   // seconds between samples of your position
        const float BotInterval = 2f;      // seconds between samples of everyone else

        Raid raid;
        string meId;
        float startTime, nextPlayer, nextBot;
        readonly Dictionary<string, int> ids = new Dictionary<string, int>();

        public void Start(string map, string started, float now, Someone me)
        {
            raid = new Raid { map = map, started = started };
            ids.Clear();
            startTime = now; nextPlayer = 0; nextBot = 0;
            meId = me.id;
            raid.me = Index(me);
        }

        // me is null while you are dead; others is only called when a bot sample is due.
        public void Tick(float now, Someone me, Func<IEnumerable<Someone>> others)
        {
            float t = now - startTime;
            if (t >= nextPlayer && me != null)
            {
                nextPlayer = t + PlayerInterval;
                raid.path.Add(new[] { R(t), R(me.x), R(me.y), R(me.z), R(me.yaw) });
            }
            if (t >= nextBot)
            {
                nextBot = t + BotInterval;
                var frame = new List<float[]>();
                foreach (var o in others())
                {
                    if (o == null || o.id == meId) continue;
                    frame.Add(new[] { Index(o), R(o.x), R(o.y), R(o.z) });
                }
                raid.bots.Add(new BotFrame { t = R(t), p = frame });
            }
        }

        public void Died(float now, Someone victim, Someone killer, string part, string cause, string weapon)
        {
            raid.deaths.Add(new Death
            {
                t = R(now - startTime),
                victim = Index(victim),
                killer = killer != null ? Index(killer) : -1,
                part = part, cause = cause, weapon = weapon,
                at = Pos(victim),
                from = killer != null ? Pos(killer) : null
            });
        }

        // from: where the shot came from (null if unknown).
        public void Hit(float now, Someone me, Someone attacker, float[] from, string part, float dmg, string cause, string weapon)
        {
            raid.hits.Add(new Hit
            {
                t = R(now - startTime),
                by = attacker != null ? Index(attacker) : -1,
                dmg = R(dmg),
                part = part, cause = cause, weapon = weapon,
                at = Pos(me),
                from = attacker != null && from != null ? new[] { R(from[0]), R(from[1]), R(from[2]) } : null
            });
        }

        public Raid Finish(float now)
        {
            raid.duration = R(now - startTime);
            var done = raid;
            raid = null; ids.Clear();
            return done;
        }

        int Index(Someone p)
        {
            int idx;
            if (ids.TryGetValue(p.id, out idx)) return idx;
            idx = raid.people.Count;
            ids[p.id] = idx;
            raid.people.Add(new Person { name = p.name, side = p.side, role = p.role, level = p.level, ai = p.ai });
            return idx;
        }

        static float[] Pos(Someone p) { return new[] { R(p.x), R(p.y), R(p.z) }; }
        static float R(float v) { return (float)Math.Round(v, 1); }
    }

    // A player as the adapter hands it over: identity plus current position.
    public class Someone { public string id, name, side, role; public int level; public bool ai; public float x, y, z, yaw; }

    // --- recorded data, serialised as-is into the replay --------------------

    public class Raid
    {
        public string map, started;
        public float duration;
        public int me;
        public List<Person> people = new List<Person>();
        public List<float[]> path = new List<float[]>();          // [t, x, y, z, yaw]
        public List<BotFrame> bots = new List<BotFrame>();
        public List<Death> deaths = new List<Death>();
        public List<Hit> hits = new List<Hit>();
        public Dictionary<string, string> names = new Dictionary<string, string>();
    }
    public class Person { public string name, side, role; public int level; public bool ai; }
    public class BotFrame { public float t; public List<float[]> p; }       // p: [personIndex, x, y, z]
    public class Death { public float t; public int victim, killer; public string part, cause, weapon; public float[] at, from; }
    public class Hit { public float t; public int by; public float dmg; public string part, cause, weapon; public float[] at, from; }
}
