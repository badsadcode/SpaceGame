using Godot;

namespace SpaceGame;

/// <summary>
/// Dunes and ridges from layered noise, at three scales so the world reads as vast:
///   local dunes (metres), mid mesas (tens of metres) and mega ridges (hundreds of metres, only far from the start).
///
/// Two meshes share one height function:
///   - a fine "near" patch (2 m cells, 840 m across) with collision, which FOLLOWS the player: when they move
///     far enough from its centre it is rebuilt around them on a worker thread and swapped in;
///   - a coarse "far" mesh (40 m cells) out to 8 km, which hides itself under the near patch in its vertex shader.
/// So wherever you walk - even to the ring - the ground under your feet is the detailed one.
/// HeightAt() is static and thread-safe (FastNoiseLite sampling only), so props can be placed without raycasts.
/// </summary>
public partial class Terrain : Node3D
{
	private const float NearHalf = 420f, NearCell = 2f;
	private const float FarHalf = 8000f, FarCell = 40f;
	/// The far mesh sinks vertices strictly inside this half-size around the near centre. One far cell smaller than
	/// the near patch, so the far mesh's sloped border cells always stay hidden under it.
	private const float FarHole = NearHalf - FarCell;
	/// Rebuild the near patch once the player is this far from its centre (leaves > 250 m of detail ahead).
	private const float RecentreDistance = 160f;

	/// Set by Main; the near patch follows this node.
	public Node3D? Follow { get; set; }

	private static readonly FastNoiseLite Broad = new() { Seed = 4, NoiseType = FastNoiseLite.NoiseTypeEnum.Simplex, Frequency = 0.0065f };
	private static readonly FastNoiseLite Fine = new() { Seed = 9, NoiseType = FastNoiseLite.NoiseTypeEnum.Simplex, Frequency = 0.03f };
	private static readonly FastNoiseLite Grit = new() { Seed = 21, NoiseType = FastNoiseLite.NoiseTypeEnum.Simplex, Frequency = 0.16f };
	private static readonly FastNoiseLite Mid = new() { Seed = 33, NoiseType = FastNoiseLite.NoiseTypeEnum.Simplex, Frequency = 0.0022f };
	private static readonly FastNoiseLite Mega = new() { Seed = 57, NoiseType = FastNoiseLite.NoiseTypeEnum.Simplex, Frequency = 0.00055f };

	private static readonly FastNoiseLite Rock = new() { Seed = 88, NoiseType = FastNoiseLite.NoiseTypeEnum.Simplex, Frequency = 0.045f };
	private static readonly FastNoiseLite Edge = new() { Seed = 71, NoiseType = FastNoiseLite.NoiseTypeEnum.Simplex, Frequency = 0.012f };

	/// The start: a rocky plateau ~110 m above the basin, with a cliff edge ahead (-Z) and a long walkable
	/// descent on the right (+X). You only feel distance when you can look down across it.
	public const float PlateauHeight = 110f;

	/// Small flat pads (centre, radius) where things stand: the spawn spot and the station.
	public static readonly Vector2 SpawnXZ = new(-4, -40);   // ~20 m back from the cliff edge
	public static readonly Vector2 StationXZ = new(30, -16);
	private static readonly (Vector2 c, float r)[] Pads = { (SpawnXZ, 5f), (StationXZ, 11f) };

	/// 1 on the plateau, 0 in the basin. Cliff line wanders with noise; the drop widens to a long slope toward +X.
	public static float EdgeZ(float x) => EdgeZStatic(x);

	/// The plateau top tilts gently down toward the edge (higher behind you), so the lip sits below eye level
	/// and the first view looks down into the basin instead of at a rise.
	private static float PlateauTilt(float x, float z) => Mathf.Clamp((z - EdgeZ(x)) * 0.12f, 0f, 24f);

	public static float PlateauFactor(float x, float z)
	{
		float edgeZ = EdgeZ(x);
		float width = Mathf.Lerp(28f, 280f, Mathf.SmoothStep(35f, 140f, x));   // steep cliff ahead, gentle slope to the right
		float onTop = Mathf.SmoothStep(edgeZ - width, edgeZ, z);
		float bounds = (1f - Mathf.SmoothStep(220f, 400f, Mathf.Abs(x))) * (1f - Mathf.SmoothStep(260f, 400f, z));
		return onTop * bounds;
	}

	/// Where the big basin crags stand. Shared by the terrain (which rises into a broad mound under each, so the crag
	/// reads as bedrock breaking through instead of a rock glued onto a dune) and by Rocks, which places the crag meshes.
	public readonly record struct Crag(float X, float Z, float Scale, float Widen, float Footprint);

	/// The banner's ring: centre (x, z) and radius. Its centre stands 0.6 R above the ground, so it meets the ground
	/// at x = centre +- 0.8 R. The terrain rises into a mound under each foot (see RingMounds).
	public static readonly Vector2 RingXZ = new(-380f, -2350f);
	public const float RingRadius = 420f;
	public static readonly float[] RingFeetX = { RingXZ.X - 0.8f * RingRadius, RingXZ.X + 0.8f * RingRadius };

	/// Tom's ring gate (assets/landmarks/ring_gate.glb, a walkable version of the banner): on the plateau, its ring
	/// ~10 m back from the cliff edge, turned so that looking through it from the steps frames the giant ring.
	// x = -260: the model's base is ~260 x 150 m, so this keeps its right edge ~110 m clear of the spawn and station
	public static readonly Vector2 GateXZ = new(-260f, EdgeZStatic(-260f) + 10f);
	public static readonly float GateYaw = Mathf.Atan2(-(RingXZ.X - GateXZ.X), -(RingXZ.Y - GateXZ.Y));   // local -Z toward the giant ring
	/// The model's steps end at local y = -2.2 around local z = 25; the ground in front of them is flattened to
	/// exactly this height (GateGround) so you walk straight onto the bottom step. The model's origin is 2.2 m above it.
	public static readonly float GateGround = PlateauHeight + Mathf.Clamp((GateXZ.Y + 35f - EdgeZStatic(GateXZ.X)) * 0.12f, 0f, 24f);

	/// Local gate coordinates (x right, z toward the approach) to world xz.
	public static Vector2 GateLocalToWorld(float lx, float lz)
	{
		float c = Mathf.Cos(GateYaw), s = Mathf.Sin(GateYaw);
		return GateXZ + new Vector2(lx * c + lz * s, -lx * s + lz * c);
	}

	/// World xz to gate-local (x right, z toward the approach).
	public static Vector2 GateWorldToLocal(float x, float z)
	{
		var d = new Vector2(x, z) - GateXZ;
		float c = Mathf.Cos(GateYaw), s = Mathf.Sin(GateYaw);
		return new Vector2(d.X * c - d.Y * s, d.X * s + d.Y * c);
	}

	/// Inside the gate model's footprint (its base of stone blocks), plus a margin: keep scattered rocks out.
	public static bool InGateFootprint(float x, float z, float margin)
	{
		var l = GateWorldToLocal(x, z);
		return l.X > -115f - margin && l.X < 146f + margin && l.Y > -47f - margin && l.Y < 107f + margin;
	}

	/// Weight 1 under the walkway and just in front of the steps, then a long fade into the tilted plateau
	/// (a short fade left the approach as a sunken trench: the plateau rises ~12 cm per metre away from the edge).
	private static float GatePadWeight(float x, float z)
	{
		var d = new Vector2(x, z) - GateXZ;
		float c = Mathf.Cos(GateYaw), s = Mathf.Sin(GateYaw);
		float lx = d.X * c - d.Y * s, lz = d.X * s + d.Y * c;   // world -> local
		float inX = 1f - Mathf.SmoothStep(34f, 54f, Mathf.Abs(lx));
		float inZ = Mathf.SmoothStep(-30f, -10f, lz) * (1f - Mathf.SmoothStep(32f, 120f, lz));
		return inX * inZ;
	}

	private static float EdgeZStatic(float x) => -62f + Edge.GetNoise2D(x, 0f) * 14f;

	private static float RingMounds(float x, float z)
	{
		float h = 0f;
		foreach (var fx in RingFeetX)
		{
			float dx = x - fx, dz = z - RingXZ.Y;
			if (dx * dx + dz * dz > 330f * 330f) continue;
			h = Mathf.Max(h, 48f * Mathf.SmoothStep(330f, 70f, Mathf.Sqrt(dx * dx + dz * dz)));
		}
		return h;
	}

	public static readonly Crag[] Crags = MakeCrags();

	private static Crag[] MakeCrags()
	{
		var rng = new RandomNumberGenerator { Seed = 4242 };
		var list = new System.Collections.Generic.List<Crag>();
		for (int i = 0; i < 16; i++)
		{
			float a = rng.RandfRange(-1.5f, 1.5f), r = rng.RandfRange(500f, 2200f);
			float x = Mathf.Sin(a) * r, z = -Mathf.Cos(a) * r - 60f;
			float scale = rng.RandfRange(18f, 40f), widen = rng.RandfRange(1.1f, 1.7f);
			if (PlateauFactor(x, z) > 0.1f) continue;
			list.Add(new Crag(x, z, scale, widen, 2.1f * scale * widen));   // the kit's peaks are ~4 m across
		}
		return list.ToArray();
	}

	/// A broad rise of ground under each crag: full height out to ~half its footprint, fading by ~2.4 footprints.
	private static float CragMounds(float x, float z)
	{
		float h = 0f;
		foreach (var c in Crags)
		{
			float dx = x - c.X, dz = z - c.Z;
			float far = c.Footprint * 2.4f;
			if (dx * dx + dz * dz > far * far) continue;
			float d = Mathf.Sqrt(dx * dx + dz * dz);
			h = Mathf.Max(h, c.Scale * 1.1f * Mathf.SmoothStep(far, c.Footprint * 0.5f, d));
		}
		return h;
	}

	public static float HeightAt(float x, float z)
	{
		float dist = Mathf.Sqrt(x * x + z * z);
		float plateau = PlateauFactor(x, z);

		// local dunes: sharp crests, soft troughs (calmer, rockier on the plateau)
		float b = Broad.GetNoise2D(x, z);
		float detail = (Mathf.Pow(1f - Mathf.Abs(b), 3f) * 11f + b * 5f) * Mathf.Lerp(1f, 0.12f, plateau)
			+ Fine.GetNoise2D(x, z) * 1.3f + Grit.GetNoise2D(x, z) * 0.12f;
		// rocky crinkle: small sharp ridges that give the ground something to catch the low sun with
		float rock = Rock.GetNoise2D(x, z);
		detail += (Mathf.Pow(1f - Mathf.Abs(rock), 2.5f) - 0.35f) * 0.9f;

		// mid mesas and mega ridges only grow well away from the start
		float midMask = Mathf.SmoothStep(250f, 1000f, dist);
		float megaMask = Mathf.SmoothStep(600f, 2600f, dist);
		float m = Mid.GetNoise2D(x, z);
		detail += Mathf.Pow(1f - Mathf.Abs(m), 3f) * 38f * midMask;
		float g = Mega.GetNoise2D(x, z);
		detail += Mathf.Pow(1f - Mathf.Abs(g), 2.4f) * 260f * megaMask;

		float flat = 0f;
		foreach (var (c, r) in Pads)
			flat = Mathf.Max(flat, 1f - Mathf.SmoothStep(r * 0.6f, r * 1.8f, new Vector2(x, z).DistanceTo(c)));
		float h = plateau * (PlateauHeight + PlateauTilt(x, z)) + detail * (1f - flat) + Mathf.Max(CragMounds(x, z), RingMounds(x, z));

		// the gate's approach: exactly flat at the bottom-step height, so there is no gap and no lip
		float pad = GatePadWeight(x, z);
		if (pad > 0f) h = Mathf.Lerp(h, GateGround, pad);

		float edge = Mathf.Max(Mathf.Abs(x), Mathf.Abs(z)) / FarHalf;
		return h * (1f - Mathf.SmoothStep(0.7f, 1f, edge));
	}

	private MeshInstance3D _nearMesh = null!;
	private CollisionShape3D _nearShape = null!;
	private StaticBody3D _nearBody = null!;
	private ShaderMaterial _nearMat = null!, _farMat = null!;
	private Vector2 _nearCentre;
	private System.Threading.Tasks.Task<NearData>? _pending;
	private static int[]? _nearIndices; // identical for every rebuild

	public override void _Ready()
	{
		var shader = GD.Load<Shader>("res://shaders/ground.gdshader");
		_nearMat = new ShaderMaterial { Shader = shader };
		_farMat = new ShaderMaterial { Shader = shader };

		_nearMesh = new MeshInstance3D();
		_nearBody = new StaticBody3D();
		_nearShape = new CollisionShape3D { Scale = Vector3.One * NearCell };
		_nearBody.AddChild(_nearShape);
		AddChild(_nearMesh);
		AddChild(_nearBody);

		// Follow may not be in the tree yet (Main adds it after us), so use its local position for the first patch.
		var start = Follow != null ? new Vector2(Follow.Position.X, Follow.Position.Z) : Vector2.Zero;
		Apply(BuildNear(Snap(start)));   // first patch is built synchronously so the player never stands on nothing

		var far = BuildFar();
		AddChild(new MeshInstance3D { Mesh = far, Position = new Vector3(0, -0.5f, 0), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		_farMat.SetShaderParameter("hole_half", FarHole);
	}

	/// True when the detailed patch (with collision) covers `p` and no rebuild is pending.
	public bool HasDetailAt(Vector2 p) => _pending == null && p.DistanceTo(_nearCentre) < NearHalf - 30f;

	public override void _Process(double delta)
	{
		if (_pending != null)
		{
			if (!_pending.IsCompleted) return;
			Apply(_pending.Result);
			_pending = null;
		}
		if (Follow == null) return;
		var p = new Vector2(Follow.GlobalPosition.X, Follow.GlobalPosition.Z);
		if (p.DistanceTo(_nearCentre) < RecentreDistance) return;
		var centre = Snap(p);
		_pending = System.Threading.Tasks.Task.Run(() => BuildNear(centre));
	}

	/// Snap centres to the far grid so near and far vertices line up.
	private static Vector2 Snap(Vector2 p) => new(Mathf.Round(p.X / FarCell) * FarCell, Mathf.Round(p.Y / FarCell) * FarCell);

	private sealed record NearData(Vector2 Centre, Vector3[] Verts, Vector3[] Norms, float[] Heights, int N);

	/// Pure data: safe to run on a worker thread (no Godot objects created here).
	private static NearData BuildNear(Vector2 centre)
	{
		int n = (int)Mathf.Round(NearHalf * 2f / NearCell) + 1;
		var h = new float[n * n];
		for (int j = 0; j < n; j++)
			for (int i = 0; i < n; i++)
				h[j * n + i] = HeightAt(centre.X - NearHalf + i * NearCell, centre.Y - NearHalf + j * NearCell);
		float H(int i, int j) => h[Mathf.Clamp(j, 0, n - 1) * n + Mathf.Clamp(i, 0, n - 1)];
		var verts = new Vector3[n * n];
		var norms = new Vector3[n * n];
		for (int j = 0; j < n; j++)
			for (int i = 0; i < n; i++)
			{
				// local coordinates: the patch node sits at the centre
				verts[j * n + i] = new Vector3(-NearHalf + i * NearCell, H(i, j), -NearHalf + j * NearCell);
				norms[j * n + i] = new Vector3(H(i - 1, j) - H(i + 1, j), 2f * NearCell, H(i, j - 1) - H(i, j + 1)).Normalized();
			}
		var data = new float[n * n];
		for (int k = 0; k < data.Length; k++) data[k] = h[k] / NearCell; // HeightMapShape3D cells are 1 unit; shape is scaled by the cell size
		return new NearData(centre, verts, norms, data, n);
	}

	/// Main thread: turn the data into a mesh and a collision shape and swap them in.
	private void Apply(NearData d)
	{
		_nearIndices ??= GridIndices(d.N);
		var arrays = new Godot.Collections.Array();
		arrays.Resize((int)Mesh.ArrayType.Max);
		arrays[(int)Mesh.ArrayType.Vertex] = d.Verts;
		arrays[(int)Mesh.ArrayType.Normal] = d.Norms;
		arrays[(int)Mesh.ArrayType.Index] = _nearIndices;
		var mesh = new ArrayMesh();
		mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
		mesh.SurfaceSetMaterial(0, _nearMat);

		var at = new Vector3(d.Centre.X, 0, d.Centre.Y);
		_nearMesh.Mesh = mesh;
		_nearMesh.Position = at;
		_nearShape.Shape = new HeightMapShape3D { MapWidth = d.N, MapDepth = d.N, MapData = d.Heights };
		_nearBody.Position = at;
		_nearCentre = d.Centre;
		_farMat.SetShaderParameter("hole_centre", d.Centre);
		GD.Print($"terrain: near patch centred at {d.Centre}");
	}

	private static int[] GridIndices(int n)
	{
		var idx = new int[(n - 1) * (n - 1) * 6];
		int k = 0;
		for (int j = 0; j < n - 1; j++)
			for (int i = 0; i < n - 1; i++)
			{
				int a = j * n + i, b = a + 1, c = a + n, d = c + 1;
				idx[k++] = a; idx[k++] = b; idx[k++] = c;
				idx[k++] = b; idx[k++] = d; idx[k++] = c;
			}
		return idx;
	}

	/// The coarse far mesh. No collision: the player only ever stands on the near patch, which follows them.
	private ArrayMesh BuildFar()
	{
		int n = (int)Mathf.Round(FarHalf * 2f / FarCell) + 1;
		var h = new float[n * n];
		for (int j = 0; j < n; j++)
			for (int i = 0; i < n; i++)
				h[j * n + i] = HeightAt(-FarHalf + i * FarCell, -FarHalf + j * FarCell);
		float H(int i, int j) => h[Mathf.Clamp(j, 0, n - 1) * n + Mathf.Clamp(i, 0, n - 1)];
		var verts = new Vector3[n * n];
		var norms = new Vector3[n * n];
		for (int j = 0; j < n; j++)
			for (int i = 0; i < n; i++)
			{
				verts[j * n + i] = new Vector3(-FarHalf + i * FarCell, H(i, j), -FarHalf + j * FarCell);
				norms[j * n + i] = new Vector3(H(i - 1, j) - H(i + 1, j), 2f * FarCell, H(i, j - 1) - H(i, j + 1)).Normalized();
			}
		var arrays = new Godot.Collections.Array();
		arrays.Resize((int)Mesh.ArrayType.Max);
		arrays[(int)Mesh.ArrayType.Vertex] = verts;
		arrays[(int)Mesh.ArrayType.Normal] = norms;
		arrays[(int)Mesh.ArrayType.Index] = GridIndices(n);
		var mesh = new ArrayMesh();
		mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
		mesh.SurfaceSetMaterial(0, _farMat);
		// The far mesh is moved down inside the hole by its shader; keep it from being culled as if it weren't.
		mesh.CustomAabb = new Aabb(new Vector3(-FarHalf, -400, -FarHalf), new Vector3(FarHalf * 2, 1200, FarHalf * 2));
		return mesh;
	}
}
