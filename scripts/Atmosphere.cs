using Godot;

namespace SpaceGame;

/// <summary>
/// Sky, sun, bounce light, fog and screen-space effects. One place for everything that sets the mood.
/// Also owns the global shader parameters the world shaders read (sun_dir, wind).
/// </summary>
public partial class Atmosphere : Node
{
	/// Sun elevation in degrees above the horizon. Heading is fixed: front-right of the start view.
	public float SunElevationDeg { get; init; } = 12f;

	public Vector3 SunToward { get; private set; }

	/// The sun direction of the active Atmosphere, for effects that need it (the lens flare).
	public static Vector3 CurrentSunToward { get; private set; } = Vector3.Up;

	/// Unit wind direction (horizontal) and current strength 0..1: a calm base plus occasional gusts.
	/// Read by the player (push, brace), Dust (track fading, blown dust) and, via the "wind" global, the ground shader.
	public static Vector3 WindDirection { get; private set; } = new Vector3(0.8f, 0f, 0.6f).Normalized();
	public static float Gust { get; private set; } = BaseWind;

	/// Test hook: hold a full gust (screenshots of the blown dust).
	public bool ForceGust { get; init; }

	private const float BaseWind = 0.25f;
	private float _nextGustIn = 8f, _gustAge = -1f, _gustLength;
	private readonly RandomNumberGenerator _rng = new() { Seed = 77 };

	private ShaderMaterial _skyMat = null!;
	private float _cloudDrift;
	private float _cloudTimer;

	// Clouds drift by updating a uniform a few times per second instead of using TIME in the sky shader.
	// A sky shader that reads TIME forces Godot to re-render the sky's radiance cubemap every frame,
	// and all of our ambient light comes from that cubemap.
	private const float CloudSpeed = 0.004f, CloudUpdateInterval = 0.5f;

	public override void _Ready()
	{
		SunToward = SunDirection(SunElevationDeg);
		CurrentSunToward = SunToward;
		SetGlobal("sun_dir", SunToward);
		SetGlobal("wind", new Vector3(WindDirection.X, Gust, WindDirection.Z)); // xz direction, y = strength 0..1

		_skyMat = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/sky.gdshader") };
		_skyMat.SetShaderParameter("sun_dir", SunToward);

		var env = new Godot.Environment
		{
			BackgroundMode = Godot.Environment.BGMode.Sky,
			Sky = new Sky { SkyMaterial = _skyMat, ProcessMode = Sky.ProcessModeEnum.Incremental },
			// Light the scene from the sky itself: ambient and reflections both come from the sky shader.
			AmbientLightSource = Godot.Environment.AmbientSource.Sky,
			AmbientLightEnergy = 0.38f,
			ReflectedLightSource = Godot.Environment.ReflectionSource.Sky,
			// Filmic roll-off; the palette pass runs after tonemapping (the canvas reads the tonemapped image).
			TonemapMode = Godot.Environment.ToneMapper.Filmic,
			SsaoEnabled = true,
			SsaoRadius = 2.5f,
			SsaoIntensity = 2.2f,
			SsaoPower = 1.6f,
			GlowEnabled = true,
			GlowIntensity = 0.5f,
			GlowStrength = 0.9f,
			GlowBloom = 0.0f,
			GlowHdrThreshold = 1.1f,
			AdjustmentEnabled = true,
			AdjustmentContrast = 1.1f,
			// Distance haze takes its colour from the sky (aerial perspective), plus volumetric scattering near the player.
			FogEnabled = true,
			FogLightColor = Palette.Faded,
			FogDensity = 0.00045f,
			FogSkyAffect = 0.0f,
			FogAerialPerspective = 0.45f,
			// Mist pooled in the basin: ridges rise out of it, the plateau stands above it.
			// Godot adds density linearly with depth below FogHeight, so keep this tiny: at the basin floor it is
			// ~0.005/m (about 20% at 50 m, still walkable), but over kilometres of view it builds into layers.
			FogHeight = 75f,
			FogHeightDensity = 0.00006f,
			VolumetricFogEnabled = true,
			VolumetricFogDensity = 0.0022f,
			VolumetricFogAlbedo = Palette.Slate,
			VolumetricFogLength = 220f,
			VolumetricFogAnisotropy = 0.55f,
		};
		AddChild(new WorldEnvironment { Environment = env });

		// Low sun = warmer and redder; higher sun = paler.
		float warm = Mathf.Clamp(1f - SunElevationDeg / 40f, 0f, 1f);
		var sun = new DirectionalLight3D
		{
			LightColor = new Color("FFF0D2").Lerp(new Color("F2B574"), warm),
			LightEnergy = 3.4f,
			LightAngularDistance = 1.2f,           // soft penumbrae (PCSS)
			ShadowEnabled = true,
			ShadowBlur = 1.2f,
			DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel4Splits,
			DirectionalShadowMaxDistance = 400f,
			LightVolumetricFogEnergy = 1.4f,
		};
		AddChild(sun);
		sun.LookAt(sun.GlobalPosition - SunToward, Vector3.Up);

		// Soft ground-bounce fill from behind the camera: lifts silhouettes without flattening the key light. No shadows.
		var bounce = new DirectionalLight3D { LightColor = new Color("C9A97E"), LightEnergy = 0.55f, ShadowEnabled = false, LightSpecular = 0f };
		AddChild(bounce);
		bounce.LookAt(bounce.GlobalPosition + new Vector3(0.30f, 0.35f, -0.88f), Vector3.Up);
	}

	public override void _Process(double delta)
	{
		UpdateWind((float)delta);
		_cloudDrift += CloudSpeed * (float)delta;
		_cloudTimer += (float)delta;
		if (_cloudTimer < CloudUpdateInterval) return;
		_cloudTimer = 0f;
		_skyMat.SetShaderParameter("cloud_drift", _cloudDrift);
	}

	/// Gusts: every 10-22 s the wind rises over a second or two, holds, and falls away (a smooth sin^2 envelope).
	private void UpdateWind(float dt)
	{
		if (ForceGust) Gust = 1f;
		else if (_gustAge < 0f)
		{
			_nextGustIn -= dt;
			if (_nextGustIn <= 0f) { _gustAge = 0f; _gustLength = _rng.RandfRange(4f, 7f); }
			Gust = BaseWind;
		}
		else
		{
			_gustAge += dt;
			float t = _gustAge / _gustLength;
			if (t >= 1f) { _gustAge = -1f; _nextGustIn = _rng.RandfRange(10f, 22f); Gust = BaseWind; }
			else
			{
				float env = Mathf.Sin(t * Mathf.Pi);
				Gust = Mathf.Lerp(BaseWind, 1f, env * env);
			}
		}
		RenderingServer.GlobalShaderParameterSet("wind", new Vector3(WindDirection.X, Gust, WindDirection.Z));
	}

	private static Vector3 SunDirection(float elevationDeg)
	{
		float e = Mathf.DegToRad(elevationDeg);
		var h = new Vector2(0.748f, -0.664f);
		return new Vector3(h.X * Mathf.Cos(e), Mathf.Sin(e), h.Y * Mathf.Cos(e)).Normalized();
	}

	/// Global shader uniforms are normally declared in Project Settings; registering at runtime keeps it all in code.
	/// Must run before any shader that declares the global is compiled, so Main creates Atmosphere first.
	/// (GlobalShaderParameterGetList is editor-only, so we remember what we registered ourselves.)
	private static readonly System.Collections.Generic.HashSet<string> Registered = new();

	private static void SetGlobal(string name, Vector3 v)
	{
		if (Registered.Add(name))
			RenderingServer.GlobalShaderParameterAdd(name, RenderingServer.GlobalShaderParameterType.Vec3, v);
		else
			RenderingServer.GlobalShaderParameterSet(name, v);
	}
}
