# Branchworks · Morning Local

An observer-only Windows railway pilot in Godot 4 .NET and C#. Start at
08:00 at Knapford. Watch **Thomas** take **Annie** and **Clarabel** through Dryaw,
Toryreck, Elsbridge and Hackenbeck to Ffarquhar. The crew detaches the
coaches, runs round the loop, pushes two stone-loaded Troublesome Trucks to the delivery
siding and stables. The service then rests; restart for another run.

The timetable uses the same roster as the catalogue. The vehicles are
original faceless primitives on an estimated alignment.
One world unit is one metre; track gauge is 1,435 mm. See
[sources and estimates](docs/SOURCES_AND_PROVENANCE.md).

## Build and run

Use the [Microsoft .NET SDK](https://dotnet.microsoft.com/download) and
[Godot 4.8 stable .NET for Windows x64](https://github.com/godotengine/godot/releases/tag/4.8-stable).
The core, tests and runner use net8.0 (verified SDK 8.0.428). Godot 4.8
requires **.NET 10** (verified SDK 10.0.405, Godot.NET.Sdk 4.8.0).
Install both SDKs side by side; the standard non-.NET editor will not work.
From the repository root in PowerShell:

```powershell
dotnet build .\SodorSim.sln
dotnet test .\SodorSim.sln
dotnet run --project .\tools\SodorSim.Headless -- 1
dotnet build .\godot\SodorPilot.csproj
$editor = (Get-Command Godot_v4.8-stable_mono_win64_console.exe).Source
& $editor --headless --path godot --editor --quit-after 180
& $editor --path godot
```

Put the editor directory on PATH or assign `$editor` its full path.
Alternatively import `godot/project.godot` into the .NET editor and press
F5. Keep `data` and `data_packs` alongside `godot`. The runner argument is
simulation hours. It prints actual arrivals, deviation in seconds, boiler
range, conflicts and memories. One hour or more requires both jobs complete.
For a quick accelerated smoke test:

```powershell
& $editor --headless --path godot --fixed-fps 30 --quit-after 850 -- --rate 64
```

For a desktop capture on frame 150, run
`& $editor --path godot --fixed-fps 60 -- --screenshot (Join-Path $PWD 'pilot.png')`.

## Camera and time

| Input | Action |
|---|---|
| F1 | Fly freely from the current shot |
| WASD, Q/E, hold RMB | Move, descend/ascend, look around |
| Shift / Ctrl, wheel | Fast / slow, adjust base speed |
| F2 | Automatic cinematic shots |
| Tab / Shift+Tab | Next / previous subject: Thomas, Annie, Clarabel (also when parked) |
| J | Cycle duty cameras, including previews of upcoming locations |
| + / − | Double / halve time, 0.25× through 64× |
| H / F11 | Toggle instruments / fullscreen |

The in-app screensaver activates after `pilot/idle_seconds` (default 60,
zero disables). Input restores the prior camera. No `.scr` is installed.
The crew departs after an initial 15-second dwell. Try 16× for the journey
and 1× for coupling.

See [architecture and optional chat](docs/ARCHITECTURE.md),
[authorized local art](docs/DATA_PACKS.md) and [roadmap](docs/ROADMAP.md).
No keys, official artwork, copied characters, maps or voice assets are included.
