# Nadir map and terrain export

For modelling against the real world. Everything here is generated from the game's own height function.

| File | What |
|---|---|
| `map.jpg` | Top-down overview, 6 x 7 km, 2.5 m per pixel, every place of interest labelled |
| `map_plateau.jpg` | Close-up of the plateau: landing site, Station 06, the predicted footprint, the ring gate, 0.4 m per pixel |
| `terrain_area.obj.zip` | The playable area as a mesh (x -1300..900, z -2900..400, 8 m grid), true scale in metres |
| `pois.json` | Positions, sizes and rotations of everything placed (station, gate, ring, island, crags, anomalies, slabs, cliff edge) |

## Blender

File > Import > Wavefront (.obj), default axis settings (Forward -Z, Up Y). Blender converts from Godot's Y-up:

| Godot | Blender |
|---|---|
| x | X |
| y (up) | Z |
| z | -Y |

So a point at Godot (x, y, z) is Blender (x, -z, y), and back: Godot = (X, Z, -Y). Units are metres both ways.
"-Z" in Godot (Blender +Y) is "north": the direction of the basin and the giant ring.

To hand me a new model with its place: model it in place on the imported terrain, then either export it at the origin
and tell me its Blender location and Z rotation, or simply leave it where it is in a separate .blend/.glb and say so.

## Regenerate

```bash
godot --headless --path . -- --export-terrain=docs/map
```

```bash
python3 tools/render_map.py docs/map
```

(`heights.bin` is written by the export for the map renderer and is not committed.)
