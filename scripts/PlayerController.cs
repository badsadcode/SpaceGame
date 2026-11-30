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
	[Export] public float JumpVelocity = 4.6f;   // ~1 m hop: enough to get out of a hollow, not a platformer

	/// Gentle far blur that refocuses on whatever the camera is looking at. F3 toggles it.
	public bool DofEnabled { get => _dof.DofBlurFarEnabled; set => _dof.DofBlurFarEnabled = value; }
	private CameraAttributesPractical _dof = null!;
	private float _focus = 200f;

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
		_dof = new CameraAttributesPractical
		{
			DofBlurFarEnabled = true,
			DofBlurFarDistance = 300f,
			DofBlurFarTransition = 1200f,
			DofBlurAmount = 0.045f,
		};
		Camera = new Camera3D { Fov = 48, Far = 20000, Current = true, Attributes = _dof };
		arm.AddChild(Camera);

		// Walkable up to 52 degrees; snap down slopes instead of bouncing off them.
		FloorMaxAngle = Mathf.DegToRad(52);
		FloorSnapLength = 0.6f;

		Input.MouseMode = Input.MouseModeEnum.Captured;
		ApplyLook();
		FaceCameraDirection(); // start looking out at the view, not back at the camera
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
		else if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.F3 })
			DofEnabled = !DofEnabled;
		else if (e.IsActionPressed("ui_cancel"))
			Input.MouseMode = Input.MouseMode == Input.MouseModeEnum.Captured ? Input.MouseModeEnum.Visible : Input.MouseModeEnum.Captured;
	}

	/// Used by the screenshot harness to frame a composition.
	public void SetLook(float yaw, float pitch) { _yaw = yaw; _pitch = pitch; ApplyLook(); FaceCameraDirection(); }

	private void ApplyLook() => _pivot.Rotation = new Vector3(_pitch, _yaw, 0);

	/// Turn the body to face where the camera looks (the model's front is +Z, the camera looks down -Z).
	private void FaceCameraDirection() => _model.Rotation = new Vector3(0, _yaw + Mathf.Pi, 0);

	public override void _PhysicsProcess(double delta)
	{
		var input = Input.GetVector("move_left", "move_right", "move_forward", "move_back");
		var basis = new Basis(Vector3.Up, _yaw);
		var dir = basis * new Vector3(input.X, 0, input.Y);
		float speed = Input.IsActionPressed("sprint") ? SprintSpeed : WalkSpeed;

		var v = Velocity;
		v.X = dir.X * speed;
		v.Z = dir.Z * speed;
		bool grounded = IsOnFloor();
		if (grounded && Input.IsActionJustPressed("jump"))
		{
			v.Y = JumpVelocity;
			_jumping = true;
		}
		else if (grounded)
		{
			v.Y = 0;
			_jumping = false;
		}
		else
			v.Y -= 9.8f * (float)delta;
		Velocity = v;
		MoveAndSlide();
		UpdateFocus((float)delta);

		if (dir.LengthSquared() > 0.001f)
		{
			// Character faces +Z (BadCharacters convention).
			float target = Mathf.Atan2(dir.X, dir.Z);
			_model.Rotation = new Vector3(0, Mathf.LerpAngle(_model.Rotation.Y, target, 10f * (float)delta), 0);
		}
		PlayLocomotion(dir.LengthSquared() > 0.001f, speed > WalkSpeed + 0.1f);
	}

	private bool _jumping;

	/// Focus on whatever is under the screen centre; far blur starts well behind it, so the near world stays sharp
	/// and only the remote haze softens. Smoothed so it never "hunts".
	private void UpdateFocus(float delta)
	{
		if (!_dof.DofBlurFarEnabled) return;
		var from = Camera.GlobalPosition;
		var to = from - Camera.GlobalBasis.Z * 4000f;
		var hit = GetWorld3D().DirectSpaceState.IntersectRay(PhysicsRayQueryParameters3D.Create(from, to, exclude: new Godot.Collections.Array<Rid> { GetRid() }));
		float target = hit.Count > 0 ? from.DistanceTo((Vector3)hit["position"]) : 4000f;
		_focus = Mathf.Lerp(_focus, target, 1f - Mathf.Exp(-2.5f * delta));
		_dof.DofBlurFarDistance = Mathf.Clamp(_focus * 1.8f, 60f, 2500f);
		_dof.DofBlurFarTransition = Mathf.Clamp(_focus * 3f, 150f, 3000f);
	}

	private void PlayLocomotion(bool moving, bool sprinting)
	{
		if (_anim == null) return;
		string want = _jumping && _anim.HasAnimation("Jump") ? "Jump" : !moving ? "Idle" : sprinting ? "Run" : "Walk";
		if (_anim.HasAnimation(want) && _anim.CurrentAnimation != want)
		{
			var a = _anim.GetAnimation(want);
			a.LoopMode = want == "Jump" ? Animation.LoopModeEnum.None : Animation.LoopModeEnum.Linear;
			_anim.Play(want, 0.2);
		}
	}
}
