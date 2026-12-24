# Filming a miniature railway

**F3** switches between Classic and Plain in place. The first launch uses
Classic; F3 and `--look classic|plain` save `video/classic` in
`user://viewer.cfg`. Plain restores the original environment, painter's
colours, cube trees, particle smoke and director. It does not restart the GPU.
**H** shows or hides the instruments. `--clean` starts without overlays.
Stock names are drawn in screen space above the film layer. During broadcast
the 3D scenery labels are masked to keep them out of the top strip.

## Lens and director

The simulation stays in metres. `ModelLens.Focus` projects the subject onto
camera forward, then divides this distance by 32. A 1,435 mm track therefore
looks like a 44.84 mm model gauge. The illustrative lens uses a 24 mm tall
gate: focal length `f = 0.012 / tan(vertical_FOV / 2)` in metres, f/4 and
a 30 micrometre circle of confusion. For model distance `s` the hyperfocal
distance is `H = f² / (4 × 0.00003) + f`. Near/far sharp limits in world
metres are `32s / (1 ± (s − f)/H)`. The spread is clamped to 0.085–0.32:
this is art-directed shallow focus, not a physically tilted focal plane.
Godot practical camera attributes soften both sides of that band. Set
`pilot/blur_strength` (default 0.42, range 0–1) in `project.godot`.

The director alternates a low tracking view, trailing dolly, held pass,
wide view, cab glide and lineside pan. Free flight retains its independent
controls and samples the centre ray at 10 Hz against terrain triangles,
large prop bounds and oriented stock bounds. This estimate can miss thin
details; focus eases instead of snapping. Site and job previews use the
composition target. `pilot/safe_frame` or `--safe-frame` masks the sides
of widescreen footage to 4:3 without cropping the HUD. `pilot/cadence_25`
or `--cadence` samples automatic camera and stock motion at 25 Hz without
changing core ticks, free flight, GUI or network polling.

## Set and print

* `ModelLens.cs`: warm directional key with near-biased shadow splits, cool
  ambient fill, contact occlusion, short-distance haze and a procedural
  sky (`backcloth.gdshader`). Tune the sky noise and horizon ridges there.
* `set.gdshader`: seeded, mipmapped scatter at multiple scales, plaster,
  wood grain, grit, rusty rail webs with polished heads, staggered mortar
  and rippled resin. The clumps and quarry stones use instanced distorted
  spheres. `Scenery.Finish` maps the existing palette to surface types.
* `RollingView.cs`: clearcoat and rim light, brass, copper, scuffed panels
  and dull wagons. `Plume.cs` emits pooled, soft alpha sprites every quarter
  turn under exhaust, with a slow fallback for stationary venting.
* Filmic tone mapping, a generated 256-entry RGB curve, saturation and glow
  precede `print.gdshader`: small highlight bleed, adjacent-pixel softness,
  subpixel gate motion, animated grain and vignette.

All patterns and optics are generated locally. This is an original
model-railway treatment, not a replica of a particular scene. No sampled
frames, downloaded textures or training. `FaceRig` uses painted procedural
forms, a continuous mouth ribbon and separate eye and brow controls.
DLSS is not needed for these optical choices; neural transfer would add
hardware or model dependencies and weaken control over livery and detail.
[Authorized packs](DATA_PACKS.md) retain their textures. Standard glTF
materials receive reversible finish overrides; custom shaders retain their
own shading but share the camera, lighting and print pass.

## Renderer and measurement

Desktop uses Forward+ (Vulkan, or D3D12 where available). Godot's device
fallback to OpenGL is enabled. If startup fails before scripts run, force
the driver explicitly. Engine flags precede `--`; viewer arguments follow:

```powershell
& $editor --path godot --rendering-method forward_plus --rendering-driver d3d12
& $editor --path godot --rendering-method gl_compatibility --rendering-driver opengl3
& $editor --path godot --resolution 1920x1080 --disable-vsync -- --server ws://localhost:8080/ws --look classic --benchmark
```

Compatibility (also the intended future web path) retains the set, grade,
print and director but skips camera DOF, SSAO and HDR glow. Headless skips
screen and sky shaders. This is not a web export of the .NET viewer.

Repeat the last command with `plain`. After five seconds of warm-up,
the viewer logs 60 seconds of wall-clock frame throughput, corresponding
mean frame interval, average Godot FPS monitor samples and process time,
then exits. Process time is not GPU time. Live train positions can differ.
For matched framing, add `--portrait station` or `--portrait wide` to the
README screenshot command; these follow the current branch train, not a
staged or teleported train. Use `--site Harbour` or `--site Quarry` for
fixed industrial views.
