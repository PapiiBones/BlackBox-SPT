# In-game replay viewer

**Why:** the user doesn't want to alt-tab out of Tarkov to watch a BlackBox replay. Today F8 / Shift+F8 open the HTML replay or library in the web browser.

**Goal:** watch any saved raid inside Tarkov, from the menus, with the same information as the browser viewer.

**Non-goals:** watching during a raid; changing what gets recorded or the replay file format; removing the browser viewer (the `.html` replays and `index.html` keep being written).

**Anti-goals:** clicks leaking through to the Tarkov menu underneath; breaking when Dynamic Maps updates.

## Approaches

- **A. BlackBox's own window (chosen by the user).** Full-screen overlay drawn by BlackBox; map art loaded from Dynamic Maps' SVG files the same way Dynamic Maps does it.
- B. A replay mode inside Dynamic Maps' map screen. Rejected: depends on another mod's internals and that screen only exists in raid.

## Design

**Controls.** Outside raids, F8 opens the viewer on your latest raid; Esc or F8 closes it. Shift+F8 still opens the browser library. A config toggle "Open replays in browser" (default off) restores the old F8 behaviour. The save notification says "Press F8 to watch".

**Layout.** Map fills the screen. Left panel: list of saved raids (map, date, outcome; click to load) and, below it, the selected raid's verdict and event list (click an event to jump 5 s before it). Bottom bar: Play/Pause, speed (1×, 4×, 16×, 64×), timeline slider, clock. Space toggles play. Mouse wheel zooms around the cursor; drag pans.

```
+-------------------+----------------------------------------------+
| Raids             |                                              |
|  Customs 12-01 ✕  |              map (pan / zoom)                |
|  Reserve 12-01 ✓  |     your path, bots by colour, kills ✕,      |
| ----------------- |     your death ✕, shot lines (fade 4 s)      |
| Killed by X (AK)  |                                              |
| 03:12 hit by X    |                                              |
| 03:15 you died    |                                              |
+-------------------+----------------------------------------------+
| ▶  16×  |=========o-----------------------------|  12:40 / 31:05 |
+------------------------------------------------------------------+
```

Same colours and rules as the browser viewer: you (light blue, with heading), PMC, scav, boss, raider, other player; dead people disappear; others' kills hidden by default with a toggle.

## Modules

- **Playback** (plain C#, no Unity): built from a `Raid` and the map transform. `At(t)` returns where you are, who is alive and where, which shot lines and death marks are visible; also the event list and verdict. Ports the browser viewer's `meAt`/`botsAt`/`classify`/verdict logic. Tested from `test/playback-tests.ps1` like the Recorder.
- **MapArt**: finds the Dynamic Maps entry for a map id (moved out of `Writer.FindMap`, which both the browser writer and the viewer then use), parses the SVG with `Unity.VectorGraphics` (ImportSVG → TessellateScene → BuildSprite, as Dynamic Maps does) and caches one sprite per map. Gives the game (x, z) → map transform (rotation + bounds, same maths as `viewer.html`).
- **ViewerWindow**: a Unity UI canvas above the menus (blocks clicks beneath) with the map sprite and one custom drawn layer for all markers and lines; side panel and bottom bar drawn with Unity's immediate-mode GUI.

## Builder's calls

- Maps without Dynamic Maps art fall back to a plain dark square fitted to the recorded positions, like the browser viewer.
- The viewer reads the `.json` files already saved next to each replay; Library supplies the raid list.
- What can't be checked outside the game: the map art alignment and the UI itself. Logic is covered by tests; the user checks the look in game.
