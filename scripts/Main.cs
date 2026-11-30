using Godot;

namespace SpaceGame;

/// <summary>
/// Entry point for the current test scene. Builds the world in order (atmosphere first: it registers the global
/// shader parameters the terrain shader needs), then the player and the post-processing pass.
///
/// Command line (after "--"):
///   --shot=path.png   render ~12 frames, save a screenshot, quit (used for headless visual checks)
///   --sun=deg         sun elevation in degrees (default 12)
///   --yaw=deg --pitch=deg   camera framing for the screenshot (default 12 / -4)
///   --teleport=x,z    move the player there on frame 3 (tests the near-terrain patch following the player)
///   --nopost / --nopaper   start with the post pass / paper texture disabled
/// </summary>
public partial class Main : Node3D
{
	private string? _shotPath;
	private int _frames;
	private PlayerController _player = null!;
	private Vector2? _teleport;   // test hook: move the player mid-run to exercise terrain streaming

	public override void _Ready()
	{
		float sunElevation = 12f, shotYaw = 12f, shotPitch = -4f;
		bool noPost = false, noPaper = false;
		foreach (var a in OS.GetCmdlineUserArgs())
		{
			if (a.StartsWith("--shot=")) _shotPath = a["--shot=".Length..];
			else if (a.StartsWith("--sun=") && float.TryParse(a["--sun=".Length..], System.Globalization.CultureInfo.InvariantCulture, out var el)) sunElevation = el;
			else if (a.StartsWith("--yaw=")) shotYaw = float.Parse(a["--yaw=".Length..], System.Globalization.CultureInfo.InvariantCulture);
			else if (a.StartsWith("--pitch=")) shotPitch = float.Parse(a["--pitch=".Length..], System.Globalization.CultureInfo.InvariantCulture);
			else if (a.StartsWith("--teleport="))
			{
				var p = a["--teleport=".Length..].Split(',');
				_teleport = new Vector2(float.Parse(p[0], System.Globalization.CultureInfo.InvariantCulture), float.Parse(p[1], System.Globalization.CultureInfo.InvariantCulture));
			}
			else if (a == "--nopost") noPost = true;
			else if (a == "--nopaper") noPaper = true;
		}

		AddChild(new Atmosphere { SunElevationDeg = sunElevation });
		var s = Terrain.SpawnXZ;
		var player = new PlayerController { Position = new Vector3(s.X, Terrain.HeightAt(s.X, s.Y) + 0.05f, s.Y) };
		AddChild(new Terrain { Follow = player });
		Landmarks.BuildMountains(this);
		Landmarks.BuildHorizon(this);
		Landmarks.BuildShelter(this, Terrain.StationXZ);
		Landmarks.BuildRocks(this, Terrain.SpawnXZ, Terrain.StationXZ);
		Landmarks.BuildStones(this, Terrain.SpawnXZ, Terrain.StationXZ);

		AddChild(player);
		_player = player;

		var post = new PostProcess();
		AddChild(post);
		if (noPost) post.SetEnabled(false);
		if (noPaper) post.SetPaper(false);

		if (_shotPath != null)
		{
			Input.MouseMode = Input.MouseModeEnum.Visible;
			player.SetLook(Mathf.DegToRad(shotYaw), Mathf.DegToRad(shotPitch)); // default: out and slightly down over the basin
		}
	}

	public override void _Process(double delta)
	{
		if (_shotPath == null) return;
		_frames++;
		if (_teleport is { } t && _frames == 3)
			_player.GlobalPosition = new Vector3(t.X, Terrain.HeightAt(t.X, t.Y) + 0.3f, t.Y);
		// with a teleport, give the background rebuild time to finish and swap in
		if (_frames < (_teleport != null ? 150 : 12)) return;
		GetViewport().GetTexture().GetImage().SavePng(_shotPath);
		GD.Print($"screenshot written: {_shotPath}");
		GetTree().Quit();
	}
}
