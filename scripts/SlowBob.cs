using Godot;

namespace SpaceGame;

/// <summary>A node that rises and sinks very slowly around where it was placed (the floating island).</summary>
public partial class SlowBob : Node3D
{
	public float Amplitude { get; init; } = 3f;   // metres
	public float Period { get; init; } = 60f;     // seconds per full cycle

	private Vector3 _rest;
	private float _t;

	public override void _Ready() => _rest = Position;

	public override void _Process(double delta)
	{
		_t += (float)delta;
		float w = Mathf.Tau / Period;
		// two slightly different rhythms, so it never looks like a metronome
		Position = _rest + new Vector3(0, Mathf.Sin(_t * w) * Amplitude + Mathf.Sin(_t * w * 0.37f + 1.3f) * Amplitude * 0.3f, 0);
		Rotation = new Vector3(0, Mathf.Sin(_t * w * 0.5f) * 0.01f, Mathf.Sin(_t * w * 0.71f) * 0.006f);
	}
}
