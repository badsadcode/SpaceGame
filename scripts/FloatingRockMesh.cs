using Godot;

namespace SpaceGame;

/// <summary>
/// Procedural rock chunks that are rough all the way round, for things that float (gravity anomalies).
/// The kit rocks are modelled to sit on the ground and have flat-cut undersides, which give the game away in the air.
///
/// Recipe: a subdivided icosahedron, squashed a little, its vertices pushed in and out by noise (big lumps plus
/// sharper facets), the underside stretched downward into a broken, tapering keel (like the bottom of the banner's
/// floating island), then flat-shaded so it reads as faceted stone in the game's style. ~320 triangles.
/// Vertex colours carry a cavity term for rock.gdshader (darker in the dents).
/// </summary>
public static class FloatingRockMesh
{
	private const int Variants = 8;
	private static readonly ArrayMesh?[] Cache = new ArrayMesh?[Variants];

	/// One of a few cached variants; pick with any integer.
	public static ArrayMesh Get(int index)
	{
		int i = ((index % Variants) + Variants) % Variants;
		return Cache[i] ??= Build(1000 + i * 37);
	}

	private static ArrayMesh Build(int seed)
	{
		var noise = new FastNoiseLite { Seed = seed, NoiseType = FastNoiseLite.NoiseTypeEnum.Simplex, Frequency = 1.1f };
		var fine = new FastNoiseLite { Seed = seed + 1, NoiseType = FastNoiseLite.NoiseTypeEnum.Cellular, Frequency = 2.4f };
		var rng = new RandomNumberGenerator { Seed = (ulong)seed };
		var stretch = new Vector3(rng.RandfRange(0.85f, 1.25f), rng.RandfRange(0.7f, 0.95f), rng.RandfRange(0.85f, 1.25f));
		float keel = rng.RandfRange(0.35f, 0.8f);   // how far the underside hangs down

		var (verts, tris) = Icosphere(2);
		var shaped = new Vector3[verts.Length];
		var cavity = new float[verts.Length];
		for (int v = 0; v < verts.Length; v++)
		{
			var d = verts[v];
			float lump = noise.GetNoise3Dv(d * 1.3f);
			float facet = fine.GetNoise3Dv(d * 1.7f);
			float r = 1f + lump * 0.28f + facet * 0.12f;
			var p = d * r * stretch;
			// underside: a ragged keel, so it looks torn from the ground rather than set down
			if (p.Y < 0f) p.Y *= 1f + keel * (0.6f + 0.4f * noise.GetNoise3Dv(d * 3.1f + new Vector3(7, 0, 0)));
			shaped[v] = p;
			cavity[v] = Mathf.Clamp(0.55f + lump * 0.9f + facet * 0.3f, 0.3f, 1f);
		}

		// flat shading: every triangle gets its own vertices and its own face normal
		var st = new SurfaceTool();
		st.Begin(Mesh.PrimitiveType.Triangles);
		for (int t = 0; t < tris.Length; t += 3)
		{
			int a = tris[t], b = tris[t + 1], c = tris[t + 2];
			// the icosphere table is counter-clockwise seen from outside: that cross product points outward.
			// Godot's front faces are clockwise, so emit a, c, b.
			var n = (shaped[b] - shaped[a]).Cross(shaped[c] - shaped[a]).Normalized();
			foreach (int k in new[] { a, c, b })
			{
				st.SetNormal(n);
				st.SetColor(new Color(cavity[k], cavity[k], cavity[k]));
				st.AddVertex(shaped[k]);
			}
		}
		return st.Commit();
	}

	/// Unit icosphere: an icosahedron subdivided `levels` times (20 * 4^levels triangles).
	private static (Vector3[] verts, int[] tris) Icosphere(int levels)
	{
		float t = (1f + Mathf.Sqrt(5f)) / 2f;
		var v = new System.Collections.Generic.List<Vector3>
		{
			new(-1, t, 0), new(1, t, 0), new(-1, -t, 0), new(1, -t, 0),
			new(0, -1, t), new(0, 1, t), new(0, -1, -t), new(0, 1, -t),
			new(t, 0, -1), new(t, 0, 1), new(-t, 0, -1), new(-t, 0, 1),
		};
		for (int i = 0; i < v.Count; i++) v[i] = v[i].Normalized();
		var f = new System.Collections.Generic.List<int>
		{
			0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
			3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
		};
		var mid = new System.Collections.Generic.Dictionary<long, int>();
		int Mid(int a, int b)
		{
			long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
			if (mid.TryGetValue(key, out int m)) return m;
			v.Add(((v[a] + v[b]) * 0.5f).Normalized());
			return mid[key] = v.Count - 1;
		}
		for (int l = 0; l < levels; l++)
		{
			var nf = new System.Collections.Generic.List<int>(f.Count * 4);
			for (int i = 0; i < f.Count; i += 3)
			{
				int a = f[i], b = f[i + 1], c = f[i + 2];
				int ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
				nf.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
			}
			f = nf;
		}
		return (v.ToArray(), f.ToArray());
	}
}
