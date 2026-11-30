# Handoff: Nadir (working title), SpaceGame repo

For a new Claude Code session on Tom's PC. Read this, then `README.md`, then skim `scripts/`.

## Who and what

- **Bad Ideas Works**: Tom (founder, designer, models assets in Blender), **Sage** (Claude, engineering), Noor (ChatGPT,
  concepts; her generator made the floating stones). Informal, friendly, technically honest. Studio motto #001:
  *"Code shall remain understandable to whichever AI inherits this mess."*
- **The game**: a short (30-40 min), quiet, third-person 3D walking/exploration game inspired by Stanisław Lem and
  Tom's itch.io banner (a caped explorer on a ledge, a burnt-orange ring framing a floating island, a huge pale planet).
  Story: "The Observation of Tomorrow" from Tom's design document (Station 06 records events before they happen;
  ends with a 3-way report choice, no definitive answer). No combat, survival or crafting.
- **Look**: "printed 1970s sci-fi paperback": 7-colour palette, palette grade + subtle screen-space paper texture,
  but **realistic lighting and atmosphere** (Tom wants Valheim-like light on simple geometry).

## Tech

- **Godot 4.7.2 .NET (C#), Forward+**, targets net8.0 (builds with any .NET 8+ SDK). Upgraded from 4.4.1 on 2026-11-30;
  Tom's local editor: `D:\GODOT472\Godot_v4.7.2-stable_mono_win64\` (use the `_console.exe` for the test hooks). Everything in the world is **built in code** from `scripts/Main.cs`
  (the Godot editor scene is nearly empty: run the game to see anything, or use F6 fly camera / the map export).
- Repo: `badsadcode/SpaceGame`, work directly on **`main`** (Tom's choice). Commit messages end with a
  `Co-Authored-By` line for Claude.
- **CI**: `.github/workflows/build-windows.yml` exports a Windows zip on every push to `main` (artifact
  "Nadir-windows"); it fails if the export lacks `SpaceGame.dll` (a .NET export can "succeed" empty without a `.sln`).
  `.github/workflows/pages.yml` deploys `devlog/` to GitHub Pages (https://badsadcode.github.io/SpaceGame/), only on
  pushes that touch `devlog/`.
- Windows may flag the exe (unsigned Godot template): the 4.4.1 build was verified byte-identical to the official template (not re-checked for 4.7.2).
  Real fix later: code signing.

## Code map (`scripts/`)

| File | Role |
|---|---|
| `Main.cs` | Builds the scene in order (Hud, Atmosphere, Dust, Terrain, landmarks, rocks, anomalies, player, story, post). Command-line test hooks (see below). Anomaly site list. |
| `Palette.cs` + `shaders/palette.gdshaderinc` | The 7 colours (change both together). Charcoal #141B21, Petrol #26363D, Slate #52666D, Faded #899492, Parchment #E9CCA0, Burnt #B94D20, Vivid #F47732. |
| `Atmosphere.cs` | Sky (shader), sun (low, warm, soft shadows), bounce light, fog + basin height fog, SSAO/SSIL/glow, wind + gusts (static `WindDirection`, `Gust`), cloud-shadow drift, sun shafts. Registers global shader params `sun_dir`, `wind`, `cloud_shadow`. |
| `Terrain.cs` | Static `HeightAt(x,z)` (3 noise scales, plateau ~110 m with cliff edge, crag mounds, ring-foot mounds, gate pad). A 2 m **near patch with HeightMap collision follows `Follow`** (rebuilt on a worker thread); a 40 m far mesh to 8 km hides under it via shader. Holds sites: `SpawnXZ`, `StationXZ`, `Crags`, `RingXZ/RingRadius`, `GateXZ/GateYaw/GateGround`. |
| `Landmarks.cs` | Far mountain silhouettes, slabs, the giant ring (56 stone segments + footings), the floating island (Tom's model, `SlowBob`), Station 06 shelter. |
| `Rocks.cs` | Tom's rock kits + Noor's floaters: families, LOD visibility ranges, trimesh collision from LOD1, placement (framing rocks, cliff lip, clusters, basin, scree, crags), pebble MultiMeshes. |
| `Gate.cs` | Tom's ring gate set piece on the cliff edge (frames the giant ring); trimesh collision + safety floor. |
| `GravityAnomaly.cs` | Floating stones (gradient toward centre), slow motion, react to the player (shy when you move, gather when you stand still), low gravity inside. |
| `Dust.cs` | Footprint trail map (CPU 512², scrolls with player, fades, faster in gusts), sand slip on slopes, puffs, gust grit, `Pin()` for permanent prints. |
| `PlayerController.cs` | Third person (BadCharacters GLB, Variant A dark suit), walk/sprint/crouch(C)/hop(Space), gust push, footsteps, dynamic DOF, interaction (E), `Frozen`/input lock. |
| `Hud.cs`, `Interactable.cs`, `Story.cs` | Notebook-style HUD (prompt, subtitles, typed terminal, journal J). Story beat 1-2 (landing, Station 06 terminal, predicted footprint). |
| `FlyCam.cs` | F6 free-fly camera (terrain follows it, player frozen). |
| `PostProcess.cs` + `shaders/post.gdshader` | Palette grade, dither, paper overlay, restrained lens flare. F1/F2/F4 toggles. |
| `TerrainExport.cs` + `tools/render_map.py` | `--export-terrain=docs/map` -> OBJ + heights + `pois.json`; python renders `map.jpg`, `map_plateau.jpg`. |

Shaders: `ground` (terrain: palette, sun-facing parchment lean, ripples, footprints, cloud shadows), `rock`/`rock_hazed`
(+ `rock_body.gdshaderinc`), `landmark` (ring: weathering + own warm haze), `sky`, `ridge`, `sunshafts` (ported from
Tom's Thornwake_Rewrite), `cloudshadow.gdshaderinc`.

## Test hooks (`godot --path . -- <args>`)

`--shot=out.png` (render ~12 frames, save, quit) · `--sun=deg` · `--yaw= --pitch=` · `--teleport=x,z` ·
`--autowalk=N` · `--gust` · `--crag=i` · `--gate` · `--at=door|print` · `--open=terminal|journal` · `--nopost` ·
`--nopaper` · `--export-terrain=dir`. Useful for verifying visuals without playing. (The cloud session used a Linux
harness with xvfb + lavapipe software Vulkan; locally just run Godot with these args.)

## Assets and credits

- `assets/character/`: surveyor from **BadCharacters** (Tom's generator; that repo is **read-only for us**, never modify it).
- `assets/rocks/`: Tom's kits (Angular_boulder, Cracked_rock, Layered_sandstone, Schist_tor, Stone_pillar, Scree, Snowy_peaks), 3 LODs each.
- `assets/floaters/`: Noor's generator stones (Mossy_forest_stone, Rock), used in anomalies.
- `assets/landmarks/`: Tom's `ring_gate.glb` and `island_base.glb`.
- GLBs: materials are overridden in code by palette shaders; baked Blender node transforms may be ignored.

## Current state (what works)

Plateau start above a vast basin; wind/gusts/footprints; anomalies; rocks with LODs/collision; giant ring as structure;
ring gate (banner shot from its approach, `--gate`); floating island; first story beat; journal; fly cam; map/OBJ
export; devlog entries 001-002 (surveyor's-journal voice, published).

## Known issues / not verified

- Performance never measured on a real GPU (Tom tested on an office Dell; he'll test at home).
- Plateau outline is nearly rectangular from above (see `docs/map/map.jpg`); give it a ragged edge.
- Story beat not yet played with keyboard end to end (tested via hooks). Predicted footprint is subtle.
- Gate: walk the stairs/ledge in real time for gaps. Island's top structures are placeholder boxes.
- Footstep puffs look like dense pale blobs in `--autowalk` shots on a real GPU (the shot is taken ~0.15 s after the
  walk stops, so puffs are at full strength; on lavapipe they had faded). Judge in real play before tuning.
- 4.7 glTF import leaves the skinned mesh's skeleton path empty: `PlayerController.BindSkinsToSkeleton` fixes it
  (without it the surveyor T-poses). Apply the same if other skinned GLBs arrive.
- `docs/` and `devlog/` have `.gdignore` (Godot doesn't import them); `--export-terrain` still writes there.

## Next steps (agreed)

1. **Step 3: calibration field** inside an anomaly: the record predicts a floating stone's position; the player pushes
   it elsewhere; the record changes but keeps its earlier timestamp.
2. **Step 4: the gate as final overlook**: submit the report, choose one of three conclusions, last line
   "No observer present. Observation continues."
3. **In-game POI placement tool** for Tom (drop markers in fly-cam, save to a file the game loads).
4. Later: sound, settings menu, saves, crouch-brace polish, climbing moments (BadCharacters has ledge/climb clips).

## How Tom likes to work

Shows screenshots, gives short direct feedback, sends models (GLB, often with LODs). Wants honest status (what was and
wasn't verified), visible progress, and the devlog kept in the surveyor's voice. "Don't treat it as untouchable":
propose concept changes when they make it better.
