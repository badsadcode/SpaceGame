using Godot;

namespace SpaceGame;

/// <summary>
/// Tom's ring gate (assets/landmarks/ring_gate.glb): the banner as a walkable place. A 57 m ring on a ledge of
/// stone blocks, a wide staircase, monoliths. It stands on the plateau (well left of the start: its base is ~260 x 150 m)
/// with its back over the cliff, turned so that
/// from the steps the giant ring and the floating island sit framed inside it (Terrain.GateXZ / GateYaw).
///
/// No gaps to fall through:
///   - the ground in front of the steps is flattened to exactly the bottom step's height (Terrain.GateGround);
///   - every part has exact (trimesh) collision, built from its own mesh;
///   - an invisible safety floor just under the walkway keeps you out of the crevices between blocks
///     (the cliff side stays open: you can still walk off the ledge if you mean to).
/// </summary>
public static class Gate
{
	private const string Path = "res://assets/landmarks/ring_gate.glb";
	private const float StepDrop = 2.2f;   // the model's bottom step sits 2.2 m below its origin

	public static void Build(Node3D parent)
	{
		if (!ResourceLoader.Exists(Path)) return;
		var model = GD.Load<PackedScene>(Path).Instantiate<Node3D>();
		var root = new Node3D
		{
			Name = "RingGate",
			Position = new Vector3(Terrain.GateXZ.X, Terrain.GateGround + StepDrop, Terrain.GateXZ.Y),
			Rotation = new Vector3(0, Terrain.GateYaw, 0),
		};
		parent.AddChild(root);
		root.AddChild(model);

		var ringMat = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/landmark.gdshader") };
		ringMat.SetShaderParameter("haze_density", 0.00008f);   // close by: barely any haze of its own
		var stone = Rocks.MaterialFor(Rocks.Family.SchistTor);

		foreach (var node in model.FindChildren("*", "MeshInstance3D", true, false))
		{
			var mi = (MeshInstance3D)node;
			mi.MaterialOverride = mi.Name.ToString().StartsWith("Circle") ? ringMat : stone;   // the ring itself vs the rock around it
			var body = new StaticBody3D();
			body.AddChild(new CollisionShape3D { Shape = mi.Mesh.CreateTrimeshShape() });
			mi.AddChild(body);
		}

		// safety floor: under the stairs and the walkway around the ring, 1 m below the bottom step
		var floor = new StaticBody3D { Position = new Vector3(0, -StepDrop - 1.5f, 5f) };
		floor.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(70f, 1f, 60f) } });
		root.AddChild(floor);
	}
}
