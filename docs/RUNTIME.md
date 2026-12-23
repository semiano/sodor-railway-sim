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
log. Short freight districts have separate schematic lanes, expanded for
readability. Scroll the board for outstanding and completed tickets.
No Node installation, external fonts or CDN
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
`sodor_clients`, `sodor_block_conflicts_total` and `sodor_crossing_conflicts_total`.

## Wire protocol v2

HTTP `GET /api/world` and `GET /api/state` return the same JSON envelopes
as `world` and `snapshot`. Upgrade `/ws` for UTF-8 JSON text messages.
On each connection expect `hello`, static `world`, then independent
`snapshot` and `event` messages. Input is ignored. There are no client
commands, camera uploads, subscription requirements or rendered frames.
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
{"v":2,"type":"hello","tick":120,"data":{"sessionId":"c7765f1b-ea96-4807-b315-97be8b60456e","simTime":6,"tickRate":20}}
{"v":2,"type":"world","tick":0,"data":{"route":{"nodes":[],"edges":[],"gauge":{"metres":1.435},"industries":[],"crossings":[]},"schedule":{"districts":[],"paths":{},"steps":[]},"roster":[],"blocks":[]}}
{"v":2,"type":"snapshot","tick":120,"data":{"simTime":6,"timeScale":1,"conflicts":0,"crossingConflicts":0,"vehicles":[],"industries":[{"id":"Dairy","stock":7,"capacity":12,"delivered":0}],"crossings":[{"id":"MillGate","owner":null,"closed":false}],"jobs":[{"id":1,"type":"Passenger","from":"Knapford","to":"Ffarquhar","priority":10,"wagons":["annie","clarabel"],"status":"assigned","engine":"thomas"}],"events":[]}}
{"v":2,"type":"event","tick":281,"data":{"kind":"departure","text":"Thomas for Dryaw","tick":281}}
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
  are highway rather than rail. Version 1 viewers must be upgraded.
* `snapshot`: match vehicles by ID, not array order. `edge` is a block ID;
  `offset` is metres from its origin. Positions are double-precision X along
  the branch, Y up, Z lateral. `heading` is radians from +X toward +Z,
  `grade` is rise per track metre, `speed` is nonnegative m/s. `direction`
  is ±1 along the path and `wheelTravel` is accumulated signed metres.
  Convert to floats only after subtracting the viewer's floating origin.
  `consist` is the driver ID or null when parked. Only steam engines have
  non-null `steam`: pressure Pa, boiler water kg, fire/regulator/cutoff
  fractions and exhaust kg/s. Coupled vehicles share `duty` (zero-based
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
