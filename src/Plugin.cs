using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using Comfort.Common;
using EFT;
using EFT.Ballistics;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace BlackBox
{
    [BepInPlugin("com.blackbox.recorder", "BlackBox Recorder", "0.1.0")]
    public class Plugin : BaseUnityPlugin
    {
        const float PlayerInterval = 1f;   // seconds between samples of your position
        const float BotInterval = 2f;      // seconds between samples of everyone else

        Raid raid;
        GameWorld world, skipWorld;
        Player me;
        float startTime, nextPlayer, nextBot;

        void Update()
        {
            var gw = Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance : null;
            var main = gw != null ? gw.MainPlayer : null;

            if (raid == null)
            {
                if (main == null || gw == skipWorld || string.IsNullOrEmpty(gw.LocationId)) return;
                if (string.Equals(gw.LocationId, "hideout", StringComparison.OrdinalIgnoreCase)) { skipWorld = gw; return; }
                try { Begin(gw, main); }
                catch (Exception e)
                {
                    // Never retry every frame: give up on this world until the next one.
                    Logger.LogError("BlackBox: could not start recording: " + e);
                    Player.OnPlayerDeadStatic -= OnDead;
                    main.BeingHitAction -= OnHit;
                    raid = null; world = null; me = null; ids.Clear();
                    skipWorld = gw;
                }
                return;
            }
            if (gw == null || gw != world || main == null) { Finish(); return; }

            float t = Time.time - startTime;
            if (t >= nextPlayer && me.HealthController != null && me.HealthController.IsAlive)
            {
                nextPlayer = t + PlayerInterval;
                var p = me.Position;
                raid.path.Add(new[] { R(t), R(p.x), R(p.y), R(p.z), R(me.Rotation.x) });
            }
            if (t >= nextBot)
            {
                nextBot = t + BotInterval;
                var frame = new List<float[]>();
                foreach (var other in world.AllAlivePlayersList)
                {
                    if (other == null || other == me) continue;
                    int idx = Who(other);
                    var p = other.Position;
                    frame.Add(new[] { idx, R(p.x), R(p.y), R(p.z) });
                }
                raid.bots.Add(new BotFrame { t = R(t), p = frame });
            }
        }

        void Begin(GameWorld gw, Player main)
        {
            world = gw; me = main;
            startTime = Time.time; nextPlayer = 0; nextBot = 0;
            raid = new Raid { map = gw.LocationId, started = DateTime.Now.ToString("yyyy-MM-dd HH:mm") };
            raid.me = Who(main);   // Who() adds to raid.people, so raid must exist first
            Player.OnPlayerDeadStatic += OnDead;
            main.BeingHitAction += OnHit;
            Logger.LogInfo("BlackBox: recording " + raid.map);
        }

        void Finish()
        {
            Player.OnPlayerDeadStatic -= OnDead;
            if (me != null) me.BeingHitAction -= OnHit;
            raid.duration = R(Time.time - startTime);
            try { Writer.Save(raid, Info.Location, Logger); }
            catch (Exception e) { Logger.LogError("BlackBox: could not save replay: " + e); }
            raid = null; world = null; me = null; ids.Clear();
        }

        // --- events ---------------------------------------------------------

        void OnDead(Player victim, IPlayer killer, DamageInfo dmg, EBodyPart part)
        {
            if (raid == null || victim == null) return;
            try
            {
                var vp = victim.Position;
                var ev = new Death
                {
                    t = R(Time.time - startTime),
                    victim = Who(victim),
                    killer = killer != null ? Who(killer) : -1,
                    part = part.ToString(),
                    cause = dmg.DamageType.ToString(),
                    weapon = dmg.Weapon != null ? dmg.Weapon.TemplateId.ToString() : null,
                    at = new[] { R(vp.x), R(vp.y), R(vp.z) }
                };
                if (killer != null) { var kp = killer.Position; ev.from = new[] { R(kp.x), R(kp.y), R(kp.z) }; }
                raid.deaths.Add(ev);
            }
            catch (Exception e) { Logger.LogWarning("BlackBox: death event skipped: " + e.Message); }
        }

        void OnHit(DamageInfo dmg, EBodyPart part, float _)
        {
            if (raid == null) return;
            try
            {
                var attacker = dmg.Player != null ? dmg.Player.iPlayer : null;
                var mp = me.Position;
                raid.hits.Add(new Hit
                {
                    t = R(Time.time - startTime),
                    by = attacker != null ? Who(attacker) : -1,
                    part = part.ToString(),
                    dmg = R(dmg.DidBodyDamage > 0 ? dmg.DidBodyDamage : dmg.Damage),
                    cause = dmg.DamageType.ToString(),
                    weapon = dmg.Weapon != null ? dmg.Weapon.TemplateId.ToString() : null,
                    at = new[] { R(mp.x), R(mp.y), R(mp.z) },
                    from = attacker != null ? new[] { R(dmg.MasterOrigin.x), R(dmg.MasterOrigin.y), R(dmg.MasterOrigin.z) } : null
                });
            }
            catch (Exception e) { Logger.LogWarning("BlackBox: hit event skipped: " + e.Message); }
        }

        // --- who's who ------------------------------------------------------

        readonly Dictionary<string, int> ids = new Dictionary<string, int>();

        int Who(IPlayer p)
        {
            int idx;
            if (ids.TryGetValue(p.ProfileId, out idx)) return idx;
            idx = raid.people.Count;
            ids[p.ProfileId] = idx;
            var prof = p.Profile;
            raid.people.Add(new Person
            {
                name = prof != null ? prof.Nickname : "?",
                side = prof != null ? prof.Side.ToString() : "?",
                role = prof != null && prof.Info != null && prof.Info.Settings != null ? prof.Info.Settings.Role.ToString() : "",
                level = prof != null && prof.Info != null ? prof.Info.Level : 0,
                ai = p.IsAI
            });
            return idx;
        }

        static float R(float v) { return (float)Math.Round(v, 1); }
    }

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
