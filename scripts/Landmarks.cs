using Godot;

namespace SpaceGame;

/// <summary>
/// Built scenery: far mountain silhouettes, the horizon landmarks and the station. (Rocks live in Rocks.cs.)
/// Static builders rather than nodes with logic: these are scenery and do nothing at runtime.
/// </summary>
public static class Landmarks
{
	/// Two far mountain ranges beyond the real terrain: a huge, pale silhouette that anchors the horizon.
	public static void BuildMountains(Node3D parent)
	{
		var layers = new (float z, Color c, float baseH, float amp, float freq, float seed)[]
		{
			(-11500, Palette.Faded.Lerp(Palette.Parchment, 0.40f), 150, 1100, 0.00022f, 5),
			(-9000, Palette.Faded.Lerp(Palette.Slate, 0.25f), 120, 650, 0.00035f, 19),
		};
		var shader = GD.Load<Shader>("res://shaders/ridge.gdshader");
		foreach (var l in layers)
		{
			var mat = new ShaderMaterial { Shader = shader };
			mat.SetShaderParameter("layer_color", l.c);
			mat.SetShaderParameter("base_height", l.baseH);
			mat.SetShaderParameter("amplitude", l.amp);
			mat.SetShaderParameter("frequency", l.freq);
			mat.SetShaderParameter("seed", l.seed);
			parent.AddChild(new MeshInstance3D
			{
				Mesh = new QuadMesh { Size = new Vector2(Mathf.Abs(l.z) * 8f, 2800) },
				MaterialOverride = mat,
				Position = new Vector3(0, 1200, l.z),
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			});
		}
	}

	/// Huge human-scale references on the horizon: dark slabs of the basin, and the banner's ring with a floating island inside it.
	/// Their size against the tiny walker is what sells the planet's scale.
	public static void BuildHorizon(Node3D parent)
	{
		var rng = new RandomNumberGenerator { Seed = 12 };
		// slabs: ~25 x 90 x 9 m, tilted a few degrees, standing in a loose group about 1.3 km out
		for (int i = 0; i < 6; i++)
		{
			float x = 380 + i * 55 + rng.RandfRange(-25, 25), z = -1250 - rng.RandfRange(0, 260);
			var size = new Vector3(rng.RandfRange(18, 30), rng.RandfRange(55, 110), rng.RandfRange(7, 11));
			parent.AddChild(new MeshInstance3D
			{
				Mesh = new BoxMesh { Size = size },
				Position = new Vector3(x, Terrain.HeightAt(x, z) + size.Y * 0.4f, z),
				RotationDegrees = new Vector3(rng.RandfRange(-3, 3), rng.RandfRange(-25, 25), rng.RandfRange(-4, 4)),
				MaterialOverride = Palette.Matte(i % 2 == 0 ? Palette.Petrol : Palette.Charcoal),
			});
		}

		// the ring: a built structure, not a smooth torus (that read as CG pasted onto the sky)
		const float R = Terrain.RingRadius;
		float rx = Terrain.RingXZ.X, rz = Terrain.RingXZ.Y;
		float centreY = Terrain.HeightAt(rx, rz) + R * 0.6f;
		BuildRing(parent, new Vector3(rx, centreY, rz), R, rng);
		BuildIsland(parent, new Vector3(rx + 20, centreY + 30, rz - 30));
	}

	/// The floating island inside the ring: Tom's island base (an upside-down mountain, flat top at y = 0, ragged
	/// underside), scaled 7x to ~310 m across, with the old station, mast and dark crown on top. It bobs slowly.
	/// Same haze as the ring (rock_hazed.gdshader), so the two read at one depth.
	private static void BuildIsland(Node3D parent, Vector3 top)
	{
		var island = new SlowBob { Name = "Island", Position = top, Amplitude = 3.5f, Period = 70f };
		parent.AddChild(island);
		const float scale = 7f;   // ~310 m across: fills the ring's opening like the banner's island (inner radius ~374 m)
		const string path = "res://assets/landmarks/island_base.glb";
		if (ResourceLoader.Exists(path))
		{
			var model = GD.Load<PackedScene>(path).Instantiate<Node3D>();
			var mat = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/rock_hazed.gdshader") };
			mat.SetShaderParameter("dark", Palette.Charcoal);
			mat.SetShaderParameter("light", Palette.Petrol.Lerp(Palette.Slate, 0.5f));
			foreach (var n in model.FindChildren("*", "MeshInstance3D", true, false))
			{
				var mi = (MeshInstance3D)n;
				mi.Transform = Transform3D.Identity;   // the file carries its Blender-scene position; we place it ourselves
				mi.MaterialOverride = mat;
				mi.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
			}
			model.Transform = new Transform3D(Basis.FromScale(Vector3.One * scale), Vector3.Zero);
			island.AddChild(model);
		}
		else
			island.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 120, BottomRadius = 0, Height = 120, RadialSegments = 10 }, Position = new Vector3(0, -60, 0), MaterialOverride = Palette.Matte(Palette.Petrol) });

		// what stands on it (the banner's island has buildings, turbines, a dish, a tree)
		var ringMat = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/landmark.gdshader") };
		island.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(34, 13, 20) }, Position = new Vector3(-26, 6, 0), MaterialOverride = ringMat });
		island.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 1.2f, BottomRadius = 1.2f, Height = 52 }, Position = new Vector3(-8, 26, 5), MaterialOverride = Palette.Matte(Palette.Petrol) });
		island.AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 18, Height = 28 }, Position = new Vector3(52, 12, -12), MaterialOverride = Palette.Matte(Palette.Charcoal) });
	}

	/// The ring: ~56 massive stone segments with a flat rectangular section (as in the banner), hairline gaps, slight
	/// misalignment, a few broken pieces and one missing; two half-buried footings where it meets the ground, which
	/// itself rises into mounds there (Terrain.RingMounds), with rubble around them.
	private static void BuildRing(Node3D parent, Vector3 centre, float r, RandomNumberGenerator rng)
	{
		var ring = new Node3D { Name = "Ring", Position = centre };
		parent.AddChild(ring);
		var mat = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/landmark.gdshader") };
		const int segments = 56;
		const float radial = 88f, depth = 64f;           // the band's width (in the ring's plane) and its thickness
		float arc = Mathf.Tau * r / segments;
		int missing = rng.RandiRange(8, 12);              // one segment gone, up on the left shoulder
		for (int i = 0; i < segments; i++)
		{
			if (i == missing) continue;
			float a = (i + 0.5f) / segments * Mathf.Tau;
			var dir = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
			var pos = dir * (r + rng.RandfRange(-2.5f, 2.5f)) + new Vector3(0, 0, rng.RandfRange(-3f, 3f));
			if (centre.Y + pos.Y < Terrain.HeightAt(centre.X + pos.X, centre.Z) - radial) continue;   // buried
			bool broken = rng.Randf() < 0.06f;
			float length = arc * (broken ? rng.RandfRange(0.45f, 0.7f) : 0.975f);   // 2.5% gaps between blocks
			var basis = new Basis(Vector3.Back, a + Mathf.Pi / 2f) * Basis.FromEuler(new Vector3(rng.RandfRange(-0.02f, 0.02f), rng.RandfRange(-0.02f, 0.02f), 0));
			ring.AddChild(new MeshInstance3D
			{
				Mesh = new BoxMesh { Size = new Vector3(length, radial * (broken ? rng.RandfRange(0.7f, 0.9f) : 1f), depth) },
				Transform = new Transform3D(basis, pos),
				MaterialOverride = mat,
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,   // 2+ km out: beyond the shadow range anyway
			});
		}

		// footings: stepped, half-buried blocks under each foot of the ring
		foreach (var fx in Terrain.RingFeetX)
		{
			float gy = Terrain.HeightAt(fx, centre.Z);
			for (int step = 0; step < 3; step++)
			{
				float w = 190f - step * 45f, h = 30f;
				parent.AddChild(new MeshInstance3D
				{
					Mesh = new BoxMesh { Size = new Vector3(w, h, w * 0.75f) },
					Position = new Vector3(fx + rng.RandfRange(-4, 4), gy - 6f + step * (h - 4f), centre.Z + rng.RandfRange(-4, 4)),
					RotationDegrees = new Vector3(0, rng.RandfRange(-4, 4), 0),
					MaterialOverride = mat,
					CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
				});
			}
		}
	}

	/// Squat brutalist shelter, a dish and a mast: the near orange landmark.
	public static void BuildShelter(Node3D parent, Vector2 xz)
	{
		var root = new Node3D { Position = new Vector3(xz.X, Terrain.HeightAt(xz.X, xz.Y), xz.Y), RotationDegrees = new Vector3(0, -25, 0) };
		parent.AddChild(root);
		void Box(Vector3 size, Vector3 pos, Color c) =>
			root.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = size }, Position = pos, MaterialOverride = Palette.Matte(c) });

		Box(new Vector3(7, 3, 4.2f), new Vector3(0, 1.5f, 0), Palette.Burnt);             // main block
		Box(new Vector3(1.4f, 2.2f, 0.2f), new Vector3(-1.6f, 1.1f, 2.15f), Palette.Vivid); // door panel
		Box(new Vector3(8, 0.3f, 5.2f), new Vector3(0, 0.15f, 0), Palette.Petrol);         // concrete plinth
		Box(new Vector3(0.3f, 7, 0.3f), new Vector3(3.8f, 3.5f, -1.5f), Palette.Burnt);    // mast

		root.AddChild(new MeshInstance3D
		{
			Mesh = new CylinderMesh { TopRadius = 1.6f, BottomRadius = 0.2f, Height = 0.6f },
			Position = new Vector3(-2.2f, 4.2f, -0.6f),
			RotationDegrees = new Vector3(-55, 0, 0),
			MaterialOverride = Palette.Matte(Palette.Burnt),
		});
		root.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.08f, BottomRadius = 0.08f, Height = 1.6f }, Position = new Vector3(-2.2f, 3.4f, -0.6f), MaterialOverride = Palette.Matte(Palette.Petrol) });

		var body = new StaticBody3D { Position = new Vector3(0, 1.5f, 0) };
		body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(7, 3, 4.2f) } });
		root.AddChild(body);
	}
}
