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
///   --autowalk=N      walk forward for N frames before the screenshot (tests footprints)
///   --gust            hold a full gust (tests blown dust)
///   --crag=i          stand in front of basin crag i (tests how crags meet the terrain)
///   --gate            stand in front of the ring gate, looking through it (the banner shot)
///   --nopost / --nopaper   start with the post pass / paper texture disabled
/// </summary>
public partial class Main : Node3D
{
	private string? _shotPath;
	private int _frames;
	private PlayerController _player = null!;
	private Vector2? _teleport;   // test hook: move the player mid-run to exercise terrain streaming
	private int _autoWalk;        // test hook: walk forward for this many frames, then take the screenshot

	public override void _Ready()
	{
		float sunElevation = 12f, shotYaw = 12f, shotPitch = -4f;
		bool forceGust = false;
		int autoWalk = 0;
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
			else if (a == "--gust") forceGust = true;
			else if (a == "--gate")
			{
				// stand in front of the ring gate's steps, looking through it (the banner shot)
				_teleport = Terrain.GateLocalToWorld(-6f, 78f);
				shotYaw = Mathf.RadToDeg(Terrain.GateYaw);
				shotPitch = 3f;
			}
			else if (a.StartsWith("--crag="))
			{
				// stand 4 footprints south of crag i (it then lies ahead, -Z): checks how crags meet the ground
				var c = Terrain.Crags[int.Parse(a["--crag=".Length..]) % Terrain.Crags.Length];
				_teleport = new Vector2(c.X, c.Z + c.Footprint * 4f);
			}
			else if (a.StartsWith("--autowalk=")) autoWalk = int.Parse(a["--autowalk=".Length..]);
			else if (a == "--nopost") noPost = true;
			else if (a == "--nopaper") noPaper = true;
		}

		AddChild(new Atmosphere { SunElevationDeg = sunElevation, ForceGust = forceGust });
		var s = Terrain.SpawnXZ;
		var player = new PlayerController { Position = new Vector3(s.X, Terrain.HeightAt(s.X, s.Y) + 0.05f, s.Y) };
		AddChild(new Dust { Player = player });   // before Terrain: registers the footprint globals
		AddChild(new Terrain { Follow = player });
		Landmarks.BuildMountains(this);
		Landmarks.BuildHorizon(this);
		Landmarks.BuildShelter(this, Terrain.StationXZ);
		Gate.Build(this);
		Rocks.Build(this, Terrain.SpawnXZ, Terrain.StationXZ);
		BuildAnomalies();

		AddChild(player);
		_player = player;
		_autoWalk = autoWalk;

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

	/// Gravity anomalies: one on the plateau, visible from the start; the rest out in the basin, by the slabs and
	/// toward the ring (the floating island is the biggest one of all, and these hint at it).
	private void BuildAnomalies()
	{
		var sp = Terrain.SpawnXZ;
		(Vector2 at, float radius, int big, int pebbles)[] sites =
		{
			(sp + new Vector2(-17f, -19f), 11f, 4, 120),  // plateau: in the left of the opening view, against the basin
			(new Vector2(110f, -190f), 16f, 6, 160),      // on the way down the slope
			(new Vector2(330f, -1180f), 22f, 8, 200),     // by the slabs
			(new Vector2(-300f, -2000f), 26f, 9, 220),    // under the ring
		};
		ulong seed = 11;
		foreach (var (at, r, big, peb) in sites)
			AddChild(new GravityAnomaly { Position = new Vector3(at.X, 0, at.Y), Radius = r, BigRocks = big, Pebbles = peb, Seed = seed++ });
	}

	public override void _Process(double delta)
	{
		if (_shotPath == null) return;
		_frames++;
		if (_teleport is { } t && _frames == 3)
			_player.GlobalPosition = new Vector3(t.X, Terrain.HeightAt(t.X, t.Y) + 0.3f, t.Y);
		if (_autoWalk > 0) _player.AutoMove = _frames < _autoWalk ? new Vector2(0, -1) : Vector2.Zero;
		// with a teleport, give the background rebuild time to finish and swap in
		int wait = _teleport != null ? 150 : _autoWalk > 0 ? _autoWalk + 20 : 12;
		if (_frames < wait) return;
		GetViewport().GetTexture().GetImage().SavePng(_shotPath);
		GD.Print($"screenshot written: {_shotPath}");
		GetTree().Quit();
	}
}
