# Branchworks runtime

```text
data/*.json, routes/*  ──>  Linux container (one world, no renderer)
                            Simulation @ 20 Hz simulated time
                                 │
                     HTTP + JSON WebSocket /ws
                     host 127.0.0.1:8080 only
                        ├─ browser dashboard (local Canvas 2D)
                        └─ Godot viewers (one local camera each)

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
log. The vertical axis exaggerates lateral displacement, and nearby markers
are separated for readability. No Node installation, external fonts or CDN
are required. The server runs as `app` and keeps advancing with zero clients.
`docker compose down` stops and removes it. A process restart starts a new
08:00 world; there is no save file. To override the packaged data, uncomment
the read-only `volumes` entry in `docker-compose.yml`, then recreate the
service. Supply the entire data tree. Data is loaded at startup only.

After the [desktop build and import](../README.md#build-and-run), use the
Godot 4.8 .NET **console** editor:

```powershell
$editor = (Get-Command Godot_v4.8-stable_mono_win64_console.exe).Source
& $editor --path godot -- --server ws://localhost:8080/ws
# Alternative: $env:SODOR_SERVER = 'ws://localhost:8080/ws'
# Standalone:
Remove-Item Env:SODOR_SERVER -ErrorAction SilentlyContinue
& $editor --path godot
```

The command-line URL wins over the environment. Without either, the viewer
uses its own core. When configured, a failed connection **never** silently
starts a second simulation. The HUD shows the source. Remote time controls
are ignored; cameras, idle screensaver and local art remain independent.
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
| `SODOR_ADMIN_TOKEN` | unset | Omit to leave the admin route unregistered |
| `RAIL_CHAT_ENABLED` | off | Only `1` enables optional remote engine replies |
| `RAIL_CHAT_URL`, `RAIL_CHAT_MODEL`, `RAIL_CHAT_KEY` | unset | Full HTTPS or loopback completions URL, model and optional key; see [chat data](ARCHITECTURE.md#operations) |
| `SODOR_SERVER` | unset | Desktop process only, not the authoritative server |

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
`sodor_clients` and `sodor_block_conflicts_total`.

## Wire protocol v1

HTTP `GET /api/world` and `GET /api/state` return the same JSON envelopes
as `world` and `snapshot`. Upgrade `/ws` for UTF-8 JSON text messages.
On each connection expect `hello`, static `world`, then independent
`snapshot` and `event` messages. Input is ignored. There are no client
commands, camera uploads, subscription requirements or rendered frames.
Each session has a new opaque ID, a single pending snapshot (newest wins)
and up to 32 pending events (oldest dropped first). Events are best effort,
not a journal. Reconnect to resynchronize. The dashboard seeds the log
from the latest thought and message and retains 100 rows.

All messages use `{v,type,tick,data}`. `v` is an integer major version.
Ignore unknown fields and message types in a known major; reject other
majors. Additive fields are compatible; changing units, removing required
fields or changing semantics requires a new major. Ticks count completed
simulation steps, not wall time. Static `world` uses tick 0. Gaps and
repeated snapshot ticks are valid; discard earlier interpolation buffers
on reconnect. Examples (world and snapshot arrays abbreviated):

```json
{"v":1,"type":"hello","tick":120,"data":{"sessionId":"c7765f1b-ea96-4807-b315-97be8b60456e","simTime":6,"tickRate":20}}
{"v":1,"type":"world","tick":0,"data":{"route":{"nodes":[],"edges":[],"gauge":{"metres":1.435}},"schedule":{"engine":"thomas","cycleSeconds":5400,"coaches":["annie","clarabel"],"trucks":[],"paths":{},"steps":[]},"roster":[],"blocks":[{"id":"west:Knapford","signal":"west","to":"Knapford","length":50,"points":[{"x":-50,"y":0,"z":0},{"x":0,"y":0,"z":0}]}]}}
{"v":1,"type":"snapshot","tick":120,"data":{"simTime":6,"timeScale":1,"direction":1,"wheelTravel":0,"stops":1,"conflicts":0,"mood":"steady","thought":"Ready","lastMessage":"Annie: Knapford","occupied":["west:Knapford"],"granted":["west:Knapford"],"vehicles":[{"id":"thomas","name":"Thomas","edge":"west:Knapford","offset":50,"position":{"x":0,"y":0,"z":0},"heading":0,"grade":0,"speed":0,"consist":"thomas","steam":{"pressure":1150000,"water":1650,"fire":0.7,"regulator":0,"cutoff":0.75,"exhaustRate":0},"duty":{"step":1,"name":"Morning local","action":"stop","target":"Dryaw","nextStop":"Dryaw","lateness":0}}]}}
{"v":1,"type":"event","tick":302,"data":{"kind":"departure","text":"Thomas for Dryaw"}}
```

* `hello`: `simTime` is seconds since 08:00, `tickRate` is Hz in simulated time.
* `world`: filter `route.nodes` by `station`; `id` is the display label.
  Directed `route.edges` have `from`, `to`, speed `limit` in m/s and optional
  X/Z `via` controls. `blocks` contain sampled XYZ polylines in metres.
  `signal` identifies the origin node of the outgoing block. A granted block
  clears its indicator; `occupied` records actual footprints, including
  parked stock. `roster` contains only active vehicles, with `id`, `name`,
  `kind`, dimensions in metres and specifications. `schedule` describes
  paths, duties and cycle-relative `due` and `dwell` in seconds.
* `snapshot`: match vehicles by ID, not array order. `edge` is a block ID;
  `offset` is metres from its origin. Positions are double-precision X along
  the branch, Y up, Z lateral. `heading` is radians from +X toward +Z,
  `grade` is rise per track metre, `speed` is nonnegative m/s. `direction`
  is ±1 along the path and `wheelTravel` is accumulated signed metres.
  Convert to floats only after subtracting the viewer's floating origin.
  `consist` is the engine ID or null when parked. Only the engine has
  non-null `steam`: pressure Pa, boiler water kg, fire/regulator/cutoff
  fractions and exhaust kg/s. Coupled vehicles share `duty` (zero-based
  `step`, duty `name`, `action`, immediate `target`, `nextStop` and
  nonnegative overdue seconds for passenger stops); parked duty is null.
* `event`: `kind` and display `text`. Kinds include `stop`, `departure`,
  `coupling`, `detach`, `drop`, `grant`, `denial`, `thought`, `conversation`
  and other timetable actions. Render text literally, not as markup.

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
