# Nadir (working title)

A short, quiet 3D walking game about an expedition to an alien world. Third person, stylised like a printed
1970s science-fiction paperback. By Bad Ideas Works.

> *The universe is under no obligation to explain itself.*

**Status: early build.** The first story beat is playable (the landing, Station 06 and the footprint). No puzzles,
sound or saving yet.

## Controls

| Key | Action |
|---|---|
| W A S D | Walk |
| Shift | Sprint |
| Space | Jump (small hop) |
| C (hold) | Crouch - brace against wind gusts |
| E | Interact (read, examine) |
| J | Journal |
| Mouse | Look |
| Esc | Release / capture the mouse |
| F1 | Toggle the palette + paper post-processing (before/after) |
| F2 | Toggle only the paper texture |
| F3 | Toggle depth of field |
| F4 | Toggle lens flare |
| F6 | Free-fly camera (look at the whole world; WASD, Space/C, Shift, wheel = speed) |

## Things to find

- **The ring gate**: left along the cliff edge from the start. Climb its steps and look through it.
- **Gravity anomalies**: rocks and pebbles hang in the air and drift. Walk in and jump: gravity is weaker there.

## Running

Unzip the whole folder and run `Nadir.exe`. Keep the `.pck` file and the `data_*` folder next to it.
Windows 10/11, 64-bit, a GPU with Vulkan support.

## Known limitations

- Performance has not been measured on real hardware. Shadows, volumetric haze and ambient occlusion are all on.
- Climbing, interactions and the whole story are not implemented yet.
- There is no sound.
- Unsigned build: Windows SmartScreen may warn you the first time.

## Building

Godot 4.7.2 (.NET edition) with a .NET 8 or newer SDK. Open `project.godot`, or export the "Windows Desktop" preset.
CI builds a Windows zip on every push to `main` (Actions tab, "Nadir-windows" artifact).

## Credits and sources

- Character generated with BadCharacters (Bad Ideas Works).
- Rock kits (rocks, scree, snowy peaks; 38 models x 3 LODs, `assets/rocks/`) modelled by Tom (Bad Ideas Works).
- Floating stones (`assets/floaters/`, 20 models x 3 LODs) from Noor's generator (Bad Ideas Works).
- Ring gate and island base (`assets/landmarks/`) modelled by Tom (Bad Ideas Works).
- Sun shafts ported from Thornwake_Rewrite (Bad Ideas Works); cloud-shadow idea from the same project.
- All other shaders, geometry and the paper texture are generated in code; no third-party art or audio assets yet.
