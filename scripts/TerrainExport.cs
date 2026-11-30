using Godot;
using System.Globalization;
using System.Text;

namespace SpaceGame;

/// <summary>
/// Writes the world out for modelling against it (run: godot --headless --path . -- --export-terrain=docs/map):
///   - terrain_area.obj: the playable area as a mesh, true scale (metres), Y up, Godot coordinates
///     (import in Blender with "Y forward / Z up" left at the OBJ defaults: Blender converts Y-up for you);
///   - heights.bin + heights.json: a coarser float32 height grid over a wider area, for the overview map;
///   - pois.json: every place of interest (positions, sizes, rotations) so new models can be made to fit.
/// tools/render_map.py turns heights + pois into a labelled top-down map (map.png).
/// </summary>
public static class TerrainExport
{
	public static void Run(string dir, (string name, Vector2 at, float radius)[] anomalies)
	{
		DirAccess.MakeDirRecursiveAbsolute(dir);
		var inv = CultureInfo.InvariantCulture;

		// 1) mesh of the playable area: plateau, slope, basin, ring (8 m grid)
		{
			float x0 = -1300f, x1 = 900f, z0 = -2900f, z1 = 400f, step = 8f;
			int nx = (int)((x1 - x0) / step) + 1, nz = (int)((z1 - z0) / step) + 1;
			var sb = new StringBuilder(nx * nz * 40);
			sb.AppendLine("# Nadir terrain, playable area. Metres, Y up, Godot coordinates (-Z is 'north', toward the basin).");
			sb.AppendLine($"# x {x0}..{x1}, z {z0}..{z1}, {step} m grid. Spawn at ({Terrain.SpawnXZ.X}, {Terrain.SpawnXZ.Y}).");
			sb.AppendLine("o NadirTerrain");
			for (int j = 0; j < nz; j++)
				for (int i = 0; i < nx; i++)
				{
					float x = x0 + i * step, z = z0 + j * step;
					sb.Append("v ").Append(x.ToString("0.##", inv)).Append(' ').Append(Terrain.HeightAt(x, z).ToString("0.##", inv)).Append(' ').Append(z.ToString("0.##", inv)).Append('\n');
				}
			for (int j = 0; j < nz - 1; j++)
				for (int i = 0; i < nx - 1; i++)
				{
					int a = j * nx + i + 1, b = a + 1, c = a + nx, d = c + 1;   // OBJ indices are 1-based
					sb.Append($"f {a} {c} {b}\nf {b} {c} {d}\n");
				}
			using var f = FileAccess.Open(dir + "/terrain_area.obj", FileAccess.ModeFlags.Write);
			f.StoreString(sb.ToString());
		}

		// 2) wider height grid for the overview map (6 km x 7 km, 5 m)
		{
			float x0 = -3200f, z0 = -5000f, step = 5f;
			int nx = 1200, nz = 1400;
			using var f = FileAccess.Open(dir + "/heights.bin", FileAccess.ModeFlags.Write);
			for (int j = 0; j < nz; j++)
				for (int i = 0; i < nx; i++)
					f.StoreFloat(Terrain.HeightAt(x0 + i * step, z0 + j * step));
			using var m = FileAccess.Open(dir + "/heights.json", FileAccess.ModeFlags.Write);
			m.StoreString(Json.Stringify(new Godot.Collections.Dictionary { ["x0"] = x0, ["z0"] = z0, ["step"] = step, ["nx"] = nx, ["nz"] = nz }, "  "));
		}

		// 3) places of interest
		{
			var pois = new Godot.Collections.Array();
			void Add(string name, string kind, Vector2 at, float radius = 0f, float yawDeg = 0f, string note = "")
				=> pois.Add(new Godot.Collections.Dictionary
				{
					["name"] = name, ["kind"] = kind, ["x"] = at.X, ["z"] = at.Y, ["y"] = Terrain.HeightAt(at.X, at.Y),
					["radius"] = radius, ["yaw_deg"] = yawDeg, ["note"] = note,
				});
			Add("Landing site (spawn)", "start", Terrain.SpawnXZ, 5f);
			Add("Station 06", "station", Terrain.StationXZ, 11f, -25f, "shelter, dish, mast; terminal at the door");
			Add("Predicted footprint", "story", Story.PrintXZ, 1f, 0f, "bearing 031, 14 m from the station");
			Add("Ring gate (Tom's model)", "landmark", Terrain.GateXZ, 130f, Mathf.RadToDeg(Terrain.GateYaw), "base ~260 x 150 m; looking through it frames the giant ring");
			Add("Giant ring", "landmark", Terrain.RingXZ, Terrain.RingRadius, 0f, "centre 0.6 R above ground; feet at x +- 0.8 R");
			Add("Floating island", "landmark", Terrain.RingXZ + new Vector2(20, -30), 155f, 0f, "inside the ring, ~310 m across");
			Add("Basin slabs", "landmark", new Vector2(520f, -1380f), 200f, 0f, "six dark monoliths, 55-110 m tall");
			for (int i = 0; i < Terrain.Crags.Length; i++)
				Add($"Crag {i}", "crag", new Vector2(Terrain.Crags[i].X, Terrain.Crags[i].Z), Terrain.Crags[i].Footprint, 0f, "rises out of a terrain mound");
			foreach (var (name, at, r) in anomalies) Add(name, "anomaly", at, r);
			var edge = new Godot.Collections.Array();
			for (float x = -400f; x <= 400f; x += 20f) edge.Add(new Godot.Collections.Array { x, Terrain.EdgeZ(x) });
			using var f = FileAccess.Open(dir + "/pois.json", FileAccess.ModeFlags.Write);
			f.StoreString(Json.Stringify(new Godot.Collections.Dictionary { ["pois"] = pois, ["cliff_edge"] = edge, ["plateau_height"] = Terrain.PlateauHeight }, "  "));
		}
		GD.Print($"terrain exported to {dir}");
	}
}
