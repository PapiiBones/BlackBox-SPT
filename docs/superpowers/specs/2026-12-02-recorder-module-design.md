# Recorder module (refactor)

**Why:** `Plugin.cs` mixed the Unity frame loop, the recording state and the people index. The 0.1.0 bug (690k NullReferenceExceptions) came from a hidden ordering rule between the last two, and nothing could test it without launching Tarkov.

**Goal:** move recording into a `Recorder` module that takes plain data and can be tested without the game. `Plugin` becomes the EFT adapter. Non-goals: changing the replay format, the viewer or the library (see candidate #2, ReplayStore, for later).

**Approaches considered:** (a) Recorder decides when to sample and receives other players lazily (chosen); (b) adapter keeps the sampling timers and the Recorder only stores (rejected: sampling intervals are recording rules and would stay untestable).

**Decisions (agreed 2026-12-02):**
- Adapter turns each player into `Someone { id, name, side, role, level, ai, x, y, z }`; the Recorder owns the id → index map.
- Adapter passes `Time.time`; the Recorder keeps the start time.
- Interface: `Start(map, started, now, me)` · `Tick(now, me, () => others)` · `Died(now, victim, killer, part, cause, weapon)` · `Hit(now, me, attacker, from, part, dmg, cause, weapon)` · `Finish(now) → Raid`.
- World selection (skip hideout, skip failed worlds, no per-frame retry), saving, library rebuild and the notification stay in `Plugin`.
- `Raid`/`Person`/`BotFrame`/`Death`/`Hit` move into `Recorder.cs`.
- Tests: `test/recorder-tests.ps1` loads the built DLL and drives the Recorder; the first test reproduces the 0.1.0 bug.
