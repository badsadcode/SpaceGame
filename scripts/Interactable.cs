using Godot;
using System.Collections.Generic;

namespace SpaceGame;

/// <summary>
/// Something the surveyor can use with E: a point in the world, a radius, a prompt and an action.
/// The player asks for the nearest enabled one in reach (Nearest) and shows its prompt.
/// </summary>
public partial class Interactable : Node3D
{
	public string Prompt { get; set; } = "Examine";
	public float Radius { get; set; } = 2.5f;
	public bool Enabled { get; set; } = true;
	public System.Action? OnUse { get; set; }

	private static readonly List<Interactable> All = new();

	public override void _EnterTree() => All.Add(this);
	public override void _ExitTree() => All.Remove(this);

	/// The closest enabled interactable whose radius contains `from` (horizontal distance; generous vertically).
	public static Interactable? Nearest(Vector3 from)
	{
		Interactable? best = null;
		float bestD = float.MaxValue;
		foreach (var i in All)
		{
			if (!i.Enabled) continue;
			var p = i.GlobalPosition;
			float d = new Vector2(p.X - from.X, p.Z - from.Z).Length();
			if (d > i.Radius || Mathf.Abs(p.Y - from.Y) > 3f || d >= bestD) continue;
			best = i;
			bestD = d;
		}
		return best;
	}
}
