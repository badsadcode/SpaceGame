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

	/// Flat pads (centre, radius): spawn area and the station.
	private static readonly (Vector2 c, float r)[] Pads = { (new Vector2(0, 0), 14f), (new Vector2(7, -22), 20f) };

	public static float HeightAt(float x, float z)
	{
		float dist = Mathf.Sqrt(x * x + z * z);

		// local dunes: sharp crests, soft troughs
		float b = Broad.GetNoise2D(x, z);
		float h = Mathf.Pow(1f - Mathf.Abs(b), 3f) * 11f + b * 5f + Fine.GetNoise2D(x, z) * 1.3f + Grit.GetNoise2D(x, z) * 0.12f;

		// mid mesas and mega ridges only grow once you are well away from the start
		float midMask = Mathf.SmoothStep(120f, 900f, dist);
		float megaMask = Mathf.SmoothStep(500f, 2600f, dist);
		float m = Mid.GetNoise2D(x, z);
		h += Mathf.Pow(1f - Mathf.Abs(m), 3f) * 38f * midMask;
		float g = Mega.GetNoise2D(x, z);
		h += Mathf.Pow(1f - Mathf.Abs(g), 2.4f) * 260f * megaMask;

		float flat = 0f;
		foreach (var (c, r) in Pads)
			flat = Mathf.Max(flat, 1f - Mathf.SmoothStep(r * 0.5f, r * 1.8f, new Vector2(x, z).DistanceTo(c)));
		h *= 1f - flat;

		float edge = Mathf.Max(Mathf.Abs(x), Mathf.Abs(z)) / FarHalf;
		return h * (1f - Mathf.SmoothStep(0.7f, 1f, edge));
	}

	public override void _Ready()
	{
		var mat = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/ground.gdshader") };

		var near = BuildMesh(NearHalf, NearCell, 0f, mat);
		AddChild(new MeshInstance3D { Mesh = near });
		var body = new StaticBody3D();
		body.AddChild(new CollisionShape3D { Shape = near.CreateTrimeshShape() });
		AddChild(body);

		// Far ring: coarse, no collision, no shadows, sunk 1 m so it never fights the near mesh at the seam.
		var far = BuildMesh(FarHalf, FarCell, FarHole, mat);
		AddChild(new MeshInstance3D { Mesh = far, Position = new Vector3(0, -1f, 0), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
		// Walkable all the way out, so the horizon is a place you can actually go to.
		var farBody = new StaticBody3D { Position = new Vector3(0, -1f, 0) };
		farBody.AddChild(new CollisionShape3D { Shape = far.CreateTrimeshShape() });
		AddChild(farBody);
	}

	/// Grid mesh over [-half, half]; cells entirely inside |x|,|z| <= hole are skipped (that area belongs to the near mesh).
	private static ArrayMesh BuildMesh(float half, float cell, float hole, Material mat)
	{
		int n = (int)Mathf.Round(half * 2f / cell) + 1;
		var verts = new Vector3[n * n];
		var norms = new Vector3[n * n];
		float e = cell * 0.5f;
		for (int j = 0; j < n; j++)
			for (int i = 0; i < n; i++)
			{
				float x = -half + i * cell, z = -half + j * cell;
				verts[j * n + i] = new Vector3(x, HeightAt(x, z), z);
				norms[j * n + i] = new Vector3(HeightAt(x - e, z) - HeightAt(x + e, z), 2 * e, HeightAt(x, z - e) - HeightAt(x, z + e)).Normalized();
			}
		var idx = new System.Collections.Generic.List<int>((n - 1) * (n - 1) * 6);
		for (int j = 0; j < n - 1; j++)
			for (int i = 0; i < n - 1; i++)
			{
				float x0 = -half + i * cell, z0 = -half + j * cell;
				if (hole > 0f && x0 >= -hole - 0.01f && x0 + cell <= hole + 0.01f && z0 >= -hole - 0.01f && z0 + cell <= hole + 0.01f) continue;
				int a = j * n + i, b = a + 1, c = a + n, d = c + 1;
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
}
