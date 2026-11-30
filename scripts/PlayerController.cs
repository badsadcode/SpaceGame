using Godot;

namespace SpaceGame;

/// <summary>
/// Third-person surveyor: WASD walk (Shift sprint), mouse look, spring-arm camera.
/// The visible body is the BadCharacters GLB; if it is missing we fall back to a capsule so the scene still runs.
/// </summary>
public partial class PlayerController : CharacterBody3D
{
	[Export] public float WalkSpeed = 3.2f;
	[Export] public float SprintSpeed = 5.8f;
	[Export] public float MouseSensitivity = 0.0025f;
	[Export] public float CameraDistance = 6.5f;

	private Node3D _pivot = null!;
	private Node3D _model = null!;
	private AnimationPlayer? _anim;
	private float _yaw;
	private float _pitch = -0.12f;

	public Camera3D Camera { get; private set; } = null!;

	public override void _Ready()
	{
		var shape = new CollisionShape3D { Shape = new CapsuleShape3D { Radius = 0.3f, Height = 1.7f }, Position = new Vector3(0, 0.85f, 0) };
		AddChild(shape);

		_model = LoadModel();
		AddChild(_model);

		_pivot = new Node3D { Position = new Vector3(0, 1.7f, 0) };
		AddChild(_pivot);
		var arm = new SpringArm3D { SpringLength = CameraDistance, Margin = 0.2f };
		arm.AddExcludedObject(GetRid()); // never collide the camera with our own capsule
		_pivot.AddChild(arm);
		Camera = new Camera3D { Fov = 48, Far = 20000, Current = true };
		arm.AddChild(Camera);

		Input.MouseMode = Input.MouseModeEnum.Captured;
		ApplyLook();
	}

	private Node3D LoadModel()
	{
		const string path = "res://assets/character/surveyor.glb";
		if (ResourceLoader.Exists(path) && GD.Load<PackedScene>(path) is { } scene)
		{
			var inst = scene.Instantiate<Node3D>();
			_anim = inst.FindChild("AnimationPlayer", true, false) as AnimationPlayer;
			DarkenVisor(inst);
			return inst;
		}
		GD.PushWarning("surveyor.glb not found; using placeholder capsule");
		var holder = new Node3D();
		holder.AddChild(new MeshInstance3D { Mesh = new CapsuleMesh { Radius = 0.3f, Height = 1.7f }, Position = new Vector3(0, 0.85f, 0) });
		return holder;
	}

	/// The generator's helmet glass is a fixed clear material; the design wants a dark visor, so replace that surface.
	/// The GLB is one mesh with one surface per material, so we match on the material name ("Glass").
	private static void DarkenVisor(Node root)
	{
		var visor = new StandardMaterial3D { AlbedoColor = new Color("141B21"), Roughness = 0.3f };
		foreach (var n in root.FindChildren("*", "MeshInstance3D", true, false))
		{
			if (n is not MeshInstance3D m || m.Mesh == null) continue;
			for (int i = 0; i < m.Mesh.GetSurfaceCount(); i++)
				if (m.Mesh.SurfaceGetMaterial(i)?.ResourceName == "Glass")
					m.SetSurfaceOverrideMaterial(i, visor);
		}
	}

	public override void _UnhandledInput(InputEvent e)
	{
		if (e is InputEventMouseMotion mm && Input.MouseMode == Input.MouseModeEnum.Captured)
		{
			_yaw -= mm.Relative.X * MouseSensitivity;
			_pitch = Mathf.Clamp(_pitch - mm.Relative.Y * MouseSensitivity, -1.2f, 0.6f);
			ApplyLook();
		}
		else if (e.IsActionPressed("ui_cancel"))
			Input.MouseMode = Input.MouseMode == Input.MouseModeEnum.Captured ? Input.MouseModeEnum.Visible : Input.MouseModeEnum.Captured;
	}

	/// Used by the screenshot harness to frame a composition.
	public void SetLook(float yaw, float pitch) { _yaw = yaw; _pitch = pitch; ApplyLook(); }

	private void ApplyLook() => _pivot.Rotation = new Vector3(_pitch, _yaw, 0);

	public override void _PhysicsProcess(double delta)
	{
		var input = Input.GetVector("move_left", "move_right", "move_forward", "move_back");
		var basis = new Basis(Vector3.Up, _yaw);
		var dir = basis * new Vector3(input.X, 0, input.Y);
		float speed = Input.IsActionPressed("sprint") ? SprintSpeed : WalkSpeed;

		var v = Velocity;
		v.X = dir.X * speed;
		v.Z = dir.Z * speed;
		v.Y = IsOnFloor() ? 0 : v.Y - 9.8f * (float)delta;
		Velocity = v;
		MoveAndSlide();

		if (dir.LengthSquared() > 0.001f)
		{
			// Character faces +Z (BadCharacters convention).
			float target = Mathf.Atan2(dir.X, dir.Z);
			_model.Rotation = new Vector3(0, Mathf.LerpAngle(_model.Rotation.Y, target, 10f * (float)delta), 0);
		}
		PlayLocomotion(dir.LengthSquared() > 0.001f, speed > WalkSpeed + 0.1f);
	}

	private void PlayLocomotion(bool moving, bool sprinting)
	{
		if (_anim == null) return;
		string want = !moving ? "Idle" : sprinting ? "Run" : "Walk";
		if (_anim.HasAnimation(want) && _anim.CurrentAnimation != want)
		{
			var a = _anim.GetAnimation(want);
			a.LoopMode = Animation.LoopModeEnum.Linear;
			_anim.Play(want, 0.2);
		}
	}
}
