# Service and view boundaries

`Railway` loads the timetable, stock catalogue, route and optional pack.
`Simulation` advances in 50 ms ticks. `Advance` carries fractional time and
accepts a multiplier. Neither the console nor the Godot client moves stock.
Time zero is 08:00. The core uses metres, seconds, kilograms, pascals and
radians in doubles. Coordinates are X along the pilot, Y up, Z lateral.

## Rail and authority

Node IDs link directed edges. Each edge has one block; incident edges also
share a node lock, so converging and opposing routes cannot clear together.
Quadratic corner samples form a polyline; cumulative 3D distance indexes
position, grade, heading and approximate curvature. The schedule selects
named paths, not a global list of scene transforms. A reversal changes path
only at a shared node while stationary. The pilot assumes increasing X,
continuous paths and one pickup. The two loops and yard are alternative
paths through points, not physical animated point blades.

The dispatcher atomically tests an entire leg plus train overhang and parked
stock before replacing an engine's locks. Occupied blocks cannot be released
under the tail. A failed request leaves the crew waiting. A footprint without
authority throws. Detached wagons and coaches retain protection in their
engine's district; shared shunter handover is future work. Signals indicate
outgoing block authority rather than a complete British signalling rulebook.
The dispatcher assumes serial calls on the simulation thread.

## Operations

`EngineAgent` owns the plan cursor, departure gates, controls, event history
and salient delays. Late running changes its speed margin. `MessageBus` routes
controller or peer messages by recipient ID. Thomas works both duties.
At passenger stops Annie and Clarabel alternate reports via the offline
`IConversationProvider`; the engine remembers each report. Neither coach
controls movement. The roster loader expands the `instances` on
`troublesome_trucks` into separate vehicles sharing one specification.
Seeded offline speech is presentation only; optional remote engine replies never
modify physics. Set `RAIL_CHAT_ENABLED=1`, `RAIL_CHAT_URL` (full HTTPS chat
completions endpoint or loopback), `RAIL_CHAT_MODEL`, and optionally
`RAIL_CHAT_KEY` in the process environment. Only the event, style and goal
are sent. Leave disabled for offline replay. Never persist credentials here.

Cylinder force uses the 0.85 pressure formula, regulator and cutoff, capped
by driven weight. The roster sets the starting tank and bunker contents;
`Water` is boiler water, separate from the tank. A lumped boiler integrates heat from a finite fire, water
injection, exhaust and safety-valve relief. Davis-like resistance, gradient,
curvature and lagged vacuum brakes act on a rigid consist. Coupling checks
buffer contact at rest. Final low-speed stops clamp to the marker; an
overrun above 0.65 m/s aborts. No slack, blowdown, wheel slip dynamics,
individual brake propagation or validated thermodynamic calibration.

## Presentation

`Main` advances the service in `_PhysicsProcess`; `_Process` moves only
views. Camera range over 2 km rebases the render origin. `Scenery` prepares
plain mesh data for a 3×3 neighbourhood of 1 km tiles, up to three workers,
one attachment per frame. Tile-local floats are translated relative to the
origin. Unloading never changes simulation state. `RollingView` consumes
poses, travelled distance and exhaust. The desktop project reads sibling
folders directly; an exported installer must stage those separately.
