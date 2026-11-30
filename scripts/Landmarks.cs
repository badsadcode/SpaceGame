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

		// the ring: upright torus about 840 m across, partly buried; the island hangs in its opening
		const float R = 420f;
		float rx = -380, rz = -2350;
		float centreY = Terrain.HeightAt(rx, rz) + R * 0.6f;
		parent.AddChild(new MeshInstance3D
		{
			Mesh = new TorusMesh { InnerRadius = R - 46, OuterRadius = R + 46, Rings = 64, RingSegments = 24 },
			Position = new Vector3(rx, centreY, rz),
			RotationDegrees = new Vector3(90, 0, 0),
			// Its own lighter, warmer haze (see landmark.gdshader): in the atmosphere, but still orange.
			MaterialOverride = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/landmark.gdshader") },
		});
		var island = new Node3D { Position = new Vector3(rx + 20, centreY + 30, rz - 30) };
		parent.AddChild(island);
		island.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 130, BottomRadius = 0, Height = 120, RadialSegments = 10 }, Position = new Vector3(0, -60, 0), MaterialOverride = Palette.Matte(Palette.Petrol) });
		island.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(34, 13, 20) }, Position = new Vector3(-26, 6, 0), MaterialOverride = Palette.Matte(Palette.Burnt) });
		island.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 1.2f, BottomRadius = 1.2f, Height = 52 }, Position = new Vector3(-8, 26, 5), MaterialOverride = Palette.Matte(Palette.Petrol) });
		island.AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 18, Height = 28 }, Position = new Vector3(52, 12, -12), MaterialOverride = Palette.Matte(Palette.Charcoal) });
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
