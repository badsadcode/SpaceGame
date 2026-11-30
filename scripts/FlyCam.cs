using Godot;

namespace SpaceGame;

/// <summary>
/// F6: a free-flying camera for looking at the world as it is (Tom: "it's hard for me not to see it and make models
/// for it"). WASD to fly, mouse to look, Space / C up / down, Shift x5, mouse wheel changes speed, F6 back.
/// While it is out, the detailed terrain follows the camera and the surveyor is frozen where they stood; on return
/// they stay frozen until the detailed terrain is back under their feet.
/// </summary>
public partial class FlyCam : Node
{
	public PlayerController Player { get; init; } = null!;
	public Terrain Terrain { get; init; } = null!;

	private Camera3D? _cam;
	private float _yaw, _pitch, _speed = 60f;
	private bool _waitingForGround;

	public override void _UnhandledInput(InputEvent e)
	{
		if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.F6 })
		{
			if (_cam == null) Enter(); else Leave();
			GetViewport().SetInputAsHandled();
			return;
		}
		if (_cam == null) return;
		if (e is InputEventMouseMotion mm && Input.MouseMode == Input.MouseModeEnum.Captured)
		{
			_yaw -= mm.Relative.X * 0.0025f;
			_pitch = Mathf.Clamp(_pitch - mm.Relative.Y * 0.0025f, -1.5f, 1.5f);
		}
		else if (e is InputEventMouseButton { Pressed: true } mb)
		{
			if (mb.ButtonIndex == MouseButton.WheelUp) _speed = Mathf.Min(_speed * 1.25f, 2000f);
			else if (mb.ButtonIndex == MouseButton.WheelDown) _speed = Mathf.Max(_speed / 1.25f, 2f);
		}
	}

	private void Enter()
	{
		var from = Player.Camera.GlobalTransform;
		_cam = new Camera3D { Fov = 60, Far = 20000, Current = true };
		AddChild(_cam);
		_cam.GlobalTransform = from;
		var e = from.Basis.GetEuler();
		_pitch = e.X;
		_yaw = e.Y;
		Player.Frozen = true;
		Terrain.Follow = _cam;
		Input.MouseMode = Input.MouseModeEnum.Captured;
		Hud.Instance?.Subtitle("FLY CAMERA  ·  WASD fly, Space/C up/down, Shift fast, wheel speed, F6 back", 6f);
	}

	private void Leave()
	{
		Player.Camera.Current = true;
		_cam!.QueueFree();
		_cam = null;
		Terrain.Follow = Player;
		_waitingForGround = true;   // stay frozen until the detailed terrain is rebuilt under the player
	}

	public override void _Process(double delta)
	{
		if (_waitingForGround && Terrain.HasDetailAt(new Vector2(Player.GlobalPosition.X, Player.GlobalPosition.Z)))
		{
			_waitingForGround = false;
			Player.Frozen = false;
		}
		if (_cam == null) return;
		var basis = Basis.FromEuler(new Vector3(_pitch, _yaw, 0));
		var move = Vector3.Zero;
		if (Input.IsKeyPressed(Key.W)) move -= basis.Z;
		if (Input.IsKeyPressed(Key.S)) move += basis.Z;
		if (Input.IsKeyPressed(Key.A)) move -= basis.X;
		if (Input.IsKeyPressed(Key.D)) move += basis.X;
		if (Input.IsKeyPressed(Key.Space)) move += Vector3.Up;
		if (Input.IsKeyPressed(Key.C)) move -= Vector3.Up;
		float speed = _speed * (Input.IsKeyPressed(Key.Shift) ? 5f : 1f);
		var pos = _cam.GlobalPosition + move.Normalized() * speed * (float)delta;
		pos.Y = Mathf.Max(pos.Y, Terrain.HeightAt(pos.X, pos.Z) + 1.5f);   // never inside the ground
		_cam.GlobalTransform = new Transform3D(basis, pos);
	}
}
