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
		BuildEnvironment();
		BuildGround();
		BuildMountains();
		BuildShelter(new Vector3(7, 0, -22));
		BuildRocks();

		_player = new PlayerController { Position = new Vector3(0, 0.05f, 0) };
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

	private void BuildEnvironment()
	{
		var skyMat = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/sky.gdshader") };
		var env = new Godot.Environment
		{
			BackgroundMode = Godot.Environment.BGMode.Sky,
			Sky = new Sky { SkyMaterial = skyMat },
			AmbientLightSource = Godot.Environment.AmbientSource.Color,
			AmbientLightColor = Slate,
			AmbientLightEnergy = 0.9f,
			// Linear tone mapping: the palette pass does the look, so avoid a second filmic curve.
			TonemapMode = Godot.Environment.ToneMapper.Linear,
			FogEnabled = true,
			FogLightColor = Faded,
			FogDensity = 0.0025f,
			FogSkyAffect = 0.0f,
		};
		AddChild(new WorldEnvironment { Environment = env });

		var sun = new DirectionalLight3D
		{
			LightColor = Parchment,
			LightEnergy = 1.6f,
			ShadowEnabled = true,
			RotationDegrees = new Vector3(-18, 28, 0),
		};
		AddChild(sun);
	}

	private void BuildGround()
	{
		var mat = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/ground.gdshader") };
		AddChild(new MeshInstance3D { Mesh = new PlaneMesh { Size = new Vector2(1200, 1200) }, MaterialOverride = mat });
		var body = new StaticBody3D();
		body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(1200, 1, 1200) }, Position = new Vector3(0, -0.5f, 0) });
		AddChild(body);
	}

	/// Flat silhouette layers: the farther, the paler (atmospheric perspective without physical fog).
	private void BuildMountains()
	{
		var layers = new (float z, Color c, float baseH, float amp, float freq, float seed)[]
		{
			(-900, Faded, 30, 90, 0.004f, 3),
			(-650, Slate, 18, 85, 0.006f, 11),
			(-420, Petrol.Lerp(Slate, 0.35f), 8, 70, 0.009f, 27),
			(-260, Petrol, 2, 40, 0.014f, 41),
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
				Mesh = new QuadMesh { Size = new Vector2(Mathf.Abs(l.z) * 3.2f, 260) },
				MaterialOverride = mat,
				Position = new Vector3(0, 100, l.z),
				CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			});
		}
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

	private void BuildRocks()
	{
		var rng = new RandomNumberGenerator { Seed = 6 };
		for (int i = 0; i < 24; i++)
		{
			var size = new Vector3(rng.RandfRange(0.6f, 3.2f), rng.RandfRange(0.4f, 2.4f), rng.RandfRange(0.6f, 3.2f));
			var pos = new Vector3(rng.RandfRange(-30, 30), size.Y * 0.4f, rng.RandfRange(-60, -4));
			if (Mathf.Abs(pos.X) < 2.5f && pos.Z > -10) continue; // keep the start clear
			AddChild(new MeshInstance3D
			{
				Mesh = new BoxMesh { Size = size },
				Position = pos,
				RotationDegrees = new Vector3(rng.RandfRange(-8, 8), rng.RandfRange(0, 180), rng.RandfRange(-8, 8)),
				MaterialOverride = Matte(i % 5 == 0 ? Slate : Petrol),
			});
		}
	}
}
