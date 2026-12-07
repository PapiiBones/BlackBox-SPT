# BlackBox glossary

**Raid** — one recorded match: map, start time, duration, the people seen, your path, bot positions, deaths and hits. Saved as-is into a replay.

**Replay** — a saved Raid on disk: a `.json` file plus a self-contained `.html` viewer page in `BlackBox\`.

**Recorder** — the module that builds a Raid from plain data (times, positions, names, events). Knows nothing about Unity or EFT; owns the people index and the sampling intervals.

**Someone** — a plain description of a player handed to the Recorder: id (ProfileId), name, side, role, level, whether AI, and position.

**Person** — a Someone as stored in a Raid (no position); its index in `Raid.people` is how deaths, hits and bot frames refer to it.

**Adapter (Plugin)** — the BepInEx plugin that reads GameWorld/Player, turns them into Someone records, decides which worlds to record (skips the hideout and failed worlds), and saves the finished Raid.