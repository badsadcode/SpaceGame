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
///
/// It notices you. Moving through it, the pieces near you shy away (harder the faster you move). Standing still,
/// after a couple of seconds the field quiets (less bobbing) and its pieces lean in toward a loose ring around you,
/// as if studying you. Move again and they scatter. Everything eases; nothing snaps.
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
		public Vector3 Disp;        // current reaction offset (eased toward its target every frame)
		public bool Heavy;          // big rocks: lean in far less and keep their distance
	}

	// --- reaction to the player ---
	private const float ShyRadius = 5.5f;      // pieces closer than this to the surveyor move away
	private const float ShyPush = 2.6f;        // metres at point blank, at full agitation
	private const float StudyRing = 3.5f;      // standing still, pieces lean toward a ring this far from the surveyor
	private const float StudyLean = 0.35f;     // how far toward that ring (fraction of the way)
	private const float StillDelay = 2f;       // seconds of stillness before the field starts to study you
	private Node3D? _player;
	private float _agitation;                  // 0..1, rises fast while you move, fades over a few seconds
	private float _stillTime;
	private float _attention;                  // 0..1, rises slowly while you stand still inside
	private Vector3 _lastPlayerPos;

	private readonly List<Piece> _big = new();
	private readonly List<Piece> _small = new();
	private readonly List<(MultiMesh mm, Transform3D partXf)> _pebbleMeshes = new();
	private readonly List<(int mesh, int slot)> _pebbleSlots = new();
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
			// big rocks hover clear of the surveyor's head (their own size counts): you walk under them, never through
			p.Height = Mathf.Max(rng.RandfRange(2.5f, 7f) * (1f - p.Offset.Length() / Radius * 0.6f), 3.4f + 2.4f * p.Scale);
			p.Heavy = true;
			// Rounded all the way round (Noor's generator stones, ~0.8-2.7 m): the ground kit's flat-cut bottoms look
			// wrong from below. Procedural chunks are the fallback if the assets are missing.
			if (ResourceLoader.Exists("res://assets/floaters/Mossy_forest_stone_01_LOD0.glb"))
			{
				p.Scale *= 2.2f;
				p.Node = Rocks.CreateVisual(rng, p.Scale, Rocks.Family.MossyStone);
			}
			else
			{
				p.Scale *= 1.8f;
				p.Node = new MeshInstance3D { Mesh = FloatingRockMesh.Get(rng.RandiRange(0, 99)), MaterialOverride = Rocks.MaterialFor(Rocks.Family.CrackedRock) };
			}
			AddChild(p.Node);
			_big.Add(p);
		}

		// pebbles: everywhere, lifting more toward the centre (the gradient that sells it)
		// pebbles: three different small stones for variety (procedural chunks if the assets are missing)
		var kinds = ResourceLoader.Exists("res://assets/floaters/Rock_01_LOD1.glb")
			? Rocks.SmallMeshes(Rocks.Family.Floater, 3, rng)
			: new List<(Mesh, Transform3D, Material)> { (FloatingRockMesh.Get(rng.RandiRange(0, 99)), Transform3D.Identity, Rocks.MaterialFor(Rocks.Family.AngularBoulder)) };
		var counts = new int[kinds.Count];
		for (int i = 0; i < Pebbles; i++)
		{
			var p = NewPiece(rng, Mathf.Sqrt(rng.Randf()));
			float lift = 1f - p.Offset.Length() / Radius;                  // 0 at the rim, 1 at the centre
			p.Scale = rng.RandfRange(0.25f, 0.8f);                           // the stones are ~0.5-0.8 m: pebbles 12-60 cm
			p.Height = 0.05f + lift * lift * rng.RandfRange(1f, 5.5f);
			p.BobAmp *= 0.3f + lift;                                         // rim pebbles barely stir
			_small.Add(p);
			int k = rng.RandiRange(0, kinds.Count - 1);
			_pebbleSlots.Add((k, counts[k]++));
		}
		for (int k = 0; k < kinds.Count; k++)
		{
			var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = kinds[k].Item1, InstanceCount = counts[k] };
			_pebbleMeshes.Add((mm, kinds[k].Item2));
			AddChild(new MultiMeshInstance3D { Multimesh = mm, MaterialOverride = kinds[k].Item3 });
		}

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
		float dt = (float)delta;
		_t += dt;
		// Only animate when someone could see it move (cheap anyway: a few hundred transforms).
		var cam = GetViewport().GetCamera3D();
		if (cam != null && cam.GlobalPosition.DistanceTo(GlobalPosition) > 400f) return;
		UpdateAwareness(dt);
		Animate(_t, dt);
	}

	/// How agitated the field is (you moving) and how attentive (you standing still inside it).
	private void UpdateAwareness(float dt)
	{
		_player ??= GetTree().GetFirstNodeInGroup("player") as Node3D;
		if (_player == null || dt <= 0f) return;
		var pos = _player.GlobalPosition;
		float speed = new Vector2(pos.X - _lastPlayerPos.X, pos.Z - _lastPlayerPos.Z).Length() / dt;
		_lastPlayerPos = pos;
		bool inside = new Vector2(pos.X - GlobalPosition.X, pos.Z - GlobalPosition.Z).Length() < Radius * 1.2f;
		bool moving = speed > 0.4f && speed < 50f;   // (ignore teleports)

		_agitation = moving ? Mathf.MoveToward(_agitation, Mathf.Clamp(speed / 5f, 0.4f, 1f), dt * 3f) : Mathf.MoveToward(_agitation, 0f, dt / 3f);
		_stillTime = moving || !inside ? 0f : _stillTime + dt;
		float wantAttention = _stillTime > StillDelay ? 1f : 0f;
		_attention = Mathf.MoveToward(_attention, wantAttention, dt * (wantAttention > _attention ? 0.25f : 1.2f)); // slow to gather, quick to scatter
	}

	/// Where a piece wants to be pushed, relative to its rest position: away from a moving surveyor, toward a ring
	/// around a still one.
	private Vector3 ReactionTarget(Vector3 restLocal, Piece p)
	{
		if (_player == null) return Vector3.Zero;
		var me = _player.GlobalPosition - GlobalPosition + Vector3.Up * 1.1f;   // roughly chest height
		var d = restLocal - me;
		float dist = d.Length();
		if (dist < 0.001f) d = Vector3.Right; else d /= dist;
		var target = Vector3.Zero;
		if (dist < ShyRadius)
		{
			float k = 1f - dist / ShyRadius;
			target += (d + Vector3.Up * 0.35f).Normalized() * k * k * ShyPush * (p.Heavy ? 0.5f : 1f) * (0.35f + _agitation) * (1f - _attention);
		}
		if (_attention > 0.001f && dist < Radius * 1.4f)
		{
			// heavy rocks keep a wide berth (their own size plus a few metres) and only lean a little
			float ring = p.Heavy ? StudyRing + 3f + 4f * p.Scale : StudyRing;
			var ringPoint = me + new Vector3(d.X, d.Y * 0.4f, d.Z).Normalized() * ring;
			target += (ringPoint - restLocal) * StudyLean * (p.Heavy ? 0.3f : 1f) * _attention;
		}
		return target;
	}

	private void Animate(float t, float dt = 0f)
	{
		float breathe = 1f + 0.12f * Mathf.Sin(t * Mathf.Tau / 20f);   // the whole field rises and settles together
		float calm = 1f - 0.65f * _attention;                            // watched by a still surveyor, it quiets
		// pushes away are quick, leaning in is slow and deliberate
		float easeShy = 1f - Mathf.Exp(-4f * dt), easeStudy = 1f - Mathf.Exp(-0.8f * dt);
		Transform3D Xf(Piece p, float scale)
		{
			float ang = p.Orbit * t * calm;
			var off = p.Offset.Rotated(ang);
			// ground under the piece, so pieces at the rim follow the terrain
			float local = Terrain.HeightAt(GlobalPosition.X + off.X, GlobalPosition.Z + off.Y) - GlobalPosition.Y;
			float y = local + p.Height * breathe + Mathf.Sin(t * p.BobFreq * Mathf.Tau + p.Phase) * p.BobAmp * calm;
			var rest = new Vector3(off.X, y, off.Y);
			if (dt > 0f)
			{
				var target = ReactionTarget(rest, p);
				p.Disp = p.Disp.Lerp(target, target.LengthSquared() > p.Disp.LengthSquared() && _attention < 0.5f ? easeShy : easeStudy);
			}
			var pos = rest + p.Disp;
			pos.Y = Mathf.Max(pos.Y, local + 0.03f);   // never pushed into the ground
			var basis = new Basis(p.SpinAxis, p.SpinSpeed * t * (calm * 0.7f + 0.3f)) * p.BaseBasis;
			return new Transform3D(basis.Scaled(Vector3.One * scale), pos);
		}
		foreach (var p in _big) p.Node!.Transform = Xf(p, p.Scale);
		for (int i = 0; i < _small.Count; i++)
		{
			var (mesh, slot) = _pebbleSlots[i];
			var (mm, partXf) = _pebbleMeshes[mesh];
			mm.SetInstanceTransform(slot, Xf(_small[i], _small[i].Scale) * partXf);
		}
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
