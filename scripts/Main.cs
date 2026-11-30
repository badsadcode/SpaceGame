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
///   --open=terminal|journal   open the nearest terminal / the journal before the screenshot
///   --at=door|print           stand at the Station 06 door / just south of the predicted footprint
///   --export-terrain=dir      write terrain_area.obj, heights.bin/json and pois.json for modelling, then quit
///   --nopost / --nopaper   start with the post pass / paper texture disabled
/// </summary>
public partial class Main : Node3D
{
	private string? _shotPath;
	private int _frames;
	private PlayerController _player = null!;
	private Vector2? _teleport;   // test hook: move the player mid-run to exercise terrain streaming
	private int _autoWalk;        // test hook: walk forward for this many frames, then take the screenshot
	private string? _openPanel;   // test hook: open "terminal" or "journal" before the screenshot

	public override void _Ready()
	{
		float sunElevation = 12f, shotYaw = 12f, shotPitch = -4f;
		bool forceGust = false;
		int autoWalk = 0;
		string? exportDir = null;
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
			else if (a.StartsWith("--export-terrain=")) exportDir = a["--export-terrain=".Length..];
			else if (a.StartsWith("--open=")) _openPanel = a["--open=".Length..];
			else if (a == "--at=door") _teleport = Story.DoorXZ + new Vector2(0.5f, 1.2f);
			else if (a == "--at=print") _teleport = Story.PrintXZ + new Vector2(0f, 3.5f);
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

		if (exportDir != null)
		{
			TerrainExport.Run(exportDir, AnomalySites());
			GetTree().Quit();
			return;
		}

		AddChild(new Hud());   // first, so everything else can talk to it
		AddChild(new Atmosphere { SunElevationDeg = sunElevation, ForceGust = forceGust });
		var s = Terrain.SpawnXZ;
		var player = new PlayerController { Position = new Vector3(s.X, Terrain.HeightAt(s.X, s.Y) + 0.05f, s.Y) };
		var dust = new Dust { Player = player };
		AddChild(dust);   // before Terrain: registers the footprint globals
		var terrain = new Terrain { Follow = player };
		AddChild(terrain);
		Landmarks.BuildMountains(this);
		Landmarks.BuildHorizon(this);
		Landmarks.BuildShelter(this, Terrain.StationXZ);
		Gate.Build(this);
		Rocks.Build(this, Terrain.SpawnXZ, Terrain.StationXZ);
		BuildAnomalies();

		AddChild(player);
		_player = player;
		AddChild(new FlyCam { Player = player, Terrain = terrain });
		AddChild(new Story());
		dust.Pin(Story.PrintXZ, Story.PrintDirection, 1f);   // the footprint the station recorded: there before you are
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
	private static readonly (string name, Vector2 at, float radius, int big, int pebbles)[] Anomalies =
	{
		("Anomaly: plateau", Terrain.SpawnXZ + new Vector2(-17f, -19f), 11f, 4, 120),  // in the left of the opening view
		("Anomaly: slope", new Vector2(110f, -190f), 16f, 6, 160),                     // on the way down the slope
		("Anomaly: slabs", new Vector2(330f, -1180f), 22f, 8, 200),                     // by the slabs
		("Anomaly: under the ring", new Vector2(-300f, -2000f), 26f, 9, 220),           // under the ring
	};

	private static (string, Vector2, float)[] AnomalySites() =>
		System.Array.ConvertAll(Anomalies, a => (a.name, a.at, a.radius));

	private void BuildAnomalies()
	{
		ulong seed = 11;
		foreach (var (_, at, r, big, peb) in Anomalies)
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
		if (_openPanel != null && _frames == 8)
		{
			if (_openPanel == "terminal") Interactable.Nearest(_player.GlobalPosition)?.OnUse?.Invoke();
			else if (_openPanel == "journal") Hud.Instance?.ToggleJournal();
		}
		int wait = _teleport != null ? 150 : _autoWalk > 0 ? _autoWalk + 20 : _openPanel != null ? 30 : 12;
		if (_frames < wait) return;
		GetViewport().GetTexture().GetImage().SavePng(_shotPath);
		GD.Print($"screenshot written: {_shotPath}");
		GetTree().Quit();
	}
}
