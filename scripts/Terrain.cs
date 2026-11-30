using Godot;

namespace SpaceGame;

/// <summary>
/// Dunes and ridges from layered noise, at three scales so the world reads as vast:
///   local dunes (metres), mid mesas (tens of metres) and mega ridges (hundreds of metres, only far from the start).
/// Two meshes share one height function: a fine near mesh with collision, and a coarse far mesh out to 8 km.
/// HeightAt() is static so props can be placed on the surface without raycasts.
/// </summary>
public partial class Terrain : Node3D
{
	private const float NearHalf = 420f, NearCell = 2.5f;
	private const float FarHalf = 8000f, FarCell = 40f, FarHole = 400f;

	private static readonly FastNoiseLite Broad = new() { Seed = 4, NoiseType = FastNoiseLite.NoiseTypeEnum.Simplex, Frequency = 0.0065f };
	private static readonly FastNoiseLite Fine = new() { Seed = 9, NoiseType = FastNoiseLite.NoiseTypeEnum.Simplex, Frequency = 0.03f };
	private static readonly FastNoiseLite Grit = new() { Seed = 21, NoiseType = FastNoiseLite.NoiseTypeEnum.Simplex, Frequency = 0.16f };
	private static readonly FastNoiseLite Mid = new() { Seed = 33, NoiseType = FastNoiseLite.NoiseTypeEnum.Simplex, Frequency = 0.0022f };
	private static readonly FastNoiseLite Mega = new() { Seed = 57, NoiseType = FastNoiseLite.NoiseTypeEnum.Simplex, Frequency = 0.00055f };

	private static readonly FastNoiseLite Edge = new() { Seed = 71, NoiseType = FastNoiseLite.NoiseTypeEnum.Simplex, Frequency = 0.012f };

	/// The start: a rocky plateau ~110 m above the basin, with a cliff edge ahead (-Z) and a long walkable
	/// descent on the right (+X). You only feel distance when you can look down across it.
	public const float PlateauHeight = 110f;

	/// Small flat pads (centre, radius) where things stand: the spawn spot and the station.
	public static readonly Vector2 SpawnXZ = new(-4, -40);   // ~20 m back from the cliff edge
	public static readonly Vector2 StationXZ = new(30, -16);
	private static readonly (Vector2 c, float r)[] Pads = { (SpawnXZ, 5f), (StationXZ, 11f) };

	/// 1 on the plateau, 0 in the basin. Cliff line wanders with noise; the drop widens to a long slope toward +X.
	private static float EdgeZ(float x) => -62f + Edge.GetNoise2D(x, 0f) * 14f;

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

	public static float HeightAt(float x, float z)
	{
		float dist = Mathf.Sqrt(x * x + z * z);
		float plateau = PlateauFactor(x, z);

		// local dunes: sharp crests, soft troughs (calmer, rockier on the plateau)
		float b = Broad.GetNoise2D(x, z);
		float detail = (Mathf.Pow(1f - Mathf.Abs(b), 3f) * 11f + b * 5f) * Mathf.Lerp(1f, 0.12f, plateau)
			+ Fine.GetNoise2D(x, z) * 1.3f + Grit.GetNoise2D(x, z) * 0.12f;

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
		float h = plateau * (PlateauHeight + PlateauTilt(x, z)) + detail * (1f - flat);

		float edge = Mathf.Max(Mathf.Abs(x), Mathf.Abs(z)) / FarHalf;
		return h * (1f - Mathf.SmoothStep(0.7f, 1f, edge));
	}

	public override void _Ready()
	{
		var mat = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/ground.gdshader") };

		var near = new Grid(NearHalf, NearCell);
		AddChild(new MeshInstance3D { Mesh = near.BuildMesh(0f, mat) });
		AddChild(near.BuildCollision(0f, Vector3.Zero));

		// Far ring out to 8 km: coarse, no shadows, sunk 1 m so it never shows through the near mesh at the seam.
		// It has collision too, so the horizon is a place you can actually walk to.
		var far = new Grid(FarHalf, FarCell);
		var sink = new Vector3(0, -1f, 0);
		AddChild(new MeshInstance3D { Mesh = far.BuildMesh(FarHole, mat), Position = sink, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		AddChild(far.BuildCollision(FarHole, sink));
	}

	/// A square height grid over [-half, half]. Heights are sampled once; mesh normals and collision reuse them.
	private sealed class Grid
	{
		private readonly float _half, _cell;
		private readonly int _n;
		private readonly float[] _h;

		public Grid(float half, float cell)
		{
			_half = half;
			_cell = cell;
			_n = (int)Mathf.Round(half * 2f / cell) + 1;
			_h = new float[_n * _n];
			for (int j = 0; j < _n; j++)
				for (int i = 0; i < _n; i++)
					_h[j * _n + i] = HeightAt(X(i), X(j));
		}

		private float X(int i) => -_half + i * _cell;
		private float H(int i, int j) => _h[Mathf.Clamp(j, 0, _n - 1) * _n + Mathf.Clamp(i, 0, _n - 1)];
		private bool InHole(float x0, float z0, float hole) =>
			hole > 0f && x0 >= -hole - 0.01f && x0 + _cell <= hole + 0.01f && z0 >= -hole - 0.01f && z0 + _cell <= hole + 0.01f;

		/// Cells entirely inside |x|,|z| <= hole are skipped: that area belongs to the near mesh.
		public ArrayMesh BuildMesh(float hole, Material mat)
		{
			var verts = new Vector3[_n * _n];
			var norms = new Vector3[_n * _n];
			for (int j = 0; j < _n; j++)
				for (int i = 0; i < _n; i++)
				{
					verts[j * _n + i] = new Vector3(X(i), H(i, j), X(j));
					// central differences from the grid itself (one-sided at the border via clamping)
					norms[j * _n + i] = new Vector3(H(i - 1, j) - H(i + 1, j), 2f * _cell, H(i, j - 1) - H(i, j + 1)).Normalized();
				}
			var idx = new System.Collections.Generic.List<int>((_n - 1) * (_n - 1) * 6);
			for (int j = 0; j < _n - 1; j++)
				for (int i = 0; i < _n - 1; i++)
				{
					if (InHole(X(i), X(j), hole)) continue;
					int a = j * _n + i, b = a + 1, c = a + _n, d = c + 1;
					idx.Add(a); idx.Add(b); idx.Add(c);
					idx.Add(b); idx.Add(d); idx.Add(c);
				}
			var arrays = new Godot.Collections.Array();
			arrays.Resize((int)Mesh.ArrayType.Max);
			arrays[(int)Mesh.ArrayType.Vertex] = verts;
			arrays[(int)Mesh.ArrayType.Normal] = norms;
			arrays[(int)Mesh.ArrayType.Index] = idx.ToArray();
			var mesh = new ArrayMesh();
			mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
			mesh.SurfaceSetMaterial(0, mat);
			return mesh;
		}

		/// HeightMapShape3D is made for exactly this and is far cheaper than a trimesh of the same grid.
		/// Its cells are 1 unit, so the shape is scaled uniformly by the cell size and heights are divided by it.
		/// Inside the hole the heights are dropped far below the near terrain so the two collisions never overlap.
		public StaticBody3D BuildCollision(float hole, Vector3 offset)
		{
			var data = new float[_n * _n];
			for (int j = 0; j < _n; j++)
				for (int i = 0; i < _n; i++)
				{
					bool inside = hole > 0f && Mathf.Abs(X(i)) < hole - 0.01f && Mathf.Abs(X(j)) < hole - 0.01f;
					data[j * _n + i] = (inside ? -500f : _h[j * _n + i]) / _cell;
				}
			var body = new StaticBody3D { Position = offset };
			body.AddChild(new CollisionShape3D
			{
				Shape = new HeightMapShape3D { MapWidth = _n, MapDepth = _n, MapData = data },
				Scale = Vector3.One * _cell,
			});
			return body;
		}
	}
}
