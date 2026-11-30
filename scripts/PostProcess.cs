using Godot;

namespace SpaceGame;

/// <summary>
/// Full-screen palette grade + paper overlay, drawn on a canvas layer above the 3D view and below the UI.
/// Also drives the (deliberately faint) lens flare from the sun's screen position.
/// F1 toggles the whole pass (before/after), F2 toggles only the paper, F4 toggles the lens flare.
/// </summary>
public partial class PostProcess : CanvasLayer
{
	private ShaderMaterial _mat = null!;
	private bool _enabled = true;
	private bool _paper = true;
	private bool _flare = true;
	private float _sunVisibility;

	public override void _Ready()
	{
		Layer = 10; // UI should use a higher layer so it stays readable
		_mat = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/post.gdshader") };
		var rect = new ColorRect { Material = _mat, MouseFilter = Control.MouseFilterEnum.Ignore };
		rect.SetAnchorsPreset(Control.LayoutPreset.FullRect);
		AddChild(rect);
	}

	public float PaperStrength
	{
		get => (float)_mat.GetShaderParameter("paper_strength");
		set => _mat.SetShaderParameter("paper_strength", value);
	}

	public void SetEnabled(bool on) { _enabled = on; _mat.SetShaderParameter("enabled", on); }
	public void SetPaper(bool on) { _paper = on; _mat.SetShaderParameter("paper_enabled", on); }

	public override void _UnhandledKeyInput(InputEvent e)
	{
		if (e is not InputEventKey { Pressed: true, Echo: false } k) return;
		if (k.Keycode == Key.F1) SetEnabled(!_enabled);
		else if (k.Keycode == Key.F2) SetPaper(!_paper);
		else if (k.Keycode == Key.F4) { _flare = !_flare; _mat.SetShaderParameter("flare_strength", _flare ? 1f : 0f); }
	}

	public override void _Process(double delta)
	{
		var cam = GetViewport().GetCamera3D();
		if (cam == null) return;
		var sun = Atmosphere.CurrentSunToward;
		var camPos = cam.GlobalPosition;
		float target = 0f;
		if (!cam.IsPositionBehind(camPos + sun * 1000f))
		{
			var uv = cam.UnprojectPosition(camPos + sun * 1000f) / GetViewport().GetVisibleRect().Size;
			_mat.SetShaderParameter("sun_uv", uv);
			// fade out as the sun leaves the frame, and when terrain stands in front of it
			float edge = Mathf.Clamp(1.2f - Mathf.Max(Mathf.Abs(uv.X - 0.5f), Mathf.Abs(uv.Y - 0.5f)) * 2f, 0f, 1f);
			target = edge * (SunBlockedByTerrain(camPos, sun) ? 0f : 1f);
		}
		_sunVisibility = Mathf.Lerp(_sunVisibility, target, 1f - Mathf.Exp(-6f * (float)delta)); // no popping
		_mat.SetShaderParameter("sun_visibility", _sunVisibility);
	}

	/// March along the sun direction over the analytic height field (cheaper and longer-range than physics rays,
	/// and it also sees the far terrain, which has no collision).
	private static bool SunBlockedByTerrain(Vector3 from, Vector3 sun)
	{
		float t = 5f;
		for (int i = 0; i < 48; i++)
		{
			var p = from + sun * t;
			if (Terrain.HeightAt(p.X, p.Z) > p.Y) return true;
			t *= 1.16f; // 5 m ... ~6 km
		}
		return false;
	}
}
