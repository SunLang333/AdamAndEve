using AdamAndEve.Rendering;

namespace MhSpike;

/// <summary>
/// Smallest honest software rasteriser for the spike: perspective camera,
/// z-buffer, Gouraud shading (Blinn specular), 2x supersampling.
/// Not the project's HeadRenderer — that one only accepts the F# HeadModel.
/// </summary>
public static class SpikeRenderer
{
    public readonly record struct Mat(double R, double G, double B, double Specular, double Shininess);

    public static readonly Mat Clay = new(0.62, 0.60, 0.58, 0.05, 24);
    public static readonly Mat Skin = new(0.87, 0.63, 0.50, 0.18, 28);
    public static readonly Mat SkinFemale = new(0.90, 0.67, 0.55, 0.18, 28);
    public static readonly Mat EyeWhite = new(0.92, 0.92, 0.90, 0.35, 60);
    public static readonly Mat Teeth = new(0.90, 0.88, 0.82, 0.10, 30);
    public static readonly Mat Tongue = new(0.72, 0.36, 0.38, 0.20, 24);
    public static readonly Mat Lash = new(0.10, 0.08, 0.08, 0.0, 8);

    public static Mat MaterialFor(string group, bool clay, bool female)
    {
        if (clay) return Clay;
        return group switch
        {
            "helper-l-eye" or "helper-r-eye" => EyeWhite,
            "helper-upper-teeth" or "helper-lower-teeth" => Teeth,
            "helper-tongue" => Tongue,
            _ when group.Contains("eyelashes") => Lash,
            _ => female ? SkinFemale : Skin,
        };
    }

    /// <param name="keepGroup">Group filter; helpers we don't want (joints, tights, skirt, genital, hair cap) are dropped by the caller.</param>
    public static RgbaImage Render(MhMesh mesh, float[] positions, Func<string, bool> keepGroup,
        Func<string, Mat> material, (double X, double Y, double Z) headCentre, double frameHeight,
        double azimuthDeg, int width, int height)
    {
        int ss = 2;
        int W = width * ss, H = height * ss;
        var img = new float[W * H * 3];
        var depth = new double[W * H];
        Array.Fill(depth, double.PositiveInfinity);
        // background: neutral studio grey gradient baked at resolve time; start mid-grey
        for (int i = 0; i < W * H; i++) { img[i * 3] = 0.16f; img[i * 3 + 1] = 0.17f; img[i * 3 + 2] = 0.19f; }

        // Normals: area-weighted face normals accumulated per vertex.
        var normals = new double[mesh.VertexCount * 3];
        var tris = new List<(int A, int B, int C, string G)>();
        for (int q = 0; q < mesh.QuadCount; q++)
        {
            string g = mesh.QuadGroups[q];
            if (!keepGroup(g)) continue;
            int a = mesh.QuadIndices[q * 4], b = mesh.QuadIndices[q * 4 + 1],
                c = mesh.QuadIndices[q * 4 + 2], d = mesh.QuadIndices[q * 4 + 3];
            tris.Add((a, b, c, g)); tris.Add((a, c, d, g));
        }
        foreach (var (a, b, c, _) in tris)
        {
            var ab = Sub(P(positions, b), P(positions, a));
            var ac = Sub(P(positions, c), P(positions, a));
            var n = Cross(ab, ac);
            foreach (int v in new[] { a, b, c })
            {
                normals[v * 3] += n.X; normals[v * 3 + 1] += n.Y; normals[v * 3 + 2] += n.Z;
            }
        }
        for (int v = 0; v < mesh.VertexCount; v++)
        {
            double len = Math.Sqrt(normals[v * 3] * normals[v * 3] + normals[v * 3 + 1] * normals[v * 3 + 1] + normals[v * 3 + 2] * normals[v * 3 + 2]);
            if (len > 1e-12) { normals[v * 3] /= len; normals[v * 3 + 1] /= len; normals[v * 3 + 2] /= len; }
        }

        // Camera: orbit around head centre. MakeHuman space: +Y up, +Z toward viewer at azimuth 0.
        double az = azimuthDeg * Math.PI / 180.0;
        double dist = frameHeight * 1.9;
        var eye = (X: headCentre.X + Math.Sin(az) * dist, Y: headCentre.Y + frameHeight * 0.06, Z: headCentre.Z + Math.Cos(az) * dist);
        var fwd = Norm(Sub(headCentre, eye));
        var right = Norm(Cross(fwd, (0, 1, 0)));
        var up = Cross(right, fwd);
        double fovTan = (frameHeight * 0.5) / dist; // frame exactly frameHeight at target depth
        var light = Norm((0.45, 0.75, 0.85));
        var light2 = Norm((-0.6, 0.15, 0.45));

        (double X, double Y, double Z) P2(int v) => P(positions, v);
        foreach (var (a, b, c, g) in tris)
        {
            var mat = material(g);
            var va = P2(a); var vb = P2(b); var vc = P2(c);
            var pa = Project(va); var pb = Project(vb); var pc = Project(vc);
            if (pa is null || pb is null || pc is null) continue;
            var (x0, y0, z0) = pa.Value; var (x1, y1, z1) = pb.Value; var (x2, y2, z2) = pc.Value;
            double area = (x1 - x0) * (y2 - y0) - (x2 - x0) * (y1 - y0);
            // MakeHuman's OBJ faces are wound so that, in this renderer's
            // screen space (y down), front faces have NEGATIVE signed area.
            // Verified empirically: culling area>=0 reproduces the no-cull
            // image exactly; culling area<=0 (the naive assumption) shows
            // inside-out helper shells through the cheeks.
            if (area >= 0) continue;
            double ia = Shade(a), ib = Shade(b), ic = Shade(c);
            double sa = Spec(a), sb = Spec(b), sc = Spec(c);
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
                double shade = w0 * ia + w1 * ib + w2 * ic;
                double spec = w0 * sa + w1 * sb + w2 * sc;
                img[px * 3] = (float)Math.Min(1, mat.R * shade + spec);
                img[px * 3 + 1] = (float)Math.Min(1, mat.G * shade + spec);
                img[px * 3 + 2] = (float)Math.Min(1, mat.B * shade + spec);
            }

            double Shade(int v)
            {
                var n = (X: normals[v * 3], Y: normals[v * 3 + 1], Z: normals[v * 3 + 2]);
                double d1 = Math.Max(0, Dot(n, light));
                double d2 = Math.Max(0, Dot(n, light2)) * 0.35;
                return 0.34 + 0.62 * d1 + d2;
            }
            double Spec(int v)
            {
                if (mat.Specular <= 0) return 0;
                var n = (X: normals[v * 3], Y: normals[v * 3 + 1], Z: normals[v * 3 + 2]);
                var view = Norm(Sub(eye, P2(v)));
                var h = Norm((light.X + view.X, light.Y + view.Y, light.Z + view.Z));
                return mat.Specular * Math.Pow(Math.Max(0, Dot(n, h)), mat.Shininess);
            }
            (double X, double Y, double Z)? Project((double X, double Y, double Z) p)
            {
                var rel = Sub(p, eye);
                double cx = Dot(rel, right), cy = Dot(rel, up), cz = Dot(rel, fwd);
                if (cz <= 0.05) return null;
                // fovTan is the vertical half-angle tangent: frameHeight fits
                // vertically at the target depth; horizontal corrected by aspect.
                double sx = (0.5 + (cx / cz) / fovTan * 0.5 * (H / (double)W)) * W;
                double sy = (0.5 - (cy / cz) / fovTan * 0.5) * H;
                return (sx, sy, cz);
            }
        }

        // Downsample 2x2 and gamma-encode into RgbaImage.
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

    private static byte Gamma(double linear) =>
        (byte)Math.Clamp(Math.Pow(Math.Max(0, linear), 1 / 2.2) * 255, 0, 255);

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
