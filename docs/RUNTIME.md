# Branchworks runtime

The default launcher opens [Episode Studio](EPISODES.md), not this shared
world. Use `docker compose stop` to leave the container stopped with its
image and ledger intact. Starting Live from the menu requires confirmation.

```text
data/*.json, routes/*  ──>  Linux container (one world, no renderer)
                            Simulation @ 20 Hz simulated time
                                 │
                     HTTP + JSON WebSocket /ws
                     host 127.0.0.1:8080 only
                        ├─ browser dashboard (local Canvas 2D)
                        └─ Godot viewers (shared plan, local cameras)

Standalone: local data ──> embedded Simulation ──> same Godot view
```

## Start, observe and stop

Use Docker Desktop with Linux containers and Compose 2.24+ (optional
`env_file`). From the repository root:

```powershell
docker compose up -d --build
docker compose ps
curl.exe http://localhost:8080/readyz
docker compose logs --tail 30
```

Open <http://localhost:8080> for the line diagram, instruments and rolling
log. Short freight districts have separate schematic lanes, expanded for
readability. Scroll the board for outstanding and completed tickets.
No Node installation, external fonts or CDN
are required. The server runs as `app` and keeps advancing with zero clients.
`docker compose down` removes the container but preserves the named
`broadcast-ledger` volume. Do not use `down -v` to restart. A process restart starts a new
08:00 world; there is no save file. To override the packaged data, uncomment
the read-only `volumes` entry in `docker-compose.yml`, then recreate the
service, retaining the ledger mount. Supply the entire data tree. Data is loaded at startup only.

After the [desktop build and import](../README.md#build-and-run), use the
Godot 4.8 .NET **console** editor:

```powershell
$editor = (Get-Command Godot_v4.8-stable_mono_win64_console.exe).Source
& $editor --path godot -- --server ws://localhost:8080/ws
# Alternative: $env:SODOR_SERVER = 'ws://localhost:8080/ws'
# Standalone:
Remove-Item Env:SODOR_SERVER -ErrorAction SilentlyContinue
& $editor --path godot -- --live
```

The command-line URL wins over the environment. Without either, the viewer
uses its own core. When configured, a failed connection **never** silently
starts a second simulation. The HUD shows the source. Remote speed keys
are ignored; P controls the shared pause. Local camera overrides and art remain independent.
The remote client uses a bounded 16-sample window, holds the last pose
during disconnection and retries from 0.5 to 15 seconds. Restart the viewer
if the server's static map changes. To capture the connected scene, add
`--fixed-fps 60` before `--` and `--screenshot (Join-Path $PWD 'remote.png')`
after the URL. Capture occurs on rendered frame 150 after state is available.

## Configuration

Use an optional gitignored `.env` next to the Compose file. Re-run
`docker compose up -d --force-recreate` after changes. Do not commit that
file, print its contents or share expanded Compose output.

| Variable | Default | Meaning |
|---|---|---|
| `SODOR_TIME_SCALE` | `1` | Simulated seconds per wall second; greater than 0 and at most 64 |
| `SODOR_SNAPSHOT_HZ` | `10` | Full frames per wall second, integer 1–20 |
| `SODOR_MAX_CLIENTS` | `16` | Concurrent sockets, integer 1–1024; excess upgrades receive 503 |
| `SODOR_ADMIN_TOKEN` | unset | Protects pause and enables the separate admin route |
| `SODOR_LOOPBACK_BRIDGE` | false (true in local Compose) | Trust the Docker gateway for host loopback publishing only |
| `RAIL_CHAT_ENABLED` | off | Only `1` enables optional remote engine replies |
| `RAIL_CHAT_URL`, `RAIL_CHAT_MODEL`, `RAIL_CHAT_KEY` | unset | Full HTTPS or loopback completions URL, model and optional key; see [chat data](ARCHITECTURE.md#operations) |
| `SODOR_SERVER` | unset | Desktop process only, not the authoritative server |
| `OPENAI_API_KEY` | unset | Server and optional local episode generation only. Never embed in builds or packages |
| `OPENAI_URL` | `https://api.openai.com/v1` | Trusted API base including the version; HTTPS or loopback |
| `SODOR_TZ` | `America/New_York` | Host's local IANA time zone for Compose day boundaries |
| `SODOR_LEDGER` | `/ledger` in Compose | Writable ledger folder; defaults to the executable’s `ledger` folder outside Docker |

### Pause access

`POST /api/pause` with `Content-Type: application/json` and `{"paused":true}`
or `{"paused":false}` sets the shared state (204). The Godot overlay, Esc
menu, P key and dashboard use this endpoint. Without an admin token only
loopback peers with a loopback Host and absent or same-origin Origin are
accepted (otherwise 403). Local Compose also accepts the bridge gateway
because Docker Desktop translates the loopback peer. **Disable
`SODOR_LOOPBACK_BRIDGE` and set an admin token before changing the port
binding or proxying**; never rely on gateway identity for public access.

When configured, `SODOR_ADMIN_TOKEN` always requires a Bearer credential
(401 otherwise). Set the same value privately in the local viewer's process
environment; the launcher inherits it, not the server's `.env`. The local
dashboard prompts on 401 and does not store it. Neither UI sends local
credentials to non-loopback hosts. Pause is in memory, not tied to a viewer:
a server restart starts running at 08:00. Canceled in-flight studio requests
retain their prior conservative reservations; there are no new charges
during pause.

Debug builds accept `--test-pause <png-path>` as a Godot user argument
(`scripts\start-viewer.ps1 -NoBuild -TestPauseCapture <absolute-png-path>`).
On a running railway this synthesizes P, checks the frozen clock and silent
booth, captures a desktop frame and resumes with P before exiting. It holds
for 45 seconds remotely (affects everyone) or 1.2 seconds standalone.

With the admin token set, `POST /api/admin` accepts `Authorization: Bearer`
followed by a space and the token, `Content-Type: application/json`, and
for example `{"timeScale":2,"paused":false}`. Omit an unchanged field.
Pause keeps publishing the same tick with `timeScale:0`. Success is 204;
missing/wrong credentials return 401. Never put the token in URLs or
browser assets. This route is not part of the viewer protocol.

The host accumulates elapsed monotonic time and steps in fixed 50 ms
increments. A wake-up catches up at most 32 steps and discards excess
debt, slowing the clock under sustained overload rather than skipping
simulation steps. `GET /healthz` returns `ok`; `GET /readyz` returns
`ready` when the worker heartbeat is under five seconds old, otherwise 503.
Docker probes readiness with the same executable. `GET /metrics` is text:
`sodor_tick_overruns_total` (capped wake-ups), `sodor_step_ms` (latest),
`sodor_clients`, `sodor_block_conflicts_total` and `sodor_crossing_conflicts_total`.

## Wire protocol v3

HTTP `GET /api/world` and `GET /api/state` return the same JSON envelopes
as `world` and `snapshot`. Upgrade `/ws` for UTF-8 JSON text messages.
On each connection expect `hello`, static `world`, then independent
`snapshot` and `event` messages. Send a single UTF-8 text frame `broadcast`
to subscribe to the shared show and `free` to leave it without dropping
simulation updates. Default is unsubscribed. The control room does not
activate generation. No camera uploads or rendered frames are exchanged.
Each session has a new opaque ID, a single pending snapshot (newest wins)
and up to 32 pending events (oldest dropped first). Events are best effort,
not a journal. Reconnect to resynchronize. The dashboard seeds the log
from the latest 16 snapshot events and retains 100 rows.

All messages use `{v,type,tick,data}`. `v` is an integer major version.
Ignore unknown fields and message types in a known major; reject other
majors. Additive fields are compatible; changing units, removing required
fields or changing semantics requires a new major. Ticks count completed
simulation steps, not wall time. Static `world` uses tick 0. Gaps and
repeated snapshot ticks are valid; discard earlier interpolation buffers
on reconnect. Examples (world and snapshot arrays abbreviated):

```json
{"v":3,"type":"hello","tick":120,"data":{"sessionId":"c7765f1b-ea96-4807-b315-97be8b60456e","simTime":6,"tickRate":20}}
{"v":3,"type":"world","tick":0,"data":{"route":{"nodes":[],"edges":[],"gauge":{"metres":1.435},"industries":[],"crossings":[]},"schedule":{"districts":[],"paths":{},"steps":[]},"roster":[],"blocks":[]}}
{"v":3,"type":"snapshot","tick":120,"data":{"simTime":6,"timeScale":1,"conflicts":0,"crossingConflicts":0,"vehicles":[],"industries":[{"id":"Dairy","stock":7,"capacity":12,"delivered":0}],"crossings":[{"id":"MillGate","owner":null,"closed":false}],"jobs":[{"id":1,"type":"Passenger","from":"Knapford","to":"Ffarquhar","priority":10,"wagons":["annie","clarabel"],"status":"assigned","engine":"thomas"}],"events":[]}}
{"v":3,"type":"event","tick":281,"data":{"kind":"departure","text":"Thomas for Dryaw","tick":281}}
{"v":3,"type":"broadcast","tick":281,"data":{"sequence":2,"layout":"single","slots":[{"target":"thomas","shot":"Three-quarter","reason":"Branch departure"}],"transition":"dissolve","source":"ai","rationale":"Stay with the departure before returning to the yard.","latencyMs":1520,"costUsd":0.0031,"ruleLeader":"percy"}}
{"v":3,"type":"commentary","tick":330,"data":{"sequence":1,"speaker":"narrator","text":"The first departure stirred the hedgerows.","audioUrl":null,"duration":3.5,"priority":1}}
```

* `hello`: `simTime` is seconds since 08:00, `tickRate` is Hz in simulated time.
* `world`: filter `route.nodes` by `station`; `id` is the display label.
  Directed `route.edges` have `from`, `to`, speed `limit` in m/s and optional
  X/Z `via` controls. `blocks` contain sampled XYZ polylines in metres.
  `signal` identifies the origin node of the outgoing block. A granted block
  clears its indicator; `occupied` records actual footprints, including
  parked stock. `roster` includes the controller and active vehicles, with `id`,
  `name`, `kind`, dimensions in metres and specifications. `schedule.districts`
  declares permitted paths, rakes, stops, service points and outbound/inbound
  jobs. `route.industries` lists site type and production; `route.crossings`
  links a road node to a rail path at its X coordinate. `road:true` edges
  are highway rather than rail. Version 1 and 2 viewers must be upgraded.
* `snapshot`: additive v3 boolean `paused` is true when `timeScale` is zero.
  The same tick continues to arrive while paused. Flush interpolation and
  voice queues at the boundary. Match vehicles by ID, not array order. `edge` is a block ID;
  `offset` is metres from its origin. Positions are double-precision X along
  the branch, Y up, Z lateral. `heading` is radians from +X toward +Z,
  `grade` is rise per track metre, `speed` is nonnegative m/s. `direction`
  is ±1 along the path and `wheelTravel` is accumulated signed metres.
  Convert to floats only after subtracting the viewer's floating origin.
  `consist` is the driver ID or null when parked. Only steam engines have
  non-null `steam`: pressure Pa, boiler water kg, fire/regulator/cutoff
  fractions, exhaust and `vent` kg/s and `inject` boolean. Coupled vehicles share `duty` (zero-based
  `step`, duty `name`, `action`, immediate `target`, `nextStop` and
  zero `lateness`); parked duty is null. Use per-vehicle `wheelTravel`,
  `direction`, `thought`, `idle` and `maxIdle` (seconds at 1×), not the
  legacy passenger-service summary fields. `tank` and `coal` are kg.
  Driver records have `id === consist`, including the `road` bus.
  `jobs` carries `open`, `assigned`, and up to 16 recent `done` tickets.
  Only assigned tickets reserve their listed wagons. `industries` reports
  available units, capacity and cumulative deliveries. `crossings.owner`
  is the granted driver ID or null; `closed` means closed to road traffic.
  `crossingConflicts` counts interlock violations independently of `conflicts`.
* `event`: `kind` and display `text`. Kinds include `stop`, `departure`,
  `coupling`, `drop`, `refuel`, `denial`, `thought`, `conversation`, `race`,
  `bump`, `scheme`, `low`, `recovery` and `done`. Render text literally.
* `broadcast`: immediate current plan on subscription, then changes. Ordered
  slots, main first. Layout `single`, `pip`, `split` or `quad`; transition
  `cut` or `dissolve`. `shot` uses the six camera names in `Director.Shots`.
  The AI and desk label a two-way split `split2`; v3 still sends `split`
  so existing viewers need no major upgrade. Optional diagnostics are
  `source` (`ai`, `rules-fallback`, `rules-repair`), `rationale`,
  `tone` (segment mood), `latencyMs` (Narrator text request), `costUsd` (direction including script,
  not speech) and `ruleLeader` (highest-ranked heuristic suggestion).
  Treat text as data. The first slot defines commentary focus.
* `commentary`: future exchanges only. The server sends all lines at the cut.
  `exchange` identifies the plan sequence (zero for offline captions);
  `gapMs` is the delay after the previous clip ends, zero on the opening line.
  Both fields default to zero on older senders. Sequence increases within a server run;
  reset on reconnect. Read in sequence without overlaps. `duration` is seconds;
  priority 2 breaks a quiet interval, 1 is ordinary. Fetch non-null
  `audioUrl` via same-origin `GET /api/audio/{id}.mp3`; on 404 use captions.

`GET /api/broadcast` reports plan, latest 20 decisions (newest first),
viewers, energy, configured flag, budget, limit, exchanges, spoken, rejects
and pipeline. Each committed plan has a structured `Narrator` log entry. `/metrics` includes
`sodor_broadcast_` gauges `viewers`, `energy`, `spend_usd`, `budget_reached`
and counters `lines_total` (including captions), `exchanges_total` (aired scripts),
`lines_spoken_total` (lines sent with audio, not a client receipt),
`repetition_rejects_total`, plus `average_lines` per aired script and
`pipeline_hit_rate` (fully voiced cuts / scripts sent for preparation).
`sodor_narrator_ai_decisions`, `sodor_narrator_fallbacks` and `sodor_narrator_repairs` count committed
plans since startup (including unwatched rules plans).
`sodor_narrator_latency_ms` is the latest plan’s request time; sample
the decision log for percentiles. `sodor_director_*` aliases are retained.
Daily `sodor_narrator_spend_usd`,
`sodor_commentary_spend_usd` and `sodor_tts_spend_usd` include reservations;
legacy unclassified spend remains in the total. See [broadcast operations](BROADCAST.md).

## Path to public hosting

Keep this deployment on loopback. For a public service, terminate HTTPS/WSS
at a reverse proxy with upgrade support, origin checks, authentication and
rate limits. Keep administration private. Limit concurrent sessions, input
sizes, reconnect bursts, bandwidth and idle lifetimes. Godot 4.x, including
4.8, cannot export C# to the web: build a separate GDScript-only Godot web
export or Three.js viewer. Each visitor owns a browser camera and renders
locally, watching the same world. Scale fan-out through broadcast relays
fed by **one** authoritative simulation, not replicas running new clocks.
Add region-based interest management, delta compression with periodic
full keyframes and recovery on loss, durable checkpoints and load tests
before opening the service. No per-client video rendering is needed.
