using AdamAndEve.Rendering;

namespace MhSpike;

/// <summary>A renderable mesh chunk: positions, per-vertex UVs, quad faces with group names, optional per-vertex tint.</summary>
public sealed class RenderMesh
{
    public required float[] Positions;
    public required float[] Uvs;
    public required int[] Quads;      // 4 vertex indices per face
    public required string[] Groups;   // group per face
    public float[]? VertexTint;        // rgb multiplier per vertex (hair strand variation)
    public float[]? VertexAlpha;       // round 3: per-vertex alpha multiplier (hairline fades, cap edge)
    public float[]? VertexScalar;      // round 3: per-vertex scalar (skin thickness for SSS transmission)
    public float[]? VertexScalar2;     // round 5: per-vertex scalar 2 (radius of curvature, mm, for the pre-integrated SSS LUT)
    public float[]? VertexDir;         // round 3: per-vertex direction (hair strand tangent for Kajiya-Kay)
    public float[]? Normals;           // round 9: precomputed smooth normals (SeamSplit carries them across UV-seam splits); renderer accumulates its own when null
    public int VertexCount => Positions.Length / 3;
    public int QuadCount => Quads.Length / 4;

    public static RenderMesh FromMh(MhMesh m, Func<string, bool> keep)
    {
        var quads = new List<int>(); var groups = new List<string>();
        for (int q = 0; q < m.QuadCount; q++)
        {
            if (!keep(m.QuadGroups[q])) continue;
            for (int k = 0; k < 4; k++) quads.Add(m.QuadIndices[q * 4 + k]);
            groups.Add(m.QuadGroups[q]);
        }
        return new RenderMesh { Positions = m.Positions, Uvs = m.Uvs, Quads = quads.ToArray(), Groups = groups.ToArray() };
    }

    /// <summary>Same geometry, different positions (a morph result). UVs/groups shared.</summary>
    public RenderMesh WithPositions(float[] pos) =>
        new() { Positions = pos, Uvs = Uvs, Quads = Quads, Groups = Groups, VertexTint = VertexTint, VertexAlpha = VertexAlpha, VertexScalar = VertexScalar, VertexScalar2 = VertexScalar2, VertexDir = VertexDir, Normals = Normals };
}

/// <summary>Fragment material: texture or flat colour, specular, whether our skin detail layer applies.
/// Wrap is our subsurface-scattering approximation: diffuse wrap lighting. The
/// wrapped dot product lets the key light bleed past the terminator the way
/// light entering skin and re-emerging slightly beyond the lit hemisphere
/// does; Wrap=0 is plain Lambert, ~0.35–0.5 reads as skin. It is an
/// approximation — no thickness map, no transmission — and the notes say so.</summary>
public sealed record FragMat(PngTexture? Tex, (double R, double G, double B) Flat, double Specular, double Shininess, bool Detail, bool DoubleSided = false, double Wrap = 0.0);

/// <summary>
/// Round-2 renderer: same camera/lighting model as the round-1 spike renderer
/// (so images stay comparable), extended with per-pixel UV texture sampling,
/// per-pixel world position (for the procedural detail layer), extra meshes
/// (our hair), and per-vertex tint.
/// </summary>
public static class Renderer2
{
    public static RgbaImage Render(
        IReadOnlyList<(RenderMesh Mesh, Func<string, FragMat> Mat)> layers,
        HeadFrame frame, DetailParams detail,
        double azimuthDeg, int width, int height, double frameHeight = 2.9)
    {
        int ss = 2;
        int W = width * ss, H = height * ss;
        var img = new float[W * H * 3];
        var depth = new double[W * H];
        Array.Fill(depth, double.PositiveInfinity);
        for (int i = 0; i < W * H; i++) { img[i * 3] = 0.16f; img[i * 3 + 1] = 0.17f; img[i * 3 + 2] = 0.19f; }

        var centre = frame.Centre;
        double az = azimuthDeg * Math.PI / 180.0;
        double dist = frameHeight * 1.9;
        var eye = (X: centre.X + Math.Sin(az) * dist, Y: centre.Y + frameHeight * 0.06, Z: centre.Z + Math.Cos(az) * dist);
        var fwd = Norm(Sub(centre, eye));
        var right = Norm(Cross(fwd, (0, 1, 0)));
        var up = Cross(right, fwd);
        double fovTan = (frameHeight * 0.5) / dist;
        var light = Norm((0.45, 0.75, 0.85));
        var light2 = Norm((-0.6, 0.15, 0.45));

        foreach (var (mesh, matFor) in layers)
        {
            var pos = mesh.Positions;
            // Per-vertex normals from this mesh's own faces.
            var normals = new double[mesh.VertexCount * 3];
            var tris = new List<(int A, int B, int C, string G)>();
            for (int q = 0; q < mesh.QuadCount; q++)
            {
                int a = mesh.Quads[q * 4], b = mesh.Quads[q * 4 + 1], c = mesh.Quads[q * 4 + 2], d = mesh.Quads[q * 4 + 3];
                tris.Add((a, b, c, mesh.Groups[q])); tris.Add((a, c, d, mesh.Groups[q]));
            }
            foreach (var (a, b, c, _) in tris)
            {
                var ab = Sub(P(pos, b), P(pos, a)); var ac = Sub(P(pos, c), P(pos, a)); var n = Cross(ab, ac);
                foreach (int v in new[] { a, b, c }) { normals[v * 3] += n.X; normals[v * 3 + 1] += n.Y; normals[v * 3 + 2] += n.Z; }
            }
            for (int v = 0; v < mesh.VertexCount; v++)
            {
                double len = Math.Sqrt(normals[v * 3] * normals[v * 3] + normals[v * 3 + 1] * normals[v * 3 + 1] + normals[v * 3 + 2] * normals[v * 3 + 2]);
                if (len > 1e-12) { normals[v * 3] /= len; normals[v * 3 + 1] /= len; normals[v * 3 + 2] /= len; }
            }

            (double X, double Y, double Z) P2(int v) => P(pos, v);
            foreach (var (a, b, c, g) in tris)
            {
                var mat = matFor(g);
                var pa = Project(P2(a)); var pb = Project(P2(b)); var pc = Project(P2(c));
                if (pa is null || pb is null || pc is null) continue;
                var (x0, y0, z0) = pa.Value; var (x1, y1, z1) = pb.Value; var (x2, y2, z2) = pc.Value;
                double area = (x1 - x0) * (y2 - y0) - (x2 - x0) * (y1 - y0);
                if (!mat.DoubleSided && area >= 0) continue; // MH winding convention, as established in round 1
                if (area == 0) continue;
                double ia = Shade(a), ib = Shade(b), ic = Shade(c);
                double sa = Spec(a), sb = Spec(b), sc = Spec(c);
                var va = P2(a); var vb = P2(b); var vc = P2(c);
                (double U, double V) ua = (mesh.Uvs[a * 2], mesh.Uvs[a * 2 + 1]);
                (double U, double V) ub = (mesh.Uvs[b * 2], mesh.Uvs[b * 2 + 1]);
                (double U, double V) uc = (mesh.Uvs[c * 2], mesh.Uvs[c * 2 + 1]);
                int minX = Math.Max(0, (int)Math.Floor(Math.Min(x0, Math.Min(x1, x2))));
                int maxX = Math.Min(W - 1, (int)Math.Ceiling(Math.Max(x0, Math.Max(x1, x2))));
                int minY = Math.Max(0, (int)Math.Floor(Math.Min(y0, Math.Min(y1, y2))));
                int maxY = Math.Min(H - 1, (int)Math.Ceiling(Math.Max(y0, Math.Max(y1, y2))));
                for (int y = minY; y <= maxY; y++)
                for (int x = minX; x <= maxX; x++)
                {
                    double w0 = ((x1 - x) * (y2 - y) - (x2 - x) * (y1 - y)) / area;
                    double w1 = ((x2 - x) * (y0 - y) - (x0 - x) * (y2 - y)) / area;
                    double w2 = 1 - w0 - w1;
                    if (w0 < 0 || w1 < 0 || w2 < 0) continue;
                    double z = w0 * z0 + w1 * z1 + w2 * z2;
                    int px = y * W + x;
                    if (z >= depth[px]) continue;
                    depth[px] = z;
                    double u = w0 * ua.U + w1 * ub.U + w2 * uc.U;
                    double v = w0 * ua.V + w1 * ub.V + w2 * uc.V;
                    var wp = (X: w0 * va.X + w1 * vb.X + w2 * vc.X,
                              Y: w0 * va.Y + w1 * vb.Y + w2 * vc.Y,
                              Z: w0 * va.Z + w1 * vb.Z + w2 * vc.Z);
                    (double R, double G, double B) col;
                    if (mat.Tex is not null)
                    {
                        var s = mat.Tex.SampleLinear(u, v);
                        col = (s.R, s.G, s.B);
                    }
                    else col = mat.Flat;
                    if (mesh.VertexTint is not null)
                    {
                        double tr = w0 * mesh.VertexTint[a * 3] + w1 * mesh.VertexTint[b * 3] + w2 * mesh.VertexTint[c * 3];
                        double tg = w0 * mesh.VertexTint[a * 3 + 1] + w1 * mesh.VertexTint[b * 3 + 1] + w2 * mesh.VertexTint[c * 3 + 1];
                        double tb = w0 * mesh.VertexTint[a * 3 + 2] + w1 * mesh.VertexTint[b * 3 + 2] + w2 * mesh.VertexTint[c * 3 + 2];
                        col = (col.R * tr, col.G * tg, col.B * tb);
                    }
                    if (mat.Detail) col = SkinDetail.Apply(col, wp, frame, detail);
                    double shade = w0 * ia + w1 * ib + w2 * ic;
                    double spec = w0 * sa + w1 * sb + w2 * sc;
                    img[px * 3] = (float)Math.Min(1, col.R * shade + spec);
                    img[px * 3 + 1] = (float)Math.Min(1, col.G * shade + spec);
                    img[px * 3 + 2] = (float)Math.Min(1, col.B * shade + spec);
                }

                double Shade(int vtx)
                {
                    var n = (X: normals[vtx * 3], Y: normals[vtx * 3 + 1], Z: normals[vtx * 3 + 2]);
                    double d = Dot(n, light);
                    double d1 = mat.Wrap > 0 ? Math.Clamp((d + mat.Wrap) / (1 + mat.Wrap), 0, 1) : Math.Max(0, d);
                    double d2 = Math.Max(0, Dot(n, light2)) * 0.35;
                    return 0.34 + 0.62 * d1 + d2;
                }
                double Spec(int vtx)
                {
                    if (mat.Specular <= 0) return 0;
                    var n = (X: normals[vtx * 3], Y: normals[vtx * 3 + 1], Z: normals[vtx * 3 + 2]);
                    var view = Norm(Sub(eye, P2(vtx)));
                    var h = Norm((light.X + view.X, light.Y + view.Y, light.Z + view.Z));
                    return mat.Specular * Math.Pow(Math.Max(0, Dot(n, h)), mat.Shininess);
                }
            }

            (double X, double Y, double Z)? Project((double X, double Y, double Z) p)
            {
                var rel = Sub(p, eye);
                double cx = Dot(rel, right), cy = Dot(rel, up), cz = Dot(rel, fwd);
                if (cz <= 0.05) return null;
                double sx = (0.5 + (cx / cz) / fovTan * 0.5 * (H / (double)W)) * W;
                double sy = (0.5 - (cy / cz) / fovTan * 0.5) * H;
                return (sx, sy, cz);
            }
        }

        var outImg = new RgbaImage(width, height);
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            double r = 0, g = 0, b = 0;
            for (int dy = 0; dy < ss; dy++)
            for (int dx = 0; dx < ss; dx++)
            {
                int i = ((y * ss + dy) * W + (x * ss + dx)) * 3;
                r += img[i]; g += img[i + 1]; b += img[i + 2];
            }
            outImg.SetPixel(x, y, Gamma(r / 4), Gamma(g / 4), Gamma(b / 4));
        }
        return outImg;
    }

    private static byte Gamma(double linear) => (byte)Math.Clamp(Math.Pow(Math.Max(0, linear), 1 / 2.2) * 255, 0, 255);
    private static (double X, double Y, double Z) P(float[] pos, int v) => (pos[v * 3], pos[v * 3 + 1], pos[v * 3 + 2]);
    private static (double X, double Y, double Z) Sub((double X, double Y, double Z) a, (double X, double Y, double Z) b) => (a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    private static (double X, double Y, double Z) Cross((double X, double Y, double Z) a, (double X, double Y, double Z) b) =>
        (a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
    private static double Dot((double X, double Y, double Z) a, (double X, double Y, double Z) b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
    private static (double X, double Y, double Z) Norm((double X, double Y, double Z) a)
    {
        double l = Math.Sqrt(Dot(a, a));
        return l < 1e-12 ? a : (a.X / l, a.Y / l, a.Z / l);
    }
}
