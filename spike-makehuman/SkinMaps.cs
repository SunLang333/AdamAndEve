using AdamAndEve.Rendering;

namespace MhSpike;

/// <summary>
/// Round 4 skin-map pipeline. Asset hunt first (see NOTES round 4): the
/// 1.2.0 release package ships NO skin normal/specular/roughness maps
/// (verified against the package listing — normal maps exist only for
/// clothes/hair), and the official community skin pack (skins01) is
/// diffuse-only .mhmat skins. So the maps below are derived — but unlike
/// round 3's single uniform normal derivation, this pipeline is built
/// like a real skin-map set:
///
/// 1. Roughness map (texture space, from the diffuse): base roughness
///    modulated by the diffuse's own frequency content — high-frequency
///    luminance (pore grain, freckle edges) raises roughness slightly,
///    smooth painted areas sit lower. Stored as a data PNG (R = roughness
///    0..1, sampled raw). This map alone would still be uniform across
///    the face, so the renderer multiplies it by a REGION factor
///    (RegionRoughness): T-zone (forehead centre, nose, chin) is oilier
///    (×0.70), cheeks drier (×1.12) — the spatial variation a uniform
///    derivation cannot know about lives in the region layer, evaluated
///    per fragment in head-frame space like SkinDetail.
///
/// 2. Micro normal (texture space, tiling): a pore-scale tangent-space
///    normal built from a tileable heightfield — jittered-grid dimples
///    (pores) + two octaves of periodic value noise — NOT from the
///    diffuse, so it carries no painted colour information. Sampled at a
///    UV repeat so its scale is pore scale on the face, and blended over
///    the macro derived normal with a region strength (RegionMicro:
///    cheeks/nose full, forehead 0.7, lips 0.2, eye area 0.45).
///
/// Both outputs live under renders4/derived/ with *_derived names —
/// our product, not MH assets.
/// </summary>
public static class SkinMaps
{
    // ---------- roughness map ----------
    public static PngTexture RoughnessFromDiffuse(PngTexture diffuse, string outPng)
    {
        if (File.Exists(outPng)) return PngTexture.Load(outPng);
        int W = diffuse.Width, H = diffuse.Height;
        var lum = new double[W * H];
        for (int j = 0; j < H; j++)
        for (int i = 0; i < W; i++)
        {
            var s = diffuse.SampleLinear((i + 0.5) / W, 1.0 - (j + 0.5) / H);
            lum[j * W + i] = 0.2126 * s.R + 0.7152 * s.G + 0.0722 * s.B;
        }
        var blurFine = BoxBlur(lum, W, H, 3);
        var blurCoarse = BoxBlur(lum, W, H, 24);
        var img = new RgbaImage(W, H);
        for (int idx = 0; idx < W * H; idx++)
        {
            double hf = lum[idx] - blurFine[idx];          // pore-scale grain
            double lf = blurFine[idx] - blurCoarse[idx];    // patchiness
            double rough = 0.58
                + Math.Clamp(hf * 1.1, -0.08, 0.10)         // grain reads rougher
                + Math.Clamp(lf * 0.35, -0.06, 0.06);
            rough = Math.Clamp(rough, 0.36, 0.82);
            byte b = (byte)Math.Clamp(rough * 255, 0, 255);
            int p = idx * 4;
            img.Pixels[p] = img.Pixels[p + 1] = img.Pixels[p + 2] = b;
            img.Pixels[p + 3] = 255;
        }
        img.SavePng(outPng);
        Console.WriteLine($"  derived roughness map {W}x{H} -> {outPng}");
        return PngTexture.Load(outPng);
    }

    // ---------- tiling micro normal ----------
    public static PngTexture MicroNormal(string outPng, int size = 512)
    {
        if (File.Exists(outPng)) return PngTexture.Load(outPng);
        int W = size, H = size;
        var height = new double[W * H];
        // Pore dimples on a jittered 24x24 grid (periodic -> tiles).
        const int cells = 24;
        var rng = new Noise.Rng(4242);
        var jx = new double[cells * cells]; var jy = new double[cells * cells];
        var jd = new double[cells * cells];
        for (int i = 0; i < cells * cells; i++) { jx[i] = rng.Unit(); jy[i] = rng.Unit(); jd[i] = 0.5 + rng.Unit(); }
        double cell = (double)W / cells;
        for (int j = 0; j < H; j++)
        for (int i = 0; i < W; i++)
        {
            double h = 0;
            int ci = (int)(i / cell), cj = (int)(j / cell);
            for (int dj = -1; dj <= 1; dj++)
            for (int di = -1; di <= 1; di++)
            {
                int gi = (ci + di + cells) % cells, gj = (cj + dj + cells) % cells;
                int g = gj * cells + gi;
                double px = (ci + di + jx[g]) * cell, py = (cj + dj + jy[g]) * cell;
                double dx = Math.Abs(i - px); if (dx > W / 2) dx = W - dx;
                double dy = Math.Abs(j - py); if (dy > H / 2) dy = H - dy;
                double d2 = dx * dx + dy * dy;
                double rad = cell * 0.30 * jd[g];
                h -= Math.Exp(-d2 / (rad * rad)) * 0.75;
            }
            // Two octaves of periodic value noise (integer lattice frequencies tile exactly).
            h += 0.30 * PeriodicValue(i / (double)W, j / (double)H, 32, 777);
            h += 0.16 * PeriodicValue(i / (double)W, j / (double)H, 64, 1231);
            height[j * W + i] = h;
        }
        var img = new RgbaImage(W, H);
        const double strength = 0.85;
        for (int j = 0; j < H; j++)
        for (int i = 0; i < W; i++)
        {
            double gx = (height[j * W + (i + 1) % W] - height[j * W + (i - 1 + W) % W]) * 0.5;
            double gy = (height[((j + 1) % H) * W + i] - height[((j - 1 + H) % H) * W + i]) * 0.5;
            double nx = -gx * strength, ny = gy * strength, nz = 1.0;
            double l = Math.Sqrt(nx * nx + ny * ny + nz * nz);
            int p = (j * W + i) * 4;
            img.Pixels[p] = (byte)Math.Clamp((nx / l * 0.5 + 0.5) * 255, 0, 255);
            img.Pixels[p + 1] = (byte)Math.Clamp((ny / l * 0.5 + 0.5) * 255, 0, 255);
            img.Pixels[p + 2] = (byte)Math.Clamp((nz / l * 0.5 + 0.5) * 255, 0, 255);
            img.Pixels[p + 3] = 255;
        }
        img.SavePng(outPng);
        Console.WriteLine($"  derived micro normal {W}x{H} -> {outPng}");
        return PngTexture.Load(outPng);
    }

    private static double PeriodicValue(double u, double v, int freq, int seed)
    {
        double x = u * freq, y = v * freq;
        int x0 = (int)Math.Floor(x), y0 = (int)Math.Floor(y);
        double fx = x - x0, fy = y - y0;
        double sx = fx * fx * (3 - 2 * fx), sy = fy * fy * (3 - 2 * fy);
        double Lat(int i, int j) => ((Noise.Hash((i % freq + freq) % freq, (j % freq + freq) % freq, 17, seed) & 0xFFFF) / 65535.0);
        double a = Lat(x0, y0), b = Lat(x0 + 1, y0), c = Lat(x0, y0 + 1), d = Lat(x0 + 1, y0 + 1);
        return (a + (b - a) * sx + (c - a) * sy + (a - b - c + d) * sx * sy) - 0.5;
    }

    // ---------- region factors (head-frame space, per fragment) ----------

    /// <summary>Roughness multiplier by facial region: T-zone oilier,
    /// cheeks drier. 1.0 outside the head band.</summary>
    public static double RegionRoughness((double X, double Y, double Z) p, HeadFrame f)
    {
        if (p.Y < f.Chin.Y - 0.30) return 1.0;
        double m = 1.0;
        // T-zone: forehead centre band, nose bridge+tip, chin centre.
        m = MixMul(m, 0.80, Gauss(p, (f.Centre.X, f.EyeY + 0.62, f.Centre.Z + 0.42), 0.34));
        m = MixMul(m, 0.78, Gauss(p, (f.Centre.X, f.EyeY - 0.28, f.NoseTip.Z - 0.05), 0.26));
        m = MixMul(m, 0.84, Gauss(p, (f.Centre.X, f.Chin.Y + 0.10, f.Chin.Z - 0.02), 0.24));
        // Cheeks: drier.
        m = MixMul(m, 1.13, Gauss(p, (f.Centre.X - 0.46, f.EyeY - 0.34, f.Centre.Z + 0.38), 0.30));
        m = MixMul(m, 1.13, Gauss(p, (f.Centre.X + 0.46, f.EyeY - 0.34, f.Centre.Z + 0.38), 0.30));
        // Lips: slightly smoother than skin but not oily-shiny.
        double dx = (p.X - f.Mouth.X) / 0.30, dy = (p.Y - f.Mouth.Y) / 0.15;
        if (dx * dx + dy * dy < 1.4) m = MixMul(m, 0.88, 0.7);
        return m;
    }

    /// <summary>Micro-normal strength by region: pores read on cheeks and
    /// nose, stay quiet on lips and around the eyes.</summary>
    public static double RegionMicro((double X, double Y, double Z) p, HeadFrame f)
    {
        if (p.Y < f.Chin.Y - 0.30) return 0.35;
        double s = 0.45;
        double cheek = Math.Max(
            Gauss(p, (f.Centre.X - 0.46, f.EyeY - 0.34, f.Centre.Z + 0.38), 0.32),
            Gauss(p, (f.Centre.X + 0.46, f.EyeY - 0.34, f.Centre.Z + 0.38), 0.32));
        s = s + (1.0 - s) * cheek;
        double nose = Gauss(p, (f.Centre.X, f.EyeY - 0.28, f.NoseTip.Z - 0.05), 0.26);
        s = s + (1.0 - s) * nose * 0.8;
        // Lips: quiet.
        double dx = (p.X - f.Mouth.X) / 0.30, dy = (p.Y - f.Mouth.Y) / 0.15;
        double lipD = dx * dx + dy * dy;
        if (lipD < 1.4) s = Math.Min(s, 0.20 + 0.5 * lipD);
        // Eye band: quieter (thin skin, and the lash line must stay clean).
        double eyeBand = Math.Max(
            Gauss(p, f.EyeL, 0.30), Gauss(p, f.EyeR, 0.30));
        s = Math.Min(s, 1.0 - 0.5 * eyeBand + 0.0) ;
        if (eyeBand > 0.4) s = Math.Min(s, 0.32);
        return Math.Clamp(s, 0.0, 1.0);
    }

    private static double MixMul(double cur, double target, double w) =>
        cur * (1.0 + (target - 1.0) * Math.Clamp(w, 0, 1));

    private static double Gauss((double X, double Y, double Z) p, (double X, double Y, double Z) c, double sigma)
    {
        double dx = p.X - c.X, dy = p.Y - c.Y, dz = p.Z - c.Z;
        return Math.Exp(-(dx * dx + dy * dy + dz * dz) / (2 * sigma * sigma));
    }

    private static double[] BoxBlur(double[] src, int W, int H, int r)
    {
        var tmp = new double[W * H]; var dst = new double[W * H];
        for (int j = 0; j < H; j++)
        for (int i = 0; i < W; i++)
        {
            double s = 0; int n = 0;
            for (int k = -r; k <= r; k++) { int xx = Math.Clamp(i + k, 0, W - 1); s += src[j * W + xx]; n++; }
            tmp[j * W + i] = s / n;
        }
        for (int j = 0; j < H; j++)
        for (int i = 0; i < W; i++)
        {
            double s = 0; int n = 0;
            for (int k = -r; k <= r; k++) { int yy = Math.Clamp(j + k, 0, H - 1); s += tmp[yy * W + i]; n++; }
            dst[j * W + i] = s / n;
        }
        return dst;
    }
}
