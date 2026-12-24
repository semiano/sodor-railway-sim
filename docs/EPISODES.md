# Episode Studio

Start `scripts\start-viewer.cmd` or run Godot with `--path godot`. The picture
house never starts Docker. Choose **Live Sodor** for the separate simulation;
connect to a running server, start it with confirmation, or run standalone.
Return through its Esc menu. `docker compose stop` stops the shared world
without removing its image. No automation is required.

## Make and watch

**New episode** accepts an optional idea (600 characters) and lead. The
desktop reads `OPENAI_API_KEY` from its environment or the root `.env` at
record time only. The idea, character notes and script are sent to OpenAI.
Don't put secrets in story ideas. The fixed **Offline demo** has captions
instead of dialogue and makes no network requests. Cancellation stops new
work, removes the unfinished package and retains completed cached recordings;
provider calls already in flight may still cost money.

Watch from **Episode library**. Space pauses, arrows jump five seconds, the
gold ticks mark scenes, C toggles subtitles, F3 switches Classic/Plain, F11
toggles fullscreen and Esc returns. Captions remain on for unvoiced lines.
**Details** opens the local package folder. **Delete** requires confirmation.

**Export MP4** renders at 25 fps in the window using the same timeline,
without playback controls. Leave the window visible at the desired size;
progress is shown in its title and Esc cancels. The app streams RGB to
FFmpeg with the recorded mix, then replaces `episode.mp4` only after a
successful H.264/AAC encode. Set `SODOR_FFMPEG` to the executable, install
under `.tools\ffmpeg`, or put `ffmpeg` on PATH. No new AI calls are made.

## Production

`SodorSim.Episodes` is a Godot-free .NET 8 library. It shares authenticated
transport, request shapes and model prices with the Live booth. The
desktop defaults to `gpt-6.2-sol`; `SODOR_EPISODE_MODEL` accepts models
priced in `Media.TextCost`. `Stories` requests strict JSON, validates
field sizes and scene structure and normalises the cast, dialogue subject,
shot, duration and location. Invalid productions fail without paid retries.
Family-friendly tone is directed by prompt, not an automated content rating.

The per-production ledger reserves before dispatch, under one lock, with
a $2 limit. Model input is reserved using serialized bytes plus overhead,
output with a 10,500-token ceiling, and settled from response usage.
Four workers record `gpt-4o-mini-tts` PCM using `data/episodes/voices.json`.
Speech uses a two-minute allowance per short line plus a UTF-8 byte upper
bound for text input at $1/million. The local charge uses $0.015/minute
of returned 24 kHz mono PCM before silence trimming plus the input allowance.
Speech doesn't return an invoice: `costUsd` is the local metered amount,
not a reconciled provider bill. The cap assumes these prices and that a
short line stays within the reserved duration. Cache hits cost zero; an
unaffordable call becomes a caption. Ambiguous failures retain reservations.
Review prices before changing models. The separate live daily ledger is unchanged.

`Choreography` fits the programme to 270–330 seconds including a seven-second
title and eleven-second credits, using measured takes, minimum shot holds
and adjustable breathing space. Each move stores path, facing and from/to
metres; smooth acceleration and braking sample `RailPath` directly. Scene
cuts may reset blocking. This isn't a dispatcher or a full switching
simulation: a single-engine Ffarquhar run-round uses a section of the real
loop, elsewhere a reverse move and cut, and not every piece
of described business has a dedicated prop. `FilmSet` prepares scenery
before showing a new location, holds one camera side and derives movement,
steam, gaze, blinks and printed grain from replay time. `Score` trims takes,
samples a smoothed 50 Hz mouth envelope and mixes generated instrumental
and effects cues with speech ducking. `FaceRig` applies to procedural
models; installed replacement glTFs retain their own appearance.

## Packages and diagnostics

Default: `user://episodes` (Windows `%APPDATA%\Godot\app_userdata\Branchworks - Morning Local\episodes`).
Override with `SODOR_EPISODES`. Each GUID directory holds `episode.json`
(v1, creation time, model, seed, charge, script, timing, moves and mouth data),
numbered mono WAV takes, `mix.wav`, a rendered `title.png` and optional MP4.
Headless generation has no GPU and defers the title image to desktop export.
The sibling `.voice-cache` can be removed when no recording is running.
Only finished GUID folders are indexed. Unsupported versions are skipped:
back up the folder and migrate with the corresponding reader before upgrading.
Replay needs the same route, installed art, font and viewer version for
matching pictures; the MP4 is the portable archival copy.

Godot user arguments after `--`:

```text
--library
--generate-episode
--generate-episode "An afternoon at the harbour"
--generate-episode --demo
--export-episode <32-character-id>
--capture-ui <output-directory>
```

Use a graphical renderer for screenshots and export. Only generation
requires a key. Run `dotnet test SodorSim.sln` using .NET 8; build the
desktop `godot\SodorPilot.csproj` separately using .NET 10.
