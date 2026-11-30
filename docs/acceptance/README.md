# Visual acceptance test

Rendered with Godot 4.4.1 (.NET) Forward+ on a **software Vulkan driver (lavapipe)** inside a Linux container.
These images show the look only. They say nothing about real-GPU frame times, which have not been measured.

- `1080p_raw.png`      - 3D scene, post pass disabled (`--nopost`)
- `1080p_graded.png`   - palette grade + dither + paper overlay
- `720p_graded.png`, `ultrawide_graded.png` (2560x1080) - resolution/aspect checks

Reproduce: `godot --path . --resolution 1920x1080 -- --shot=out.png [--nopost] [--nopaper]`
Runtime toggles: F1 whole post pass, F2 paper only.

Known issues: the paper grain looks slightly like a fine weave when contrast-stretched 8x (invisible at 4%);
planet is a sky-shader disc (no parallax); ground is still flat and featureless.

- `lighting_pass1_1080p.png` - first lighting pass: real terrain relief, low soft-shadow sun, sky ambient, volumetric haze, SSAO, filmic tonemap, grade eased to 0.55
- `lighting_pass2_sun9_1080p.png` - sun-facing parchment tint, wind ripples, rock clusters, lit planet, bounce light
- `sun_4deg_top_22deg_bottom.png` - time-of-day comparison (`--sun=<elevation degrees>`; default is now 12)
- `vastness_pass1_1080p.png` - 8 km terrain at three scales, ring + floating island (2.4 km), basin slabs (1.3 km), sky-coloured aerial haze, longer/narrower camera
- `plateau_start_1080p.png` - new start: plateau ~110 m above the basin, cliff edge ahead, walkable slope on the right
- `playtest1_fixes_*.png` - after the first playtest: terrain detail follows the player (basin shot is 1.8 km out, near the ring), hazed weathered ring, basin mist, restrained sun flare (`--yaw=-44 --pitch=4`), surveyor faces the view
- `dust_footprints.png`, `dust_gust.png` - footprint trail behind a scripted walk (`--autowalk=45 --yaw=100 --pitch=-32`); a held gust (`--gust`): grit specks and drifting dust bands
- `rocks_kit_start.png` - Tom's rock kit in place: framing rocks, cliff-lip tors, plateau clusters, basin scatter, pebbles
- `rocks2_scree_crags.png` - second rock kit: scree talus/aprons, snowy peaks as basin crags (18-40x)
- `thornwake_lighting_*.png` - techniques borrowed from Thornwake_Rewrite: SSIL bounce, sun scatter in the haze, sky-lit volumetric fog, HDR sun disc + sun shafts, drifting cloud shadows
- `anomaly_*.png` - gravity anomalies: floating rocks/pebbles (gradient toward the centre), opening view and close-up
- `anomaly_allround_rocks.png` - anomaly pieces as procedural all-round chunks (kit rocks have flat bottoms); stand-in until Noor's generator rocks arrive
- `anomaly_noor_floaters.png` - anomaly rocks are now Noor's rounded generator stones (Mossy_forest_stone big, Rock pebbles)
- `crag_in_terrain.png` - crags now rise out of terrain mounds (--crag=0); `floaters_lighter.png` - floating stones in a lighter range with underside bounce
- `ring_structure*.png` - the ring rebuilt as a structure: stone segments, gaps, a missing piece, stepped footings on terrain mounds, haze at its real depth
- `gate_banner_shot.png` - Tom's ring gate on the cliff edge: from its approach, it frames the giant ring and the island (`--gate`); `gate_from_spawn.png` - the gate as a destination seen from the start
- `island_in_ring.png`, `island_from_below.png` - Tom's island base as the floating island (7x, same haze as the ring, slow bob)
- `story_terminal.png`, `story_journal.png` - first story beat: Station 06 terminal (--at=door --open=terminal) and the field journal
