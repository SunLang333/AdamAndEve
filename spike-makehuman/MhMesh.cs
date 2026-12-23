using System.Globalization;

namespace MhSpike;

/// <summary>
/// Minimal Wavefront OBJ reader written for this spike. Understands the subset
/// MakeHuman's base.obj uses: v / vt / g and quad faces in v/vt form.
/// Faces keep the name of the OBJ group they were declared under, which is how
/// MakeHuman separates the body from helper geometry (eyeballs, tongue, teeth,
/// joint markers, clothing helpers).
/// </summary>
public sealed class MhMesh
{
    public required float[] Positions;          // xyz per vertex
    public required float[] Uvs;                // uv per vertex (first vt wins; base.obj is 1:1 enough for a spike)
    public required int[] QuadIndices;          // 4 vertex indices per face
    public required string[] QuadGroups;        // group name per face
    // Per-corner UVs exactly as the OBJ declares them (4 uv pairs
    // per quad, aligned with QuadIndices). 2,262 base-mesh vertices
    // carry more than one vt (UV seams); the collapsed Uvs above
    // lose that, which is what SeamSplit repairs at render time.
    public required float[] QuadCornerUvs;
    public int VertexCount => Positions.Length / 3;
    public int QuadCount => QuadIndices.Length / 4;

    public static MhMesh LoadObj(string path)
    {
        var pos = new List<float>();
        var uv = new List<float>();
        var vertUv = new Dictionary<int, int>();
        var quads = new List<int>();
        var cornerTi = new List<int>();
        var groups = new List<string>();
        string group = "";
        foreach (var raw in File.ReadLines(path))
        {
            if (raw.Length == 0 || raw[0] == '#') continue;
            var p = raw.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            switch (p[0])
            {
                case "v":
                    pos.Add(F(p[1])); pos.Add(F(p[2])); pos.Add(F(p[3]));
                    break;
                case "vt":
                    uv.Add(F(p[1])); uv.Add(F(p[2]));
                    break;
                case "g":
                    group = p.Length > 1 ? p[1] : "";
                    break;
                case "f":
                    if (p.Length != 5) throw new InvalidDataException($"expected quad face, got: {raw}");
                    for (int i = 1; i <= 4; i++)
                    {
                        var parts = p[i].Split('/');
                        int vi = int.Parse(parts[0], CultureInfo.InvariantCulture) - 1;
                        quads.Add(vi);
                        if (parts.Length > 1 && parts[1].Length > 0)
                        {
                            int ti = int.Parse(parts[1], CultureInfo.InvariantCulture) - 1;
                            vertUv.TryAdd(vi, ti);
                            cornerTi.Add(ti);
                        }
                        else cornerTi.Add(-1);
                    }
                    groups.Add(group);
                    break;
            }
        }
        var uvArr = new float[pos.Count / 3 * 2];
        foreach (var (vi, ti) in vertUv)
        {
            uvArr[vi * 2] = uv[ti * 2];
            uvArr[vi * 2 + 1] = uv[ti * 2 + 1];
        }
        var cornerUvArr = new float[cornerTi.Count * 2];
        for (int i = 0; i < cornerTi.Count; i++)
        {
            if (cornerTi[i] < 0) continue;
            cornerUvArr[i * 2] = uv[cornerTi[i] * 2];
            cornerUvArr[i * 2 + 1] = uv[cornerTi[i] * 2 + 1];
        }
        return new MhMesh
        {
            Positions = pos.ToArray(), Uvs = uvArr, QuadIndices = quads.ToArray(),
            QuadGroups = groups.ToArray(), QuadCornerUvs = cornerUvArr,
        };
    }

    /// <summary>
    /// MakeHuman .target parser. Format (implemented from the file format as
    /// observed in the asset files themselves, not from MakeHuman source):
    /// comment lines start with '#'; every data line is
    /// "vertexIndex dx dy dz" — an offset added to that base-mesh vertex.
    /// </summary>
    public static Dictionary<int, (float X, float Y, float Z)> LoadTarget(string path)
    {
        var map = new Dictionary<int, (float, float, float)>();
        foreach (var raw in File.ReadLines(path))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line[0] == '#') continue;
            var p = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (p.Length != 4) continue;
            int idx = int.Parse(p[0], CultureInfo.InvariantCulture);
            map[idx] = (F(p[1]), F(p[2]), F(p[3]));
        }
        return map;
    }

    /// <summary>Returns a new position array: base + sum(weight * target).</summary>
    public float[] ApplyTargets(params (Dictionary<int, (float X, float Y, float Z)> Target, double Weight)[] targets)
    {
        var result = (float[])Positions.Clone();
        foreach (var (target, w) in targets)
        {
            if (w == 0) continue;
            foreach (var (idx, d) in target)
            {
                result[idx * 3] += (float)(d.X * w);
                result[idx * 3 + 1] += (float)(d.Y * w);
                result[idx * 3 + 2] += (float)(d.Z * w);
            }
        }
        return result;
    }

    private static float F(string s) => float.Parse(s, CultureInfo.InvariantCulture);
}
