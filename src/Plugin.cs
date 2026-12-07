using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Configuration;
using EFT.Communications;
using Comfort.Common;
using EFT;
using EFT.Ballistics;
using UnityEngine;

namespace BlackBox
{
    // EFT adapter: decides which worlds to record, turns players into Someone records for the
    // Recorder, and saves the finished Raid.
    [BepInPlugin("com.blackbox.recorder", "BlackBox Recorder", "0.1.0")]
    public class Plugin : BaseUnityPlugin
    {
        readonly Recorder rec = new Recorder();
        bool recording;
        GameWorld world, skipWorld;
        Player me;

        ConfigEntry<KeyboardShortcut> openLatest, openLibrary;
        ConfigEntry<bool> showToast, useBrowser;
        ViewerWindow viewer;

        void Awake()
        {
            openLatest = Config.Bind("Hotkeys", "Open latest replay", new KeyboardShortcut(KeyCode.F8), "Opens the replay viewer on your most recent raid; press again to close (outside raids only).");
            openLibrary = Config.Bind("Hotkeys", "Open replay library", new KeyboardShortcut(KeyCode.F8, KeyCode.LeftShift), "Opens the list of all your replays in the web browser (outside raids only).");
            showToast = Config.Bind("General", "Notify when saved", true, "Show an in-game notification when a replay is saved.");
            useBrowser = Config.Bind("General", "Open replays in browser", false, "Open replays in the web browser instead of the in-game viewer.");
            try { Library.Rebuild(Logger); }
            catch (Exception e) { Logger.LogWarning("BlackBox: library page not built: " + e.Message); }
            viewer = ViewerWindow.Create(Logger);
        }

        void Update()
        {
            var gw = Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance : null;
            var main = gw != null ? gw.MainPlayer : null;

            if (!recording)
            {
                if (viewer == null) { Logger.LogWarning("BlackBox: viewer was destroyed; creating a new one"); viewer = ViewerWindow.Create(Logger); }
                // Library first: Shift+F8 would otherwise also count as F8.
                if (openLibrary.Value.IsDown()) Library.Open(Library.IndexPath, Logger);
                else if (openLatest.Value.IsDown())
                {
                    if (viewer.IsOpen) viewer.Close();
                    else if (useBrowser.Value) Library.Open(Library.Latest(), Logger);
                    else viewer.Open();
                }
                if (main == null || gw == skipWorld || string.IsNullOrEmpty(gw.LocationId)) return;
                if (viewer.IsOpen) viewer.Close();   // a raid is starting
                if (string.Equals(gw.LocationId, "hideout", StringComparison.OrdinalIgnoreCase)) { skipWorld = gw; return; }
                try { Begin(gw, main); }
                catch (Exception e)
                {
                    // Never retry every frame: give up on this world until the next one.
                    Logger.LogError("BlackBox: could not start recording: " + e);
                    Player.OnPlayerDeadStatic -= OnDead;
                    main.BeingHitAction -= OnHit;
                    recording = false; world = null; me = null;
                    skipWorld = gw;
                }
                return;
            }
            if (gw == null || gw != world || main == null) { Finish(); return; }

            bool alive = me.HealthController != null && me.HealthController.IsAlive;
            rec.Tick(Time.time, alive ? Who(me) : null, Others);
        }

        IEnumerable<Someone> Others()
        {
            foreach (var other in world.AllAlivePlayersList)
                if (other != null) yield return Who(other);
        }

        void Begin(GameWorld gw, Player main)
        {
            world = gw; me = main;
            rec.Start(gw.LocationId, DateTime.Now.ToString("yyyy-MM-dd HH:mm"), Time.time, Who(main));
            recording = true;
            Player.OnPlayerDeadStatic += OnDead;
            main.BeingHitAction += OnHit;
            Logger.LogInfo("BlackBox: recording " + gw.LocationId);
        }

        void Finish()
        {
            Player.OnPlayerDeadStatic -= OnDead;
            if (me != null) me.BeingHitAction -= OnHit;
            var raid = rec.Finish(Time.time);
            recording = false; world = null; me = null;
            try
            {
                Writer.Save(raid, Info.Location, Logger);
                Library.Rebuild(Logger);
                if (showToast.Value)
                    NotificationManager.DisplayMessageNotification(
                        "BlackBox: replay saved (" + Library.MapName(raid.map) + ", " + (int)(raid.duration / 60) + " min). Press " + openLatest.Value + " to watch.",
                        ENotificationDurationType.Long, ENotificationIconType.Note, null);
            }
            catch (Exception e) { Logger.LogError("BlackBox: could not save replay: " + e); }
        }

        // --- events ---------------------------------------------------------

        void OnDead(Player victim, IPlayer killer, DamageInfo dmg, EBodyPart part)
        {
            if (!recording || victim == null) return;
            try
            {
                rec.Died(Time.time, Who(victim), killer != null ? Who(killer) : null, part.ToString(),
                    dmg.DamageType.ToString(), dmg.Weapon != null ? dmg.Weapon.TemplateId.ToString() : null);
            }
            catch (Exception e) { Logger.LogWarning("BlackBox: death event skipped: " + e.Message); }
        }

        void OnHit(DamageInfo dmg, EBodyPart part, float _)
        {
            if (!recording) return;
            try
            {
                var attacker = dmg.Player != null ? dmg.Player.iPlayer : null;
                var o = dmg.MasterOrigin;
                rec.Hit(Time.time, Who(me), attacker != null ? Who(attacker) : null, new[] { o.x, o.y, o.z }, part.ToString(),
                    dmg.DidBodyDamage > 0 ? dmg.DidBodyDamage : dmg.Damage, dmg.DamageType.ToString(),
                    dmg.Weapon != null ? dmg.Weapon.TemplateId.ToString() : null);
            }
            catch (Exception e) { Logger.LogWarning("BlackBox: hit event skipped: " + e.Message); }
        }

        // --- EFT player -> plain Someone ---------------------------------------

        static Someone Who(IPlayer p)
        {
            var prof = p.Profile;
            var pos = p.Position;
            var pl = p as Player;
            return new Someone
            {
                id = p.ProfileId,
                name = prof != null ? prof.Nickname : "?",
                side = prof != null ? prof.Side.ToString() : "?",
                role = prof != null && prof.Info != null && prof.Info.Settings != null ? prof.Info.Settings.Role.ToString() : "",
                level = prof != null && prof.Info != null ? prof.Info.Level : 0,
                ai = p.IsAI,
                x = pos.x, y = pos.y, z = pos.z,
                yaw = pl != null ? pl.Rotation.x : 0
            };
        }
    }
}
