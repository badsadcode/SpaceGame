using Godot;

namespace SpaceGame;

/// <summary>
/// Visual acceptance scene: dark foreground, slate mountains, parchment sky, huge planet, orange research shelter.
/// Everything is built in code so the scene stays diff-friendly while the look is still being decided.
/// Run with  -- --shot=/path/out.png [--nopost] [--nopaper]  to write a screenshot and quit (used for verification).
/// </summary>
public partial class Main : Node3D
{
	private static readonly Color Charcoal = new("141B21");
	private static readonly Color Petrol = new("26363D");
	private static readonly Color Slate = new("52666D");
	private static readonly Color Faded = new("899492");
	private static readonly Color Parchment = new("E9CCA0");
	private static readonly Color Burnt = new("B94D20");
	private static readonly Color Vivid = new("F47732");

	private PlayerController _player = null!;
	private PostProcess _post = null!;
	private string? _shotPath;
	private int _frames;

	public override void _Ready()
	{
		foreach (var a in OS.GetCmdlineUserArgs())
			if (a.StartsWith("--sun=") && float.TryParse(a["--sun=".Length..], System.Globalization.CultureInfo.InvariantCulture, out var el)) _sunElevationDeg = el;
		_sunToward = SunDirection(_sunElevationDeg);
		SetGlobal("sun_dir", _sunToward);
		SetGlobal("wind", new Vector3(0.8f, 0.5f, 0.6f)); // xz direction (normalised in shader), y = strength

		BuildEnvironment();
		BuildGround();
		BuildMountains();
		BuildLandmarks();
		BuildShelter(new Vector3(7, Terrain.HeightAt(7, -22), -22));
		BuildRocks();

		_player = new PlayerController { Position = new Vector3(0, Terrain.HeightAt(0, 0) + 0.05f, 0) };
		AddChild(_player);

		_post = new PostProcess();
		AddChild(_post);

		foreach (var a in OS.GetCmdlineUserArgs())
		{
			if (a.StartsWith("--shot=")) _shotPath = a["--shot=".Length..];
			if (a == "--nopost") _post.SetEnabled(false);
			if (a == "--nopaper") _post.SetPaper(false);
		}
		if (_shotPath != null)
		{
			Input.MouseMode = Input.MouseModeEnum.Visible;
			_player.SetLook(Mathf.DegToRad(12), Mathf.DegToRad(4));
		}
	}

	public override void _Process(double delta)
	{
		if (_shotPath == null || ++_frames < 12) return;
		GetViewport().GetTexture().GetImage().SavePng(_shotPath);
		GD.Print($"screenshot written: {_shotPath}");
		GetTree().Quit();
	}

	/// Direction the sun sits in the sky (towards the sun). Low, warm and a little in front of the player so shadows fall toward the camera.
	private Vector3 _sunToward;
	private float _sunElevationDeg = 12f;

	/// Horizontal heading is fixed (front-right of the start view); only the elevation changes between times of day.
	private static Vector3 SunDirection(float elevationDeg)
	{
		float e = Mathf.DegToRad(elevationDeg);
		var h = new Vector2(0.748f, -0.664f);
		return new Vector3(h.X * Mathf.Cos(e), Mathf.Sin(e), h.Y * Mathf.Cos(e)).Normalized();
	}

	private static void SetGlobal(string name, Vector3 v)
	{
		try { RenderingServer.GlobalShaderParameterAdd(name, RenderingServer.GlobalShaderParameterType.Vec3, v); }
		catch { }
		RenderingServer.GlobalShaderParameterSet(name, v);
	}

	private void BuildEnvironment()
	{
		var skyMat = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/sky.gdshader") };
		skyMat.SetShaderParameter("sun_dir", _sunToward);
		var env = new Godot.Environment
		{
			BackgroundMode = Godot.Environment.BGMode.Sky,
			Sky = new Sky { SkyMaterial = skyMat },
			// Light the scene from the sky itself: ambient and reflections both come from the sky shader.
			AmbientLightSource = Godot.Environment.AmbientSource.Sky,
			AmbientLightEnergy = 0.5f,
			ReflectedLightSource = Godot.Environment.ReflectionSource.Sky,
			// Filmic roll-off; the palette pass runs after tonemapping (the canvas reads the tonemapped image).
			TonemapMode = Godot.Environment.ToneMapper.Filmic,
			TonemapExposure = 1.0f,
			SsaoEnabled = true,
			SsaoRadius = 2.5f,
			SsaoIntensity = 2.2f,
			SsaoPower = 1.6f,
			GlowEnabled = true,
			GlowIntensity = 0.5f,
			GlowStrength = 0.9f,
			GlowBloom = 0.0f,
			GlowHdrThreshold = 1.1f,
			// Distance haze (depth fog) tinted by the palette, plus volumetric scattering for shafts and depth.
			FogEnabled = true,
			FogLightColor = Faded,
			FogDensity = 0.00045f,
			FogSkyAffect = 0.0f,
			FogAerialPerspective = 0.45f,
			VolumetricFogEnabled = true,
			VolumetricFogDensity = 0.0022f,
			VolumetricFogAlbedo = Slate,
			VolumetricFogLength = 220f,
			VolumetricFogAnisotropy = 0.55f,
		};
		AddChild(new WorldEnvironment { Environment = env });

		var sun = new DirectionalLight3D
		{
			LightColor = new Color("F6D9A6"),
			LightEnergy = 3.4f,
			LightAngularDistance = 1.2f,           // soft penumbrae (PCSS)
			ShadowEnabled = true,
			ShadowBlur = 1.2f,
			DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel4Splits,
			DirectionalShadowMaxDistance = 400f,
			LightVolumetricFogEnergy = 1.4f,
		};
		AddChild(sun);
		sun.LookAt(sun.GlobalPosition - _sunToward, Vector3.Up);

		// Low sun = warmer and redder; higher sun = paler.
		float warm = Mathf.Clamp(1f - _sunElevationDeg / 40f, 0f, 1f);
		sun.LightColor = new Color("FFF0D2").Lerp(new Color("F2B574"), warm);

		// Soft ground-bounce fill from behind the camera: lifts silhouettes without flattening the key light. No shadows.
		var bounce = new DirectionalLight3D { LightColor = new Color("C9A97E"), LightEnergy = 0.55f, ShadowEnabled = false, LightSpecular = 0f };
		AddChild(bounce);
		bounce.LookAt(bounce.GlobalPosition + new Vector3(0.30f, 0.35f, -0.88f), Vector3.Up);
	}

	private void BuildGround()
	{
		AddChild(new Terrain());
		// Far apron beyond the authored terrain, hidden by haze.
		var mat = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/ground.gdshader") };
		AddChild(new MeshInstance3D { Mesh = new PlaneMesh { Size = new Vector2(60000, 60000) }, MaterialOverride = mat, Position = new Vector3(0, -0.05f, 0), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
	}

	/// Two far mountain ranges beyond the real terrain: a huge, pale silhouette that anchors the horizon.
	private void BuildMountains()
	{
		var layers = new (float z, Color c, float baseH, float amp, float freq, float seed)[]
		{
			(-11500, Faded.Lerp(Parchment, 0.40f), 150, 1100, 0.00022f, 5),
			(-9000, Faded.Lerp(Slate, 0.25f), 120, 650, 0.00035f, 19),
		};
		foreach (var l in layers)
		{
			var mat = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/ridge.gdshader") };
			mat.SetShaderParameter("layer_color", l.c);
			mat.SetShaderParameter("base_height", l.baseH);
			mat.SetShaderParameter("amplitude", l.amp);
			mat.SetShaderParameter("frequency", l.freq);
			mat.SetShaderParameter("seed", l.seed);
			AddChild(new MeshInstance3D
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
	private void BuildLandmarks()
	{
		var rng = new RandomNumberGenerator { Seed = 12 };
		// slabs: ~25 x 90 x 9 m, tilted a few degrees, standing in a loose group about 1.3 km out
		for (int i = 0; i < 6; i++)
		{
			float x = 380 + i * 55 + rng.RandfRange(-25, 25), z = -1250 - rng.RandfRange(0, 260);
			var size = new Vector3(rng.RandfRange(18, 30), rng.RandfRange(55, 110), rng.RandfRange(7, 11));
			AddChild(new MeshInstance3D
			{
				Mesh = new BoxMesh { Size = size },
				Position = new Vector3(x, Terrain.HeightAt(x, z) + size.Y * 0.4f, z),
				RotationDegrees = new Vector3(rng.RandfRange(-3, 3), rng.RandfRange(-25, 25), rng.RandfRange(-4, 4)),
				MaterialOverride = Matte(i % 2 == 0 ? Petrol : Charcoal),
			});
		}

		// the ring: upright torus, about 600 m across, a third buried; the island hangs in its opening
		const float R = 420f;
		float rx = -380, rz = -2350;
		float centreY = Terrain.HeightAt(rx, rz) + R * 0.6f;
		AddChild(new MeshInstance3D
		{
			Mesh = new TorusMesh { InnerRadius = R - 46, OuterRadius = R + 46, Rings = 64, RingSegments = 24 },
			Position = new Vector3(rx, centreY, rz),
			RotationDegrees = new Vector3(90, 0, 0),
			// The ring stays burnt orange at any distance (as in the banner): it opts out of the haze.
			MaterialOverride = new StandardMaterial3D { AlbedoColor = Burnt.Lerp(Parchment, 0.12f), Roughness = 1f, DisableFog = true },
		});
		var island = new Node3D { Position = new Vector3(rx + 20, centreY + 30, rz - 30) };
		AddChild(island);
		island.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 130, BottomRadius = 0, Height = 120, RadialSegments = 10 }, Position = new Vector3(0, -60, 0), MaterialOverride = Matte(Petrol) });
		island.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(34, 13, 20) }, Position = new Vector3(-26, 6, 0), MaterialOverride = Matte(Burnt) });
		island.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 1.2f, BottomRadius = 1.2f, Height = 52 }, Position = new Vector3(-8, 26, 5), MaterialOverride = Matte(Petrol) });
		island.AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 18, Height = 28 }, Position = new Vector3(52, 12, -12), MaterialOverride = Matte(Charcoal) });
	}

	private static StandardMaterial3D Matte(Color c) => new() { AlbedoColor = c, Roughness = 1f, MetallicSpecular = 0f };

	/// Squat brutalist shelter, a dish and a mast: the one orange landmark in the frame.
	private void BuildShelter(Vector3 at)
	{
		var root = new Node3D { Position = at, RotationDegrees = new Vector3(0, -25, 0) };
		AddChild(root);
		void Box(Vector3 size, Vector3 pos, Color c) =>
			root.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = size }, Position = pos, MaterialOverride = Matte(c) });

		Box(new Vector3(7, 3, 4.2f), new Vector3(0, 1.5f, 0), Burnt);          // main block
		Box(new Vector3(1.4f, 2.2f, 0.2f), new Vector3(-1.6f, 1.1f, 2.15f), Vivid); // door panel
		Box(new Vector3(8, 0.3f, 5.2f), new Vector3(0, 0.15f, 0), Petrol);     // concrete plinth
		Box(new Vector3(0.3f, 7, 0.3f), new Vector3(3.8f, 3.5f, -1.5f), Burnt); // mast

		var dish = new MeshInstance3D
		{
			Mesh = new CylinderMesh { TopRadius = 1.6f, BottomRadius = 0.2f, Height = 0.6f },
			Position = new Vector3(-2.2f, 4.2f, -0.6f),
			RotationDegrees = new Vector3(-55, 0, 0),
			MaterialOverride = Matte(Burnt),
		};
		root.AddChild(dish);
		root.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.08f, BottomRadius = 0.08f, Height = 1.6f }, Position = new Vector3(-2.2f, 3.4f, -0.6f), MaterialOverride = Matte(Petrol) });
	}

	/// Clusters of tilted, half-buried slabs: a few big forms with a scatter of small ones, not uniform litter.
	private void BuildRocks()
	{
		var rng = new RandomNumberGenerator { Seed = 6 };
		for (int cluster = 0; cluster < 11; cluster++)
		{
			var centre = new Vector2(rng.RandfRange(-70, 70), rng.RandfRange(-130, -8));
			if (Mathf.Abs(centre.X) < 6 && centre.Y > -14) continue;      // keep the start clear
			if (centre.DistanceTo(new Vector2(7, -22)) < 18) continue;     // keep the station clear
			int count = rng.RandiRange(3, 6);
			for (int i = 0; i < count; i++)
			{
				float big = i == 0 ? 1f : rng.RandfRange(0.25f, 0.6f);
				var size = new Vector3(rng.RandfRange(1.2f, 3.4f), rng.RandfRange(1.4f, 4.5f), rng.RandfRange(1.2f, 3.4f)) * big * 1.6f;
				float px = centre.X + rng.RandfRange(-5, 5), pz = centre.Y + rng.RandfRange(-5, 5);
				var pos = new Vector3(px, Terrain.HeightAt(px, pz) + size.Y * 0.28f, pz);
				AddChild(new MeshInstance3D
				{
					Mesh = new BoxMesh { Size = size },
					Position = pos,
					RotationDegrees = new Vector3(rng.RandfRange(-14, 14), rng.RandfRange(0, 180), rng.RandfRange(-14, 14)),
					MaterialOverride = Matte(i % 3 == 0 ? Slate : Petrol),
				});
			}
		}
	}
}
