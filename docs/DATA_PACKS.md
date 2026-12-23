# Optional local art

Use only trusted work you own or have permission to use. Place `manifest.json`
under `data_packs` at the repository root, e.g.:

```json
{
  "assets": {
    "thomas": {"provenance":"original","model":"stock/tank.glb"},
    "annie": {"provenance":"original","texture":"paint/teak.png"}
  }
}
```

Restart the project. Paths are relative to `data_packs`, not `godot`.
`manifest.schema.json` describes the authoring format. The loader checks IDs,
extensions and local paths, not the entire schema. Unknown IDs, missing files
and syntactically invalid JSON fall back to primitive stock. No downloads.
Only active vehicle IDs are rendered. Packs do not change physics or scheduling.
Use `percy`, `toby`, `edward`, `diesel`, `bertie`, `hopper`, `tank`, `coal`,
`mail`, `van`, `open`, `troublesome_truck_1` and `troublesome_truck_2`
for the added services and wagon rakes.

Use self-contained GLB, metres, +X forward, +Y up, pivot at rail level under
the vehicle centre. Model to the envelope in `data/roster.json`. A loaded GLB
uses its own materials and replaces the whole primitive vehicle, including the
animated wheels. PNG alone replaces paint on the placeholder body panels using
box UVs. Labels and engine exhaust remain procedural. No external dependencies
or rig binding are supported. Keep assets local; this is not a sandbox for
untrusted models.
