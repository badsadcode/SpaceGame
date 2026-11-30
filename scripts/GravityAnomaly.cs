using Godot;
using System.Collections.Generic;

namespace SpaceGame;

/// <summary>
/// A place where gravity is wrong. Rocks and pebbles hang in the air, more and higher toward the centre, bobbing,
/// turning and drifting slowly; the whole field "breathes" over ~20 s. On the ground: a faint scar where the dust was
/// lifted, and specks of dust that rise instead of falling. Inside the radius gravity is weaker (the surveyor's hop floats).
///
/// What keeps it from looking like misplaced props: a gradient (edge pebbles barely lift, the centre holds the big
/// rocks highest), continuous slow motion, shadows on the ground, and the rising dust.
/// </summary>
public partial class GravityAnomaly : Node3D
{
	public float Radius { get; init; } = 14f;
	public int BigRocks { get; init; } = 5;
	public int Pebbles { get; init; } = 140;
	public ulong Seed { get; init; } = 1;

	private static readonly List<GravityAnomaly> All = new();

	/// Gravity multiplier at a world position: 1 outside every anomaly, down to ~0.35 at a centre.
	public static float GravityScaleAt(Vector3 p)
	{
		float g = 1f;
		foreach (var a in All)
		{
			float d = new Vector2(p.X - a.GlobalPosition.X, p.Z - a.GlobalPosition.Z).Length() / a.Radius;
			if (d < 1f) g = Mathf.Min(g, Mathf.Lerp(0.35f, 1f, d * d));
		}
		return g;
	}

	private sealed class Piece
	{
		public Vector2 Offset;      // around the centre (m)
		public float Height;        // rest height above the ground (m)
		public float BobAmp, BobFreq, Phase;
		public Vector3 SpinAxis;
		public float SpinSpeed, Orbit;
		public float Scale;
		public Basis BaseBasis;
		public Node3D? Node;        // big rocks: their own node; pebbles: a MultiMesh instance
	}

	private readonly List<Piece> _big = new();
	private readonly List<Piece> _small = new();
	private MultiMesh? _pebbleMesh;
	private Transform3D _pebblePartXf;
	private float _t;

	public override void _EnterTree() => All.Add(this);
	public override void _ExitTree() => All.Remove(this);

	public override void _Ready()
	{
		var rng = new RandomNumberGenerator { Seed = Seed };
		_t = rng.RandfRange(0f, 100f);
		float ground = Terrain.HeightAt(GlobalPosition.X, GlobalPosition.Z);
		GlobalPosition = new Vector3(GlobalPosition.X, ground, GlobalPosition.Z);

		// big rocks: near the centre, highest
		for (int i = 0; i < BigRocks; i++)
		{
			var p = NewPiece(rng, rng.RandfRange(0f, 0.55f));
			p.Scale = rng.RandfRange(0.35f, 1.1f);
			p.Height = rng.RandfRange(2.5f, 7f) * (1f - p.Offset.Length() / Radius * 0.6f);
			p.Node = Rocks.CreateVisual(rng, p.Scale, Rocks.Family.AngularBoulder, Rocks.Family.CrackedRock, Rocks.Family.SchistTor);
			AddChild(p.Node);
			_big.Add(p);
		}

		// pebbles: everywhere, lifting more toward the centre (the gradient that sells it)
		var (mesh, partXf, mat) = Rocks.PebbleMesh(rng);
		_pebblePartXf = partXf;
		_pebbleMesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = mesh, InstanceCount = Pebbles };
		for (int i = 0; i < Pebbles; i++)
		{
			var p = NewPiece(rng, Mathf.Sqrt(rng.Randf()));
			float lift = 1f - p.Offset.Length() / Radius;                  // 0 at the rim, 1 at the centre
			p.Scale = rng.RandfRange(0.05f, 0.22f);
			p.Height = 0.05f + lift * lift * rng.RandfRange(1f, 5.5f);
			p.BobAmp *= 0.3f + lift;                                         // rim pebbles barely stir
			_small.Add(p);
		}
		AddChild(new MultiMeshInstance3D { Multimesh = _pebbleMesh, MaterialOverride = mat });

		AddChild(MakeScar());
		AddChild(MakeRisingDust());
		Animate(0f);
	}

	private Piece NewPiece(RandomNumberGenerator rng, float radial)
	{
		float a = rng.RandfRange(0, Mathf.Tau);
		return new Piece
		{
			Offset = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radial * Radius,
			BobAmp = rng.RandfRange(0.15f, 0.45f),
			BobFreq = rng.RandfRange(0.12f, 0.3f),
			Phase = rng.RandfRange(0, Mathf.Tau),
			SpinAxis = new Vector3(rng.RandfRange(-1, 1), rng.RandfRange(-1, 1), rng.RandfRange(-1, 1)).Normalized(),
			SpinSpeed = rng.RandfRange(0.05f, 0.25f) * (rng.Randf() < 0.5f ? -1f : 1f),
			Orbit = rng.RandfRange(0.01f, 0.04f) * (rng.Randf() < 0.5f ? -1f : 1f),
			BaseBasis = Basis.FromEuler(new Vector3(rng.RandfRange(0, Mathf.Tau), rng.RandfRange(0, Mathf.Tau), rng.RandfRange(0, Mathf.Tau))),
		};
	}

	public override void _Process(double delta)
	{
		_t += (float)delta;
		// Only animate when someone could see it move (cheap anyway: a few hundred transforms).
		var cam = GetViewport().GetCamera3D();
		if (cam != null && cam.GlobalPosition.DistanceTo(GlobalPosition) > 400f) return;
		Animate(_t);
	}

	private void Animate(float t)
	{
		float breathe = 1f + 0.12f * Mathf.Sin(t * Mathf.Tau / 20f);   // the whole field rises and settles together
		Transform3D Xf(Piece p, float scale)
		{
			float ang = p.Orbit * t;
			var off = p.Offset.Rotated(ang);
			// ground under the piece, so pieces at the rim follow the terrain
			float local = Terrain.HeightAt(GlobalPosition.X + off.X, GlobalPosition.Z + off.Y) - GlobalPosition.Y;
			float y = local + p.Height * breathe + Mathf.Sin(t * p.BobFreq * Mathf.Tau + p.Phase) * p.BobAmp;
			var basis = new Basis(p.SpinAxis, p.SpinSpeed * t) * p.BaseBasis;
			return new Transform3D(basis.Scaled(Vector3.One * scale), new Vector3(off.X, y, off.Y));
		}
		foreach (var p in _big) p.Node!.Transform = Xf(p, p.Scale);
		if (_pebbleMesh == null) return;
		for (int i = 0; i < _small.Count; i++)
			_pebbleMesh.SetInstanceTransform(i, Xf(_small[i], _small[i].Scale) * _pebblePartXf);
	}

	/// A faint dark disc in the dust: the ground the anomaly has swept clean.
	private Decal MakeScar() => new()
	{
		Size = new Vector3(Radius * 2.2f, 12f, Radius * 2.2f),
		TextureAlbedo = new GradientTexture2D
		{
			Gradient = new Gradient
			{
				Offsets = new[] { 0f, 0.6f, 1f },
				Colors = new[] { new Color(Palette.Charcoal, 0.45f), new Color(Palette.Charcoal, 0.25f), new Color(Palette.Charcoal, 0f) },
			},
			Fill = GradientTexture2D.FillEnum.Radial,
			FillFrom = new Vector2(0.5f, 0.5f),
			FillTo = new Vector2(1f, 0.5f),
			Width = 128,
			Height = 128,
		},
		Position = new Vector3(0, 2f, 0),
	};

	/// Specks of dust drifting upward through the field.
	private GpuParticles3D MakeRisingDust()
	{
		var soft = new GradientTexture2D
		{
			Gradient = new Gradient { Offsets = new[] { 0f, 1f }, Colors = new[] { new Color(1, 1, 1, 1), new Color(1, 1, 1, 0) } },
			Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new Vector2(0.5f, 0.5f), FillTo = new Vector2(1f, 0.5f), Width = 32, Height = 32,
		};
		return new GpuParticles3D
		{
			Amount = 60,
			Lifetime = 9,
			Preprocess = 9,
			ProcessMaterial = new ParticleProcessMaterial
			{
				EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Sphere,
				EmissionSphereRadius = Radius * 0.7f,
				Direction = Vector3.Up,
				Spread = 20f,
				InitialVelocityMin = 0.1f,
				InitialVelocityMax = 0.35f,
				Gravity = new Vector3(0, 0.05f, 0),
				Color = Palette.Faded,
				ColorRamp = new GradientTexture1D
				{
					Gradient = new Gradient { Offsets = new[] { 0f, 0.3f, 1f }, Colors = new[] { new Color(1, 1, 1, 0), new Color(1, 1, 1, 0.6f), new Color(1, 1, 1, 0) } },
				},
			},
			DrawPass1 = new QuadMesh
			{
				Size = new Vector2(0.06f, 0.06f),
				Material = new StandardMaterial3D
				{
					BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
					ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, VertexColorUseAsAlbedo = true, AlbedoTexture = soft,
				},
			},
			Position = new Vector3(0, 0.5f, 0),
			VisibilityAabb = new Aabb(new Vector3(-Radius, -1, -Radius), new Vector3(Radius * 2, 12, Radius * 2)),
		};
	}
}
