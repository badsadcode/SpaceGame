using Godot;

namespace SpaceGame;

/// <summary>
/// Footprints, footstep puffs and wind-blown dust.
///
/// Footprints live in a CPU "trail map": a 512x512 grid (6 cm per texel, ~31 m across) centred near the player.
/// Each footstep stamps an oriented oval dent into it; every cell slowly relaxes back to flat, much faster in gusts
/// (the wind fills the tracks in). The grid is uploaded as a texture ~10 times a second and the ground shader reads it
/// through global uniforms (trail_tex, trail_rect) to darken and dent the dust. When the player moves away from the
/// window's centre, the grid scrolls by whole texels so tracks stay put in the world.
/// </summary>
public partial class Dust : Node3D
{
	private const int Res = 512;
	private const float Texel = 0.06f;
	private const float Span = Res * Texel;          // ~30.7 m
	private const float ScrollDistance = 6f;          // re-centre the window when the player is this far off-centre
	private const float UploadInterval = 0.1f;

	// Tracks relax over ~4 minutes in calm air, ~10 s in a full gust.
	private const float CalmFadePerSecond = 1f / 240f, GustFadePerSecond = 1f / 10f;

	public PlayerController? Player { get; set; }

	/// Prints that never fade (the story's predicted footprint): re-stamped every upload while inside the window.
	private readonly System.Collections.Generic.List<(Vector2 at, Vector2 dir, float strength)> _pinned = new();

	public void Pin(Vector2 at, Vector2 dir, float strength) => _pinned.Add((at, dir.Normalized(), strength));

	private readonly float[] _trail = new float[Res * Res];
	private readonly byte[] _bytes = new byte[Res * Res];
	private Vector2I _originTexel;  // world texel coordinate of grid cell (0,0)
	private ImageTexture _tex = null!;
	private float _uploadTimer;
	private bool _dirty = true;

	private GpuParticles3D[] _puffs = null!;
	private int _nextPuff;
	private GpuParticles3D _gustDust = null!;
	private GpuParticles3D[] _trickles = null!;
	private int _nextTrickle;

	public override void _Ready()
	{
		_tex = ImageTexture.CreateFromImage(Image.CreateFromData(Res, Res, false, Image.Format.R8, _bytes));
		// Register the globals first (Recentre updates trail_rect), and before the ground shader compiles:
		// Main creates Dust before Terrain.
		RenderingServer.GlobalShaderParameterAdd("trail_tex", RenderingServer.GlobalShaderParameterType.Sampler2D, _tex);
		RenderingServer.GlobalShaderParameterAdd("trail_rect", RenderingServer.GlobalShaderParameterType.Vec4, TrailRect());
		var start = Player != null ? new Vector2(Player.Position.X, Player.Position.Z) : Vector2.Zero;
		Recentre(start, clear: true);

		var soft = SoftDotTexture();
		_puffs = new GpuParticles3D[6];
		for (int i = 0; i < _puffs.Length; i++) { _puffs[i] = MakePuff(soft); AddChild(_puffs[i]); }
		_trickles = new GpuParticles3D[4];
		for (int i = 0; i < _trickles.Length; i++) { _trickles[i] = MakeTrickle(soft); AddChild(_trickles[i]); }
		_gustDust = MakeGustDust(soft);
		AddChild(_gustDust);

		if (Player != null) Player.Footstep += OnFootstep;
	}

	public override void _Process(double delta)
	{
		float dt = (float)delta;
		if (Player != null)
		{
			var p = new Vector2(Player.GlobalPosition.X, Player.GlobalPosition.Z);
			var centre = ((Vector2)_originTexel + new Vector2(Res, Res) * 0.5f) * Texel;
			if (p.DistanceTo(centre) > ScrollDistance) Recentre(p, clear: false);

			// gust dust streams travel with the player, emitted upwind
			var w = Atmosphere.WindDirection;
			_gustDust.GlobalPosition = Player.GlobalPosition + new Vector3(-w.X, 0, -w.Z) * 12f + Vector3.Up * 0.6f;
			_gustDust.AmountRatio = Mathf.Clamp((Atmosphere.Gust - 0.35f) / 0.65f, 0f, 1f);
			if (_gustDust.ProcessMaterial is ParticleProcessMaterial pm)
			{
				pm.Direction = w;
				pm.Gravity = w * 2.5f * Atmosphere.Gust;
			}
		}

		_uploadTimer += dt;
		if (_uploadTimer < UploadInterval) return;
		float fade = Mathf.Lerp(CalmFadePerSecond, GustFadePerSecond, Mathf.Clamp((Atmosphere.Gust - 0.3f) / 0.7f, 0f, 1f)) * _uploadTimer;
		_uploadTimer = 0f;
		foreach (var (at, dir, strength) in _pinned) StampFootprint(at, dir, strength);
		bool any = false;
		for (int i = 0; i < _trail.Length; i++)
		{
			float v = _trail[i];
			if (v <= 0f) continue;
			v = Mathf.Max(0f, v - fade);
			_trail[i] = v;
			_bytes[i] = (byte)Mathf.Min(v * 255f, 255f);
			any = true;
		}
		if (any || _dirty)
		{
			_tex.Update(Image.CreateFromData(Res, Res, false, Image.Format.R8, _bytes));
			_dirty = false;
		}
	}

	private Vector4 TrailRect() => new(_originTexel.X * Texel, _originTexel.Y * Texel, Span, 1f / Span);

	/// Move the window so `p` is near its centre. Existing tracks are shifted by whole texels so they stay in place.
	private void Recentre(Vector2 p, bool clear)
	{
		var newOrigin = new Vector2I(Mathf.RoundToInt(p.X / Texel) - Res / 2, Mathf.RoundToInt(p.Y / Texel) - Res / 2);
		if (clear) System.Array.Clear(_trail);
		else
		{
			var shift = newOrigin - _originTexel;
			var old = (float[])_trail.Clone();
			System.Array.Clear(_trail);
			for (int j = 0; j < Res; j++)
			{
				int oj = j + shift.Y;
				if (oj < 0 || oj >= Res) continue;
				for (int i = 0; i < Res; i++)
				{
					int oi = i + shift.X;
					if (oi < 0 || oi >= Res) continue;
					_trail[j * Res + i] = old[oj * Res + oi];
				}
			}
			for (int k = 0; k < _trail.Length; k++) _bytes[k] = (byte)Mathf.Min(_trail[k] * 255f, 255f);
		}
		_originTexel = newOrigin;
		_dirty = true;
		if (IsInsideTree()) RenderingServer.GlobalShaderParameterSet("trail_rect", TrailRect());
	}

	private void OnFootstep(Vector3 pos, Vector3 forward, float strength)
	{
		StampFootprint(new Vector2(pos.X, pos.Z), new Vector2(forward.X, forward.Z).Normalized(), strength);
		SandSlip(pos, strength);
		var puff = _puffs[_nextPuff];
		_nextPuff = (_nextPuff + 1) % _puffs.Length;
		puff.GlobalPosition = pos + Vector3.Up * 0.05f;
		puff.AmountRatio = Mathf.Clamp(strength, 0.3f, 1f);
		puff.Restart();
	}

	/// On a slope, a step disturbs the dust: the print smears a little downhill into a short slide mark, and a trickle
	/// of grains runs down the slope for a second. On flat ground nothing slips.
	private void SandSlip(Vector3 pos, float strength)
	{
		var gradient = new Vector2(Terrain.HeightAt(pos.X + 0.5f, pos.Z) - Terrain.HeightAt(pos.X - 0.5f, pos.Z),
			Terrain.HeightAt(pos.X, pos.Z + 0.5f) - Terrain.HeightAt(pos.X, pos.Z - 0.5f));   // rise per metre
		float slope = gradient.Length();
		float slip = Mathf.Clamp((slope - 0.18f) / 0.5f, 0f, 1f);                        // from ~10 degrees up
		if (slip <= 0f) return;
		var downhill = -gradient / slope;
		// slide mark: shallower stamps trailing downhill
		var at = new Vector2(pos.X, pos.Z);
		for (int i = 1; i <= 4; i++)
			StampFootprint(at + downhill * (0.09f * i * (0.6f + slip)), downhill, strength * slip * (0.55f - i * 0.11f));
		// trickle of grains
		var t = _trickles[_nextTrickle];
		_nextTrickle = (_nextTrickle + 1) % _trickles.Length;
		t.GlobalPosition = pos + Vector3.Up * 0.04f;
		var dir3 = new Vector3(downhill.X, -slope, downhill.Y).Normalized();
		if (t.ProcessMaterial is ParticleProcessMaterial pm)
		{
			pm.Direction = dir3;
			pm.Gravity = dir3 * 1.5f;
		}
		t.AmountRatio = slip;
		t.Restart();
	}

	/// Oval boot print, ~28 x 12 cm, aligned with the walking direction. Takes the max with what's there,
	/// so overlapping prints don't dig deeper than one boot.
	private void StampFootprint(Vector2 at, Vector2 fwd, float strength)
	{
		var side = new Vector2(-fwd.Y, fwd.X);
		const float halfLen = 0.15f, halfWid = 0.065f;
		int r = Mathf.CeilToInt(halfLen / Texel) + 1;
		int ci = Mathf.RoundToInt(at.X / Texel) - _originTexel.X;
		int cj = Mathf.RoundToInt(at.Y / Texel) - _originTexel.Y;
		for (int dj = -r; dj <= r; dj++)
			for (int di = -r; di <= r; di++)
			{
				int i = ci + di, j = cj + dj;
				if (i < 0 || j < 0 || i >= Res || j >= Res) continue;
				var d = new Vector2(di, dj) * Texel - (at - new Vector2(Mathf.Round(at.X / Texel), Mathf.Round(at.Y / Texel)) * Texel);
				float u = d.Dot(fwd) / halfLen, v = d.Dot(side) / halfWid;
				float e = u * u + v * v;
				if (e >= 1f) continue;
				float depth = (1f - e) * (1f - e) * strength;
				int k = j * Res + i;
				_trail[k] = Mathf.Max(_trail[k], depth);
			}
		_dirty = true;
	}

	// ---------- particles ----------

	private static Texture2D SoftDotTexture() => new GradientTexture2D
	{
		Gradient = new Gradient { Offsets = new[] { 0f, 1f }, Colors = new[] { new Color(1, 1, 1, 1), new Color(1, 1, 1, 0) } },
		Fill = GradientTexture2D.FillEnum.Radial,
		FillFrom = new Vector2(0.5f, 0.5f),
		FillTo = new Vector2(1f, 0.5f),
		Width = 64,
		Height = 64,
	};

	private static StandardMaterial3D DustMaterial(Texture2D soft) => new()
	{
		BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles,
		Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
		ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
		VertexColorUseAsAlbedo = true,
		AlbedoTexture = soft,
	};

	private static GradientTexture1D FadeRamp(float peakAlpha) => new()
	{
		Gradient = new Gradient
		{
			Offsets = new[] { 0f, 0.2f, 1f },
			Colors = new[] { new Color(1, 1, 1, 0), new Color(1, 1, 1, peakAlpha), new Color(1, 1, 1, 0) },
		},
	};

	/// A small one-shot cloud kicked up by a boot.
	private static GpuParticles3D MakePuff(Texture2D soft) => new()
	{
		Amount = 10,
		Lifetime = 1.4,
		OneShot = true,
		Explosiveness = 0.9f,
		Emitting = false,
		ProcessMaterial = new ParticleProcessMaterial
		{
			Direction = Vector3.Up,
			Spread = 70f,
			InitialVelocityMin = 0.25f,
			InitialVelocityMax = 0.7f,
			Gravity = new Vector3(0, -0.3f, 0),
			DampingMin = 1.5f,
			DampingMax = 2.5f,
			ScaleMin = 0.6f,
			ScaleMax = 1.4f,
			// faint and dusty, not bright: unshaded particles otherwise read as snowballs
			Color = Palette.Slate.Lerp(Palette.Faded, 0.4f),
			ColorRamp = FadeRamp(0.16f),
		},
		DrawPass1 = new QuadMesh { Size = new Vector2(0.38f, 0.38f), Material = DustMaterial(soft) },
		VisibilityAabb = new Aabb(new Vector3(-2, -1, -2), new Vector3(4, 3, 4)),
	};

	/// A short trickle of grains sliding down a slope from a footstep.
	private static GpuParticles3D MakeTrickle(Texture2D soft) => new()
	{
		Amount = 18,
		Lifetime = 1.2,
		OneShot = true,
		Explosiveness = 0.6f,
		Emitting = false,
		ProcessMaterial = new ParticleProcessMaterial
		{
			EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Sphere,
			EmissionSphereRadius = 0.12f,
			Spread = 18f,
			InitialVelocityMin = 0.2f,
			InitialVelocityMax = 0.6f,
			DampingMin = 0.4f,
			DampingMax = 0.9f,
			ScaleMin = 0.6f,
			ScaleMax = 1.3f,
			Color = Palette.Petrol.Lerp(Palette.Slate, 0.6f),
			ColorRamp = FadeRamp(0.7f),
		},
		DrawPass1 = new QuadMesh { Size = new Vector2(0.035f, 0.035f), Material = DustMaterial(soft) },
		VisibilityAabb = new Aabb(new Vector3(-2, -2, -2), new Vector3(4, 4, 4)),
	};

	/// Blown grit: many small specks racing low over the ground during gusts, emitted upwind of the player.
	/// (Large soft billboards read as blobs or puddles; small fast specks read as sand on the wind.)
	private static GpuParticles3D MakeGustDust(Texture2D soft) => new()
	{
		Amount = 900,
		Lifetime = 2.5,
		AmountRatio = 0f,
		Emitting = true,
		ProcessMaterial = new ParticleProcessMaterial
		{
			EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
			EmissionBoxExtents = new Vector3(18f, 0.5f, 18f),
			Spread = 6f,
			InitialVelocityMin = 6f,
			InitialVelocityMax = 11f,
			ScaleMin = 0.5f,
			ScaleMax = 1.5f,
			Color = Palette.Faded.Lerp(Palette.Parchment, 0.35f),
			ColorRamp = FadeRamp(0.55f),
		},
		DrawPass1 = new QuadMesh { Size = new Vector2(0.05f, 0.05f), Material = DustMaterial(soft) },
		VisibilityAabb = new Aabb(new Vector3(-40, -6, -40), new Vector3(80, 14, 80)),
	};
}
