# BlackBox Recorder

A flight recorder for your raids. BlackBox quietly records every raid and, when it ends, saves a replay you can open in any browser: your route on the map, every bot's movement, every kill, every hit you took and where it came from, and a plain-language verdict on how you died.

## Features

- Records your position every second and every other player/bot every 2 seconds
- Logs every death on the map (killer, weapon, body part) and every hit you take, including where the shooter stood
- Writes one self-contained `.html` replay per raid to `<SPT folder>\BlackBox\`; double-click to open, no server or internet needed
- Timeline with play/pause, 1–60x speed, scrubbing, and a clickable event list
- Shot lines from the shooter to you, kill/death markers, colour-coded bots (PMC, scav, boss, raider)
- "Verdict" panel: who killed you, with what, from how far, and how many hits you took in the last 10 seconds
- Pan (drag) and zoom (scroll) on the map

## Requirements

- SPT 4.1.6
- [Dynamic Maps](https://sp-mod.com) (for the map art; without it the replay still works on a blank background)

## Install

Close the game and server, then extract the zip into your SPT folder (the one with `EscapeFromTarkov.exe`). You should end up with `BepInEx\plugins\BlackBox\BlackBox.dll` and `viewer.html` next to it.

## Notes

- Client-only. Does not touch your profile or the server.
- The replay shows the map's default floor. Multi-floor buildings are drawn flat.
- Fika is untested.

## Building from source

Needs PowerShell 7 (its bundled Roslyn compiler is used, no .NET SDK required) and an SPT 4.1.6 install for the reference DLLs:

```powershell
pwsh -File build.ps1 -Spt "C:\path\to\SPT"            # builds out\BlackBox.dll
pwsh -File build.ps1 -Spt "C:\path\to\SPT" -Install   # also copies it into BepInEx\plugins\BlackBox
pwsh -File test\make-sample.ps1 -Spt "C:\path\to\SPT" # builds a replay from fake data to check the viewer
```

## License

MIT. Map art is loaded at runtime from your own Dynamic Maps install and is not included in this mod.
