using Godot;
using System.Collections.Generic;

namespace SpaceGame;

/// <summary>
/// Tom's rock kit (assets/rocks): 5 families x 5 variants, each with three hand-made LODs.
/// Every placed rock is a small node with its three LOD meshes on visibility ranges (near / mid / far) and,
/// if it is big enough to bump into, a convex collision hull built once per variant from its LOD2.
/// The tiny pebbles around the start reuse LOD2 meshes, shrunk, in one MultiMesh per mesh.
/// </summary>
public static class Rocks
{
	public enum Family { AngularBoulder, CrackedRock, LayeredSandstone, SchistTor, StonePillar, Scree, SnowyPeak, MossyStone, Floater }

	private static readonly (string file, int variants)[] Files =
	{
		("Angular_boulder", 5), ("Cracked_rock", 5), ("Layered_sandstone", 5), ("Schist_tor", 5), ("Stone_pillar", 5),
		("Scree", 8), ("Snowy_peaks", 5),
		// rounded all the way round (from Noor's generator): what floats in the gravity anomalies
		("floaters/Mossy_forest_stone", 10), ("floaters/Rock", 10),
	};

	// Visibility ranges per LOD (metres). Margins give a little hysteresis so rocks don't flicker at a boundary.
	private static readonly (float begin, float end)[] LodRanges = { (0f, 50f), (50f, 150f), (150f, 900f) };
	private const float LodMargin = 4f;

	/// One mesh of a LOD, with the transform the exporter put on its node (relative to the GLB root).
	private readonly record struct Part(Mesh Mesh, Transform3D Xf);

	private sealed class Variant
	{
		public required Family Family;
		public readonly Part[][] Lods = new Part[3][];   // a LOD may consist of several meshes (Snowy peaks LOD0 has five)
		public Shape3D? Hull;
		public Transform3D HullXf = Transform3D.Identity;
	}

	private static readonly Dictionary<Family, List<Variant>> Variants = new();
	private static readonly Dictionary<Family, Material> Materials = new();
	private static Material _snow = null!;

	private static void EnsureLoaded()
	{
		if (Variants.Count > 0) return;
		var shader = GD.Load<Shader>("res://shaders/rock.gdshader");
		ShaderMaterial Mat(Color dark, Color light, float strata = 0f, float underside = 0f)
		{
			var m = new ShaderMaterial { Shader = shader };
			m.SetShaderParameter("dark", dark);
			m.SetShaderParameter("light", light);
			m.SetShaderParameter("strata", strata);
			m.SetShaderParameter("underside_bounce", underside);
			return m;
		}
		Materials[Family.AngularBoulder] = Mat(Palette.Charcoal, Palette.Slate);
		Materials[Family.CrackedRock] = Mat(Palette.Charcoal, Palette.Petrol.Lerp(Palette.Slate, 0.6f));
		Materials[Family.LayeredSandstone] = Mat(Palette.Petrol, Palette.Faded, strata: 1f);
		Materials[Family.SchistTor] = Mat(Palette.Charcoal, Palette.Petrol.Lerp(Palette.Slate, 0.4f));
		Materials[Family.StonePillar] = Mat(Palette.Charcoal, Palette.Petrol.Lerp(Palette.Slate, 0.3f));
		Materials[Family.Scree] = Mat(Palette.Charcoal, Palette.Petrol.Lerp(Palette.Slate, 0.5f));
		// Floating stones: a lighter stone range than the ground rocks (they are mostly seen from below, against the
		// sky, where a dark range read as black) plus light bounced up from the dust onto their undersides.
		Materials[Family.MossyStone] = Mat(Palette.Petrol, Palette.Faded, underside: 1f);
		Materials[Family.Floater] = Mat(Palette.Petrol, Palette.Faded.Lerp(Palette.Slate, 0.3f), underside: 1f);

		// The crags use the ordinary rock shader (same fog and dust as the terrain, so they sit in the same air), and
		// their "snow" surface becomes plain rock: pale caps made them read as a different material, glued on.
		Materials[Family.SnowyPeak] = Mat(Palette.Charcoal, Palette.Petrol.Lerp(Palette.Slate, 0.5f));
		_snow = Materials[Family.SnowyPeak];

		for (int f = 0; f < Files.Length; f++)
		{
			var list = new List<Variant>();
			for (int v = 1; v <= Files[f].variants; v++)
			{
				var variant = new Variant { Family = (Family)f };
				for (int lod = 0; lod < 3; lod++)
					{
						// files live in assets/rocks unless the name carries its own folder; variants are two digits (_01 ... _10)
						string file = Files[f].file.Contains('/') ? Files[f].file : "rocks/" + Files[f].file;
						variant.Lods[lod] = LoadParts($"res://assets/{file}_{v:D2}_LOD{lod}.glb");
					}
				// Exact (concave) collision from the middle LOD: a convex hull filled every dent and overhang, so you bumped
				// into air beside rocks and stood on invisible lumps. Static rocks can afford a trimesh; it is shared per variant.
				// (Scree is ankle-high rubble you walk over: no collision.)
				if ((Family)f != Family.Scree)
				{
					variant.Hull = variant.Lods[1][0].Mesh.CreateTrimeshShape();
					variant.HullXf = variant.Lods[1][0].Xf;
				}
				list.Add(variant);
			}
			Variants[(Family)f] = list;
		}
	}

	/// Every MeshInstance3D in the GLB, with its transform relative to the GLB root.
	private static Part[] LoadParts(string path)
	{
		var root = GD.Load<PackedScene>(path).Instantiate<Node3D>();
		var parts = new List<Part>();
		var found = root.FindChildren("*", "MeshInstance3D", true, false);
		if (root is MeshInstance3D self) found.Insert(0, self);
		foreach (var node in found)
		{
			var mi = (MeshInstance3D)node;
			var xf = Transform3D.Identity;
			for (Node? n = mi; n != null && n != root; n = n.GetParent()) xf = ((Node3D)n).Transform * xf;
			parts.Add(new Part(mi.Mesh, xf));
		}
		root.Free();
		return parts.ToArray();
	}

	private static Variant Pick(RandomNumberGenerator rng, params Family[] families)
	{
		var list = Variants[families[rng.RandiRange(0, families.Length - 1)]];
		return list[rng.RandiRange(0, list.Count - 1)];
	}

	/// Per-surface material: the kit names its materials "Rock" and "Snow".
	private static Material SurfaceMaterial(Variant v, Material? original) =>
		original?.ResourceName == "Snow" ? _snow : Materials[v.Family];

	private static Vector3 TerrainNormal(float x, float z) =>
		new Vector3(Terrain.HeightAt(x - 1f, z) - Terrain.HeightAt(x + 1f, z), 2f, Terrain.HeightAt(x, z - 1f) - Terrain.HeightAt(x, z + 1f)).Normalized();

	/// Place one rock on the terrain: random heading, a slight lean, sunk a little so it never floats on slopes.
	/// alignToGround tilts it to the terrain normal (scree lies on the slope). lodRanges overrides the defaults.
	private static void Place(Node3D parent, Variant v, float x, float z, float scale, RandomNumberGenerator rng, bool collide,
		bool alignToGround = false, (float begin, float end)[]? lodRanges = null, float sinkOverride = -1f, float widen = 1f)
	{
		float y = Terrain.HeightAt(x, z);
		// slope-aware sink: on steep ground the downhill side would otherwise hang in the air
		float slope = Mathf.Abs(Terrain.HeightAt(x + 1f, z) - Terrain.HeightAt(x - 1f, z)) + Mathf.Abs(Terrain.HeightAt(x, z + 1f) - Terrain.HeightAt(x, z - 1f));
		float sink = sinkOverride >= 0f ? sinkOverride : scale * (alignToGround ? 0.05f : 0.12f + Mathf.Min(slope, 2f) * 0.18f);
		var basis = Basis.FromEuler(new Vector3(rng.RandfRange(-0.08f, 0.08f), rng.RandfRange(0, Mathf.Tau), rng.RandfRange(-0.08f, 0.08f)));
		if (alignToGround)
		{
			var up = TerrainNormal(x, z);
			var tilt = new Basis(new Quaternion(Vector3.Up, up));
			basis = tilt * Basis.FromEuler(new Vector3(0, rng.RandfRange(0, Mathf.Tau), 0));
		}
		// widen > 1 stretches the footprint but not the height (a boulder becomes a massif)
		basis = basis * Basis.FromScale(new Vector3(scale * widen, scale, scale * widen));
		var rock = new Node3D { Transform = new Transform3D(basis, new Vector3(x, y - sink, z)) };
		var ranges = lodRanges ?? LodRanges;
		for (int lod = 0; lod < 3; lod++)
		{
			float end = lodRanges != null ? ranges[lod].end : ranges[lod].end * Mathf.Max(1f, scale * 0.6f); // big rocks stay detailed further out
			foreach (var part in v.Lods[lod])
			{
				var mi = new MeshInstance3D
				{
					Mesh = part.Mesh,
					Transform = part.Xf,
					VisibilityRangeBegin = ranges[lod].begin,
					VisibilityRangeBeginMargin = lod == 0 ? 0f : LodMargin,
					VisibilityRangeEnd = end,
					VisibilityRangeEndMargin = LodMargin,
					CastShadow = lod == 2 ? GeometryInstance3D.ShadowCastingSetting.Off : GeometryInstance3D.ShadowCastingSetting.On,
				};
				for (int sfc = 0; sfc < part.Mesh.GetSurfaceCount(); sfc++)
					mi.SetSurfaceOverrideMaterial(sfc, SurfaceMaterial(v, part.Mesh.SurfaceGetMaterial(sfc)));
				rock.AddChild(mi);
			}
		}
		if (collide && v.Hull != null)
		{
			var body = new StaticBody3D { Transform = v.HullXf };
			body.AddChild(new CollisionShape3D { Shape = v.Hull });
			rock.AddChild(body);
		}
		parent.AddChild(rock);
	}

	/// A rock's visual only (all three LODs on their ranges, no collision): for things that move, like the
	/// floating rocks of a gravity anomaly. Scale is applied by the caller's transform, not here.
	public static Node3D CreateVisual(RandomNumberGenerator rng, float scaleHint, params Family[] families)
	{
		EnsureLoaded();
		var v = Pick(rng, families);
		var node = new Node3D();
		for (int lod = 0; lod < 3; lod++)
			foreach (var part in v.Lods[lod])
			{
				var mi = new MeshInstance3D
				{
					Mesh = part.Mesh,
					Transform = part.Xf,
					VisibilityRangeBegin = LodRanges[lod].begin,
					VisibilityRangeBeginMargin = lod == 0 ? 0f : LodMargin,
					VisibilityRangeEnd = LodRanges[lod].end * Mathf.Max(1f, scaleHint),
					VisibilityRangeEndMargin = LodMargin,
					CastShadow = lod == 2 ? GeometryInstance3D.ShadowCastingSetting.Off : GeometryInstance3D.ShadowCastingSetting.On,
				};
				for (int sfc = 0; sfc < part.Mesh.GetSurfaceCount(); sfc++)
					mi.SetSurfaceOverrideMaterial(sfc, SurfaceMaterial(v, part.Mesh.SurfaceGetMaterial(sfc)));
				node.AddChild(mi);
			}
		return node;
	}

	/// The palette rock material of a family (for procedural rocks that should match the kit).
	public static Material MaterialFor(Family family)
	{
		EnsureLoaded();
		return Materials[family];
	}

	/// Small rock meshes (one per variant, the middle LOD) for pebble MultiMeshes.
	public static List<(Mesh mesh, Transform3D partXf, Material material)> SmallMeshes(Family family, int count, RandomNumberGenerator rng)
	{
		EnsureLoaded();
		var list = new List<(Mesh, Transform3D, Material)>();
		var all = Variants[family];
		int start = rng.RandiRange(0, all.Count - 1);
		for (int i = 0; i < count; i++)
		{
			var part = all[(start + i * 3) % all.Count].Lods[1][0];
			list.Add((part.Mesh, part.Xf, Materials[family]));
		}
		return list;
	}

	/// A small rock mesh for pebble MultiMeshes: LOD2 of a boulder or cracked rock, its node transform and material.
	public static (Mesh mesh, Transform3D partXf, Material material) PebbleMesh(RandomNumberGenerator rng)
	{
		EnsureLoaded();
		var v = Pick(rng, Family.AngularBoulder, Family.CrackedRock);
		var part = v.Lods[2][0];
		return (part.Mesh, part.Xf, Materials[v.Family]);
	}

	/// All rock placement for the current scene. `spawn` keeps its view over the basin clear; `station` stays clear.
	public static void Build(Node3D parent, Vector2 spawn, Vector2 station)
	{
		EnsureLoaded();
		var root = new Node3D { Name = "Rocks" };
		parent.AddChild(root);
		var rng = new RandomNumberGenerator { Seed = 2026 };

		bool ClearOfStation(float x, float z) => new Vector2(x, z).DistanceTo(station) > 13f && !Terrain.InGateFootprint(x, z, 12f);
		// the opening view: a cone from the spawn toward the basin (12 degrees left of -Z, +-32 degrees)
		bool InViewCone(float x, float z)
		{
			var d = new Vector2(x, z) - spawn;
			if (d.Length() < 3f) return true;
			float ang = Mathf.RadToDeg(Mathf.Atan2(-d.X, -d.Y)) - 12f;
			return d.Y < 0 && Mathf.Abs(ang) < 32f;
		}

		// 1) foreground framing at the edges of the first view: the dark rocky "ledge" the banner has
		(Vector2 at, Family f, float s)[] framing =
		{
			(new(-6.2f, -4.8f), Family.SchistTor, 1.2f), (new(-9f, -1f), Family.StonePillar, 1.2f),
			(new(5.6f, -6.8f), Family.CrackedRock, 0.95f), (new(7.5f, -2.5f), Family.AngularBoulder, 1.15f),
		};
		foreach (var (at, f, s) in framing)
			Place(root, Variants[f][rng.RandiRange(0, 4)], spawn.X + at.X, spawn.Y + at.Y, s, rng, collide: true);

		// 2) tors and pillars along the cliff lip, leaving the view open
		for (float x = -220f; x <= 160f; x += rng.RandfRange(7f, 16f))
		{
			float z = Terrain.EdgeZ(x) + rng.RandfRange(1f, 6f);
			if (InViewCone(x, z) || Terrain.PlateauFactor(x, z) < 0.9f || !ClearOfStation(x, z)) continue;
			Place(root, Pick(rng, Family.SchistTor, Family.StonePillar, Family.CrackedRock), x, z, rng.RandfRange(1f, 2.6f), rng, collide: true);
		}

		// 3) clusters on the plateau: one big rock and a few smaller ones each
		for (int c = 0; c < 18; c++)
		{
			var centre = spawn + new Vector2(rng.RandfRange(-120f, 120f), rng.RandfRange(-10f, 140f));
			if (InViewCone(centre.X, centre.Y) || !ClearOfStation(centre.X, centre.Y)) continue;
			int count = rng.RandiRange(2, 5);
			for (int i = 0; i < count; i++)
			{
				float x = centre.X + rng.RandfRange(-6f, 6f), z = centre.Y + rng.RandfRange(-6f, 6f);
				if (!ClearOfStation(x, z) || InViewCone(x, z)) continue;
				float s = i == 0 ? rng.RandfRange(1.1f, 2f) : rng.RandfRange(0.4f, 0.9f);
				Place(root, Pick(rng, Family.AngularBoulder, Family.CrackedRock, Family.LayeredSandstone, Family.SchistTor), x, z, s, rng, collide: s > 0.8f);
			}
		}

		// 4) the basin and the slope down: a sparse scatter out to ~1.4 km, bigger forms further away
		for (int i = 0; i < 420; i++)
		{
			float r = Mathf.Lerp(60f, 1400f, Mathf.Sqrt(rng.Randf()));
			float a = rng.RandfRange(-Mathf.Pi, Mathf.Pi);
			float x = spawn.X + Mathf.Sin(a) * r, z = spawn.Y - Mathf.Abs(Mathf.Cos(a)) * r * 0.9f - 20f;
			if (Terrain.PlateauFactor(x, z) > 0.2f) continue;
			float s = rng.RandfRange(0.8f, 1.6f) * Mathf.Lerp(1f, 2.4f, r / 1400f);
			Place(root, Pick(rng, Family.AngularBoulder, Family.CrackedRock, Family.LayeredSandstone, Family.SchistTor, Family.StonePillar), x, z, s, rng, collide: true);
		}

		BuildScree(root, spawn, station, rng, InViewCone);
		BuildPeaks(root, rng);
		BuildPebbles(root, spawn, station, rng);
	}

	/// Rubble fields: talus along the foot of the cliff, aprons around the plateau clusters, and a scatter across the basin.
	private static void BuildScree(Node3D root, Vector2 spawn, Vector2 station, RandomNumberGenerator rng, System.Func<float, float, bool> inViewCone)
	{
		// talus at the cliff foot (the steep stretch is ~30 m wide; rubble collects below it)
		for (float x = -200f; x <= 120f; x += rng.RandfRange(9f, 15f))
		{
			float z = Terrain.EdgeZ(x) - rng.RandfRange(30f, 55f);
			Place(root, Pick(rng, Family.Scree), x, z, rng.RandfRange(0.9f, 1.6f), rng, collide: false, alignToGround: true);
		}
		// aprons on the plateau, out of the opening view and away from the station
		for (int i = 0; i < 26; i++)
		{
			float x = spawn.X + rng.RandfRange(-130f, 130f), z = spawn.Y + rng.RandfRange(0f, 150f);
			if (inViewCone(x, z) || new Vector2(x, z).DistanceTo(station) < 16f || new Vector2(x, z).DistanceTo(spawn) < 10f || Terrain.InGateFootprint(x, z, 12f)) continue;
			if (Terrain.PlateauFactor(x, z) < 0.95f) continue;
			Place(root, Pick(rng, Family.Scree), x, z, rng.RandfRange(0.6f, 1.2f), rng, collide: false, alignToGround: true);
		}
		// basin
		for (int i = 0; i < 140; i++)
		{
			float r = Mathf.Lerp(80f, 1300f, Mathf.Sqrt(rng.Randf()));
			float a = rng.RandfRange(-Mathf.Pi, Mathf.Pi);
			float x = spawn.X + Mathf.Sin(a) * r, z = spawn.Y - Mathf.Abs(Mathf.Cos(a)) * r * 0.9f - 30f;
			if (Terrain.PlateauFactor(x, z) > 0.2f) continue;
			Place(root, Pick(rng, Family.Scree), x, z, rng.RandfRange(0.8f, 1.8f), rng, collide: false, alignToGround: true);
		}
	}

	/// Craggy hills in the basin, at Terrain.Crags (the terrain already rises into a mound under each): Tom's snowy
	/// peaks scaled 18-40x, sunk well into their mound, with a scree apron at the foot so rock and ground meet.
	private static void BuildPeaks(Node3D root, RandomNumberGenerator rng)
	{
		var ranges = new (float, float)[] { (0f, 700f), (700f, 1800f), (1800f, 20000f) };
		foreach (var c in Terrain.Crags)
		{
			Place(root, Pick(rng, Family.SnowyPeak), c.X, c.Z, c.Scale, rng, collide: true, lodRanges: ranges,
				sinkOverride: c.Scale * 0.45f, widen: c.Widen);
			// talus around the base: big scree fields where the crag meets the mound
			int aprons = rng.RandiRange(5, 8);
			for (int i = 0; i < aprons; i++)
			{
				float a = rng.RandfRange(0, Mathf.Tau);
				float d = c.Footprint * rng.RandfRange(0.55f, 0.95f);
				Place(root, Pick(rng, Family.Scree), c.X + Mathf.Cos(a) * d, c.Z + Mathf.Sin(a) * d, c.Scale * rng.RandfRange(0.18f, 0.3f), rng,
					collide: false, alignToGround: true, lodRanges: ranges);
			}
		}
		// peaks are far away: no shadows at all (the LOD loop only disables them for LOD2)
		foreach (var n in root.FindChildren("*", "MeshInstance3D", true, false))
			if (n is MeshInstance3D mi && mi.GetSurfaceOverrideMaterial(0) is ShaderMaterial sm && (sm == Materials[Family.SnowyPeak] || sm == _snow))
				mi.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
	}

	/// Foreground texture: a few hundred shrunk LOD2 rocks around the start, two MultiMeshes, no collision.
	private static void BuildPebbles(Node3D parent, Vector2 spawn, Vector2 station, RandomNumberGenerator rng)
	{
		foreach (var fam in new[] { Family.AngularBoulder, Family.CrackedRock })
		{
			var v = Variants[fam][2];
			var part = v.Lods[2][0];
			const int count = 260;
			var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = part.Mesh, InstanceCount = count };
			int placed = 0;
			for (int tries = 0; tries < count * 3 && placed < count; tries++)
			{
				float r = Mathf.Lerp(2f, 50f, Mathf.Pow(rng.Randf(), 1.5f));
				float a = rng.RandfRange(0, Mathf.Tau);
				float x = spawn.X + Mathf.Cos(a) * r, z = spawn.Y + Mathf.Sin(a) * r;
				if (new Vector2(x, z).DistanceTo(station) < 9f || new Vector2(x, z).DistanceTo(Story.PrintXZ) < 4f || Terrain.InGateFootprint(x, z, 12f) || Terrain.PlateauFactor(x, z) < 0.98f) continue;
				float s = rng.RandfRange(0.03f, 0.11f) * (rng.Randf() < 0.07f ? 2.5f : 1f);
				var basis = Basis.FromEuler(new Vector3(rng.RandfRange(-0.4f, 0.4f), rng.RandfRange(0, Mathf.Tau), rng.RandfRange(-0.4f, 0.4f))).Scaled(Vector3.One * s);
				mm.SetInstanceTransform(placed++, new Transform3D(basis, new Vector3(x, Terrain.HeightAt(x, z) - s * 0.2f, z)) * part.Xf);
			}
			mm.VisibleInstanceCount = placed;
			parent.AddChild(new MultiMeshInstance3D { Multimesh = mm, MaterialOverride = Materials[fam], CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		}
	}
}
