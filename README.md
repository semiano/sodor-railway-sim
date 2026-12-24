# Branchworks · Episode Studio

Double-click `scripts\start-viewer.cmd` to open the picture house. Create,
watch, scrub or export railway shorts locally. No server starts. See
[Episode Studio](docs/EPISODES.md) for recording, offline mode, budget,
package format and the MP4 encoder. Live Sodor remains available separately.

## Live Sodor (opt-in)

The server’s [AI Narrator](docs/BROADCAST.md) sets the tone and picks the live subjects,
angles and layout for everyone watching: full screen, inset, split or four-up.
The same decision scripts a short exchange: the Fat Controller calls the
action, the Thin Controller adds colour and the Narrator bridges stories.
Generated voices and colour-coded captions accompany a procedural soundscape.
The browser control room shows the Narrator’s reasoning, AI/rules badges
and daily spend. Only broadcast subscribers activate AI. A persistent $3/day
budget covers direction, writing and speech. Standalone, missing keys and
budget exhaustion use rule-directed cameras and offline captions.

An observer-only railway pilot with a Linux .NET server, browser dashboard
and standalone or connected Godot 4 .NET desktop viewer. At 08:00 the
controller offers passenger, goods, quarry, harbour, dairy and yard jobs.
Thomas and the coaches work the branch, Bertie serves three stops by road,
Percy takes the wharf and dairy, Toby works the tramway, Edward connects the
main line and Diesel sorts Knapford yard. No departure waits for a clock slot.

The board uses the same roster as the catalogue. The vehicles are
original procedural models on an estimated alignment.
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
.\scripts\start-viewer.ps1                    # episode studio, no Docker
.\scripts\start-viewer.ps1 -Mode Remote       # server + connected viewer
.\scripts\start-viewer.ps1 -Mode Standalone   # embedded sim, no Docker
.\scripts\start-viewer.ps1 -Mode Remote -Rebuild
.\scripts\start-viewer.ps1 -Fullscreen
```

In Remote mode only, the script starts the `sodor-sim` container and waits for `/healthz`, then
builds the Godot C# viewer, imports the project on first run and launches
Godot with `--server ws://localhost:8080/ws`. It looks for the .NET 10 SDK
in `.tools\sdk10` (otherwise `PATH`) and for Godot 4.8 .NET in `.tools\godot`,
on `PATH`, in `-GodotPath` or in `SODOR_GODOT`. Stop the server with
`docker compose stop`.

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
& $editor --path godot -- --live
```

Put the editor directory on PATH or assign `$editor` its full path.
Alternatively import `godot/project.godot` into the .NET editor and press
F5. Keep `data` and `data_packs` alongside `godot`. The runner argument is
simulation hours. It prints completions by type, longest uninterrupted
standstill per driver, passenger stops and rail/crossing conflicts. It fails
on conflicts, more than 60 s idle at 1× or (for runs of at least an hour)
fewer than two completed jobs per driver.
For a quick accelerated smoke test:

```powershell
& $editor --headless --path godot --fixed-fps 30 --quit-after 850 -- --live --rate 64
```

For a desktop capture on frame 150, run
`& $editor --path godot --fixed-fps 60 -- --live --screenshot (Join-Path $PWD 'pilot.png')`.

## Camera and time

| Input | Action |
|---|---|
| F1 / ? | Fly freely and show help / toggle help without taking over |
| WASD, Q/E, hold RMB | Move, descend/ascend, look around |
| Shift / Ctrl, wheel | Fast / slow, adjust base speed |
| F2 | Rejoin the shared broadcast |
| F3 | Switch Classic / Plain (saved locally; Classic on first launch) |
| Tab / Shift+Tab | Pin next / previous engine or bus |
| J | Cycle assigned jobs, including previews of upcoming locations |
| P / Pause button | Pause or resume the entire railway, including AI and audio |
| + / − | Standalone only: double / halve time, 0.25× through 64× |
| H / F11 | Toggle instruments / fullscreen |
| Esc | Pause, mixer, mute, look, captions, speech, camera and layout |

Pause affects **everyone** on a connected server, or just your embedded
world in standalone mode. Use F1 and fly around while the clock is stopped.
The dashboard can resume the railway even after the viewer closes. Restarting
starts running. For protected servers see [pause access](docs/RUNTIME.md#pause-access).

The in-app screensaver activates after `pilot/idle_seconds` (default 60,
zero disables). Input restores the prior camera. No `.scr` is installed.
The Narrator can follow a race, compare parallel journeys or give a quiet
driver a turn. Event scores are hints, not a shot list. Add `--site Harbour`
or `--site Quarry` after `--` for a fixed view.
Try 16× for the journey and 1× for coupling.

Desktop defaults to Forward+ for a [filmed miniature look](docs/VISUAL_STYLE.md).
Add `--look classic` or `--look plain` after `--` to set the preference.
Optional `--safe-frame` and `--cadence` enable a 4:3 matte and 25 Hz
automatic motion sampling in Classic. For older GPUs use
`& $editor --path godot --rendering-method gl_compatibility --rendering-driver opengl3`.
Headless and reduced-renderer runs do not require Forward+ effects.

See [architecture and optional chat](docs/ARCHITECTURE.md),
[authorized local art](docs/DATA_PACKS.md) and [roadmap](docs/ROADMAP.md).
No keys, official artwork, copied characters, maps or voice assets are included.
