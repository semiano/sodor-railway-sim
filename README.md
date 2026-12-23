# Branchworks · Morning Local

An observer-only railway pilot with a Linux .NET server, browser dashboard
and standalone or connected Godot 4 .NET desktop viewer. Start at
08:00 at Knapford. Watch **Thomas** take **Annie** and **Clarabel** through Dryaw,
Toryreck, Elsbridge and Hackenbeck to Ffarquhar. The crew detaches the
coaches, runs round the loop, pushes two stone-loaded Troublesome Trucks to the delivery
siding and stables. After the yard layover the crew returns the wagons,
collects the coaches and works back to Knapford. The 90-minute diagram repeats.

The timetable uses the same roster as the catalogue. The vehicles are
original faceless primitives on an estimated alignment.
One world unit is one metre; track gauge is 1,435 mm. See
[sources and estimates](docs/SOURCES_AND_PROVENANCE.md).

## Run the shared world

From the repository root with Docker Desktop in Linux container mode:

```powershell
docker compose up -d --build
docker compose ps
```

Open [the dashboard](http://localhost:8080). The server runs without viewers;
the host port is published on IPv4 loopback only. No GPU or Godot install is
needed for this mode. See [runtime and protocol](docs/RUNTIME.md) for
configuration, operations and the path to public hosting.

## Launch the 3D viewer (one step)

Double-click `scripts\start-viewer.cmd`, or from PowerShell:

```powershell
.\scripts\start-viewer.ps1                    # server + connected viewer
.\scripts\start-viewer.ps1 -Mode Standalone   # embedded sim, no Docker
.\scripts\start-viewer.ps1 -Rebuild           # rebuild the server image first
.\scripts\start-viewer.ps1 -Fullscreen
```

The script starts the `sodor-sim` container and waits for `/healthz`, then
builds the Godot C# viewer, imports the project on first run and launches
Godot with `--server ws://localhost:8080/ws`. It looks for the .NET 10 SDK
in `.tools\sdk10` (otherwise `PATH`) and for Godot 4.8 .NET in `.tools\godot`,
on `PATH`, in `-GodotPath` or in `SODOR_GODOT`. Stop the server with
`docker compose down`.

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
dotnet run --project .\tools\SodorSim.Headless -- 6
dotnet build .\godot\SodorPilot.csproj
$editor = (Get-Command Godot_v4.8-stable_mono_win64_console.exe).Source
& $editor --headless --path godot --editor --quit-after 180
& $editor --path godot -- --server ws://localhost:8080/ws
# Or, standalone (leave SODOR_SERVER unset):
& $editor --path godot
```

Put the editor directory on PATH or assign `$editor` its full path.
Alternatively import `godot/project.godot` into the .NET editor and press
F5. Keep `data` and `data_packs` alongside `godot`. The runner argument is
simulation hours. It prints actual arrivals, deviation in seconds, boiler
range, conflicts and memories. A six-hour run checks four round trips,
40 passenger stops and four deliveries. The one-hour shunt check still works.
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
| + / − | Standalone only: double / halve time, 0.25× through 64× |
| H / F11 | Toggle instruments / fullscreen |

The in-app screensaver activates after `pilot/idle_seconds` (default 60,
zero disables). Input restores the prior camera. No `.scr` is installed.
The crew departs after an initial 15-second dwell. Try 16× for the journey
and 1× for coupling.

See [architecture and optional chat](docs/ARCHITECTURE.md),
[authorized local art](docs/DATA_PACKS.md) and [roadmap](docs/ROADMAP.md).
No keys, official artwork, copied characters, maps or voice assets are included.
