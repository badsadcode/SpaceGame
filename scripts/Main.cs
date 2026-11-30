using Godot;

namespace SpaceGame;

/// <summary>
/// Entry point for the current test scene. Builds the world in order (atmosphere first: it registers the global
/// shader parameters the terrain shader needs), then the player and the post-processing pass.
///
/// Command line (after "--"):
///   --shot=path.png   render ~12 frames, save a screenshot, quit (used for headless visual checks)
///   --sun=deg         sun elevation in degrees (default 12)
///   --nopost / --nopaper   start with the post pass / paper texture disabled
/// </summary>
public partial class Main : Node3D
{
	private string? _shotPath;
	private int _frames;

	public override void _Ready()
	{
		float sunElevation = 12f;
		bool noPost = false, noPaper = false;
		foreach (var a in OS.GetCmdlineUserArgs())
		{
			if (a.StartsWith("--shot=")) _shotPath = a["--shot=".Length..];
			else if (a.StartsWith("--sun=") && float.TryParse(a["--sun=".Length..], System.Globalization.CultureInfo.InvariantCulture, out var el)) sunElevation = el;
			else if (a == "--nopost") noPost = true;
			else if (a == "--nopaper") noPaper = true;
		}

		AddChild(new Atmosphere { SunElevationDeg = sunElevation });
		AddChild(new Terrain());
		Landmarks.BuildMountains(this);
		Landmarks.BuildHorizon(this);
		Landmarks.BuildShelter(this, Terrain.StationXZ);
		Landmarks.BuildRocks(this, Terrain.SpawnXZ, Terrain.StationXZ);
		Landmarks.BuildStones(this, Terrain.SpawnXZ, Terrain.StationXZ);

		var s = Terrain.SpawnXZ;
		var player = new PlayerController { Position = new Vector3(s.X, Terrain.HeightAt(s.X, s.Y) + 0.05f, s.Y) };
		AddChild(player);

		var post = new PostProcess();
		AddChild(post);
		if (noPost) post.SetEnabled(false);
		if (noPaper) post.SetPaper(false);

		if (_shotPath != null)
		{
			Input.MouseMode = Input.MouseModeEnum.Visible;
			player.SetLook(Mathf.DegToRad(12), Mathf.DegToRad(-4)); // looking out and slightly down over the basin
		}
	}

	public override void _Process(double delta)
	{
		if (_shotPath == null || ++_frames < 12) return;
		GetViewport().GetTexture().GetImage().SavePng(_shotPath);
		GD.Print($"screenshot written: {_shotPath}");
		GetTree().Quit();
	}
}
