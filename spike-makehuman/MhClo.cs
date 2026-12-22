namespace MhSpike;

/// <summary>
/// Round 4: MakeHuman ".mhclo" proxy fitting, reimplemented from the file
/// format as observed in the asset files themselves (same discipline as
/// the .target parser — no MakeHuman code involved).
///
/// Format, as observed in eyelashes01.mhclo (CC0):
///   x_scale &lt;vertA&gt; &lt;vertB&gt; &lt;baseDistance&gt;
///   y_scale ... / z_scale ...   — one line per axis: two base-mesh vertex
///     indices whose separation along that axis calibrates how much a
///     proxy offset along the axis grows/shrinks when the body morphs.
///     The third number is that pair's distance ON THE BASE MESH
///     (verified numerically against base.obj for eyelashes01:
///     x 1.4800, y 2.3298, z 1.9221 — exact matches).
///   verts 0                      — header of the vertex map; followed by
///     one base-mesh vertex index per line, in proxy-vertex order.
///     (eyelashes01: 250 entries, base verts 14742–14991 — precisely the
///     base mesh's eyelash helper vertices, in order.)
///
/// Fit rule: fitted[k] = morphed[map[k]] + (proxy[k] − base[map[k]]) · s,
/// with s per axis = |morphed[a] − morphed[b]| / baseDistance.
/// </summary>
public sealed class MhClo
{
    public required int[] VertMap;
    public required (int A, int B, double BaseDist) ScaleX, ScaleY, ScaleZ;

    public static MhClo Load(string path)
    {
        var map = new List<int>();
        (int, int, double) sx = (0, 0, 1), sy = (0, 0, 1), sz = (0, 0, 1);
        bool inVerts = false;
        foreach (var raw in File.ReadLines(path))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line[0] == '#') continue;
            var p = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            switch (p[0])
            {
                case "x_scale": sx = (int.Parse(p[1]), int.Parse(p[2]), double.Parse(p[3], System.Globalization.CultureInfo.InvariantCulture)); inVerts = false; break;
                case "y_scale": sy = (int.Parse(p[1]), int.Parse(p[2]), double.Parse(p[3], System.Globalization.CultureInfo.InvariantCulture)); inVerts = false; break;
                case "z_scale": sz = (int.Parse(p[1]), int.Parse(p[2]), double.Parse(p[3], System.Globalization.CultureInfo.InvariantCulture)); inVerts = false; break;
                case "verts": inVerts = true; break;
                default:
                    if (inVerts && int.TryParse(p[0], out int idx)) map.Add(idx);
                    break;
            }
        }
        return new MhClo { VertMap = map.ToArray(), ScaleX = sx, ScaleY = sy, ScaleZ = sz };
    }

    /// <summary>Fit a proxy mesh (positions on the base body) onto a morphed
    /// position array of the base mesh. All faces are relabelled to
    /// <paramref name="groupName"/> (the proxy OBJ's own object name is not
    /// the asset name — eyelashes01.obj calls itself "eyelashes03").</summary>
    public static RenderMesh Fit(MhClo clo, MhMesh proxy, MhMesh baseMesh, float[] morphed, string groupName)
    {
        double AxisScale((int A, int B, double BaseDist) s, int axis) =>
            Math.Abs(morphed[s.A * 3 + axis] - morphed[s.B * 3 + axis]) / s.BaseDist;
        double kx = AxisScale(clo.ScaleX, 0), ky = AxisScale(clo.ScaleY, 1), kz = AxisScale(clo.ScaleZ, 2);
        if (proxy.VertexCount != clo.VertMap.Length)
            throw new InvalidDataException($"proxy has {proxy.VertexCount} verts, mhclo maps {clo.VertMap.Length}");
        var pos = new float[proxy.Positions.Length];
        for (int k = 0; k < proxy.VertexCount; k++)
        {
            int b = clo.VertMap[k];
            pos[k * 3] = (float)(morphed[b * 3] + (proxy.Positions[k * 3] - baseMesh.Positions[b * 3]) * kx);
            pos[k * 3 + 1] = (float)(morphed[b * 3 + 1] + (proxy.Positions[k * 3 + 1] - baseMesh.Positions[b * 3 + 1]) * ky);
            pos[k * 3 + 2] = (float)(morphed[b * 3 + 2] + (proxy.Positions[k * 3 + 2] - baseMesh.Positions[b * 3 + 2]) * kz);
        }
        var groups = new string[proxy.QuadCount];
        Array.Fill(groups, groupName);
        return new RenderMesh { Positions = pos, Uvs = proxy.Uvs, Quads = proxy.QuadIndices, Groups = groups };
    }
}
