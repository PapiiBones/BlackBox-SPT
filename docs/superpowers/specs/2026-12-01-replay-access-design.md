# BlackBox: easier access to replays (design, short)

**Why:** replays land in `<SPT>\BlackBox\` and the user has to dig through Explorer to find them.

**Goals (all approved 2026-12-01):**
1. Toast when a raid's replay is saved: "BlackBox: replay saved (Ground Zero, 23 min). Press F8 to open." Uses the game's own `NotificationManager.DisplayMessageNotification`.
2. F8 opens the latest replay in the default browser; Shift+F8 opens the library page. Only outside a raid, so it never alt-tabs you mid-fight.
3. `BlackBox\index.html` library page, rebuilt after every save and at game start (so older raids appear). One row per raid: map, date, length, outcome (survived / killed by X), kills. Click to open.
4. Settings in the F12 Configuration Manager (bundled with SPT): both hotkeys, toast on/off.

**Non-goals:** in-game replay viewer, deleting replays from the game, server changes.

**Approaches considered:** (a) static index.html written by the plugin [picked: works offline, no server, double-clickable]; (b) a page that scans the folder with JS [browsers block file:// directory listing]; (c) in-game IMGUI list [more code, worse to read than the HTML].

**Builder calls:** browser is opened with Unity's `Application.OpenURL(file:///...)`. Outcome is "Survived" whenever you didn't die; the recorder can't tell extract from MIA.
