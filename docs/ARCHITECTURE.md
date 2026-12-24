# Service and view boundaries

`EpisodeStudio` is the desktop entry point. It creates `Main` and the
world source only on explicit live selection. [Episodes](EPISODES.md)
sample immutable shot plans locally instead, with no server tick.

`Railway` loads district operating data, stock catalogue, route and optional pack.
`Simulation` advances in 50 ms ticks. `Advance` carries fractional time and
accepts a multiplier. Only the simulation moves stock. `WorldService` is
the server's sole tick writer. It publishes immutable full frames to the
HTTP cache and independently drained WebSocket outboxes. No client holds
a live simulation reference. See [runtime](RUNTIME.md) for the v3 contract
and [broadcast](BROADCAST.md) for the shared Narrator and voice path.
Time zero is 08:00. The core uses metres, seconds, kilograms, pascals and
radians in doubles. Coordinates are X along the pilot, Y up, Z lateral.

Pause and ticks share the world writer lock. Pause stops the active-time
stopwatch (including shot timing), cancels production and publishes the
frozen frame before acknowledging. Heartbeat and fan-out continue on wall
time; fractional step debt survives but paused wall time never accrues.
No Narrator polling or production happens while stopped. Resume restarts
the same clock and simulation. The state is not persisted.

## One Narrator per world

`WorldService.Capture` polls one `BroadcastDesk`, not one per client.
It tracks watched airtime, new events, crossing ownership and shot age on
the world thread. `Director.Rank` supplies hints. A single background
`INarrator` request sees a frozen situation report, not mutable simulation
state or sockets. `Studio` asks for a strict JSON picture, rationale, tone and
complete exchange or silence. The model picks every pane, not
just the winning score. The tick polls completion; it never awaits a model.

The desk checks the current world and timing before committing the plan.
Repairs and unavailable, stale or rejected results use deterministic core
rules. Speech is prepared in parallel behind the outgoing shot; the next
picture and all its timed lines are released together. Only aired exchanges
enter the ten-exchange memory. Event counters use simulation time. The last
subscriber leaving or a pause cancels the session; a new audience cannot
inherit a pending result. The desk sends one plan through the existing v3
outboxes. Godot composes its own views and may override the layout locally.
Embedded mode uses `Director.Direct` without a server, key or network.

The single server ledger reserves and settles combined direction/writing
and speech against the same daily limit. Direction slows first and then
leaves a voice reserve. See [costs and credentials](BROADCAST.md#costs-and-credentials).

## Rail and authority

Node IDs link directed edges. Each edge has one block; incident edges also
share a node lock, so converging and opposing routes cannot clear together.
Quadratic corner samples form a polyline; cumulative 3D distance indexes
position, grade, heading and approximate curvature. Districts use increasing-X
paths in either direction and reverse only at rest. The Elsbridge and Hackenbeck
loops are physical alternatives; the current district plan avoids opposing
rail movements rather than routinely scheduling passes.

The dispatcher atomically tests an entire leg plus train overhang and parked
stock before replacing an engine's locks. Occupied blocks cannot be released
under the tail. A failed request leaves the crew waiting. A footprint without
authority throws. Detached wagons and coaches retain protection in their
engine's district; shared shunter handover is future work. Circular waits
among stopped requesters cancel speculative grants, never occupied blocks.
The two road crossings use first-approach locks out to 220 m. The loser
brakes for a point 60 m short. Authority clears after the leader's centre
passes by 55 m (the longest rear overhang is about 35 m). A separate
45 m occupancy assertion stops the world on unauthorized entry. Signals indicate
outgoing block authority rather than a complete British signalling rulebook.
The dispatcher assumes serial calls on the simulation thread.

## Operations

`JobBoard` plays the controller on `MessageBus`. Each second it offers
available work, matching the current terminal, qualified district and free
stock. Driver bids combine roster preferences, priority and ticket age.
Assignments reserve complete rakes; a freight job couples, loads, runs,
drops at rest and pulls clear by 24 m. Industrial stock accrues up to
site capacity. A loaded dispatch consumes one unit and records a delivery
at completion; empties return without consuming stock. Refuel has priority
at the shed end when the tank falls below 55% or bunker below 40%. A
dedicated movement visits the shed and returns; thresholds allow for
the trip home. No replenishment occurs on the open line.

`EngineAgent` owns the plan cursor, controls and bounded memories.
At passenger stops Annie and Clarabel alternate reports via the offline
`IConversationProvider`; the engine remembers each report. Neither coach
controls movement. The roster loader expands the `instances` on
`troublesome_trucks` into separate vehicles sharing one specification.
Seeded offline speech is presentation only; optional remote engine replies never
modify physics. Set `RAIL_CHAT_ENABLED=1`, `RAIL_CHAT_URL` (full HTTPS chat
completions endpoint or loopback), `RAIL_CHAT_MODEL`, and optionally
`RAIL_CHAT_KEY` in the process environment. Only the event, style and goal
are sent. Leave disabled for offline replay. Never persist credentials here.

`data/timetable.json` is a path, stop and district catalogue; `due` and
`cycleSeconds` are zero. Each `Working` decomposes an assignment into
movement legs. Stops, memory, highlights and events each keep 64 records;
the board retains 16 completions and one open offer per origin/type.
Lifetime counts are separate. Idle includes dwell, braking to rest, signal
waits, changing jobs and the initial stop; only speed above 0.01 m/s
resets it. No warm-up exclusion is needed.

Cylinder force uses the 0.85 pressure formula, regulator and cutoff, capped
by driven weight. The roster sets the starting tank and bunker contents;
`Water` is boiler water, separate from the tank. A lumped boiler integrates heat from a finite fire, water
injection, exhaust and safety-valve relief. Davis-like resistance, gradient,
curvature and lagged vacuum brakes act on a rigid consist. Coupling checks
buffer contact at rest. Final low-speed stops clamp to the marker; an
overrun above 0.65 m/s aborts. No slack, blowdown, wheel slip dynamics,
individual brake propagation or validated thermodynamic calibration.
Diesel and bus traction use power and acceleration caps, not a steam plant.

## Presentation

`Main` polls `IWorldSource` in `_PhysicsProcess`; `_Process` moves only
views. `EmbeddedWorldSource` advances the core and captures `Snapshot`;
`RemoteWorldSource` reads the static map and snapshots, interpolating
double-precision poses and wheel travel 150 ms behind receipt time.
Embedded pause skips `Advance` and local direction. Remote pause drops
interpolation history. Both stop voice playback, clear captions and pause
music, effects and plumes, without pausing the scene tree or free camera.
Camera range over 2 km rebases the render origin. `Scenery` prepares
plain mesh data for the union of 3×3 neighbourhoods of 1 km tiles, up to three workers,
one attachment per frame. Tile-local floats are translated relative to the
origin. Unloading never changes simulation state. `RollingView` consumes
poses, travelled distance and exhaust. The desktop project reads sibling
folders directly; an exported installer must stage those separately.

`ModelLens` owns the desktop environment, lighting, optical focus, film pass
and local look preference. The post canvas is layer 1; instruments on layer
2 stay sharp. `Main` directs shots and samples only presentation motion for
the optional film cadence. F3 swaps environment and stock finishes and
reattaches the visible tiles from retained CPU data. Tile workers never
touch GPU resources or mutable look state. `Plume` stores exhaust in absolute
coordinates across origin changes. `FrameMeter` is opt-in. See
[visual style](VISUAL_STYLE.md) for the reduced Compatibility path and
tuning. The server directs the programme; camera rendering and mixing stay local.
