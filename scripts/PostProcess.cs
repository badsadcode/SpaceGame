using Godot;

namespace SpaceGame;

/// <summary>
/// Full-screen palette grade + paper overlay, drawn on a canvas layer above the 3D view and below the UI.
/// F1 toggles the whole pass (before/after), F2 toggles only the paper.
/// </summary>
public partial class PostProcess : CanvasLayer
{
	private ShaderMaterial _mat = null!;
	private bool _enabled = true;
	private bool _paper = true;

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
	}
}
