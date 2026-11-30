using Godot;

namespace SpaceGame;

/// <summary>
/// Authored-feeling dunes and ridges from layered noise, with flat pads where we place buildings.
/// HeightAt() is static so props can be placed on the surface without raycasts.
/// </summary>
public partial class Terrain : Node3D
{
	public const float Size = 700f;
	private const float Cell = 2.5f;

	private static readonly FastNoiseLite Broad = new() { Seed = 4, NoiseType = FastNoiseLite.NoiseTypeEnum.Simplex, Frequency = 0.0065f };
	private static readonly FastNoiseLite Fine = new() { Seed = 9, NoiseType = FastNoiseLite.NoiseTypeEnum.Simplex, Frequency = 0.03f };
	private static readonly FastNoiseLite Grit = new() { Seed = 21, NoiseType = FastNoiseLite.NoiseTypeEnum.Simplex, Frequency = 0.16f };

	/// Flat pads (centre, radius): spawn area and the station.
	private static readonly (Vector2 c, float r)[] Pads = { (new Vector2(0, 0), 14f), (new Vector2(7, -22), 20f) };

	public static float HeightAt(float x, float z)
	{
		// ridged dunes: sharp crests, soft troughs
		float b = Broad.GetNoise2D(x, z);
		float crest = Mathf.Pow(1f - Mathf.Abs(b), 3f);
		float h = crest * 9f + b * 4f + Fine.GetNoise2D(x, z) * 1.3f + Grit.GetNoise2D(x, z) * 0.12f;

		float flat = 0f;
		foreach (var (c, r) in Pads)
			flat = Mathf.Max(flat, 1f - Mathf.SmoothStep(r * 0.5f, r * 1.8f, new Vector2(x, z).DistanceTo(c)));
		h *= 1f - flat;

		float edge = Mathf.Max(Mathf.Abs(x), Mathf.Abs(z)) / (Size * 0.5f);
		return h * (1f - Mathf.SmoothStep(0.65f, 1f, edge));
	}

	public override void _Ready()
	{
		int n = (int)(Size / Cell) + 1;
		var verts = new Vector3[n * n];
		var norms = new Vector3[n * n];
		float half = Size * 0.5f;
		for (int j = 0; j < n; j++)
			for (int i = 0; i < n; i++)
			{
				float x = -half + i * Cell, z = -half + j * Cell;
				verts[j * n + i] = new Vector3(x, HeightAt(x, z), z);
				const float e = 0.5f;
				norms[j * n + i] = new Vector3(HeightAt(x - e, z) - HeightAt(x + e, z), 2 * e, HeightAt(x, z - e) - HeightAt(x, z + e)).Normalized();
			}
		var idx = new int[(n - 1) * (n - 1) * 6];
		int k = 0;
		for (int j = 0; j < n - 1; j++)
			for (int i = 0; i < n - 1; i++)
			{
				int a = j * n + i, b = a + 1, c = a + n, d = c + 1;
				idx[k++] = a; idx[k++] = b; idx[k++] = c;
				idx[k++] = b; idx[k++] = d; idx[k++] = c;
			}

		var arrays = new Godot.Collections.Array();
		arrays.Resize((int)Mesh.ArrayType.Max);
		arrays[(int)Mesh.ArrayType.Vertex] = verts;
		arrays[(int)Mesh.ArrayType.Normal] = norms;
		arrays[(int)Mesh.ArrayType.Index] = idx;
		var mesh = new ArrayMesh();
		mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
		mesh.SurfaceSetMaterial(0, new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/ground.gdshader") });
		AddChild(new MeshInstance3D { Mesh = mesh });

		var body = new StaticBody3D();
		body.AddChild(new CollisionShape3D { Shape = mesh.CreateTrimeshShape() });
		AddChild(body);
	}
}
