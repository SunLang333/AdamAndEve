using AdamAndEve.Rendering;

namespace MhSpike;

/// <summary>
/// Round 9, task 4 — the mid-frequency detail band.
///
/// Round 6's tileable detail layer covers 0.1–0.5 mm (pores on a
/// 0.4 mm lattice). The 0.5–3 mm band above it — where a real skin
/// surface carries its broad undulation, larger sparse pores, fine
/// lines and blotch — was left empty, so close-up faces read flat
/// between the diffuse's painted features and the pore grain. This
/// generator bakes a second tileable set at the SAME tiling as the
/// round-6 set (base UV × 26, one tile ≈ 23 mm of skin), so the two
/// layers stack in the shader without new UV math:
///
///   height — periodic-noise undulation at ≈5.8 / 2.6 / 1.35 mm
///            wavelengths (feature sizes ≈2.9 / 1.3 / 0.7 mm), ~380
///            sparse LARGE pores (Ø 0.45–0.85 mm, elliptical, jittered
///            — deliberately NOT a lattice), and ~46 fine lines:
///            short random-walk grooves 1.4–4 mm long with a
///            horizontal bias, the forehead/nasolabial line family;
///   rough  — 0.5-centred: undulation-coupled variation, broad
///            blotches, pores rougher;
///   albedo — 0.5-centred: mottling at the undulation frequencies,
///            pores and lines slightly darker.
///
/// Regional strength is NOT baked (the set is tileable and shared);
/// Renderer6 weights this layer by anatomical region — strongest at
/// the nose wings, medium on the cheeks, lighter on the forehead,
/// weakest on the chin/jaw — so the same tile reads differently
/// across the face and the uniform-print look of a single global
/// strength is avoided.
/// </summary>
public static class MidDetail
{
    public sealed class Set
    {
        public required PngTexture Normal, Rough, Albedo;
    }

    public static Set Generate(string derivDir, int size = 512)
    {
        Directory.CreateDirectory(derivDir);
        string nPath = Path.Combine(derivDir, "mid_normal.png");
        string rPath = Path.Combine(derivDir, "mid_rough.png");
        string aPath = Path.Combine(derivDir, "mid_albedo.png");
        if (File.Exists(nPath) && File.Exists(rPath) && File.Exists(aPath))
            return new Set { Normal = PngTexture.Load(nPath), Rough = PngTexture.Load(rPath), Albedo = PngTexture.Load(aPath) };

        var rng = new Noise.Rng(9009);
        var height = new double[size * size];
        var rough = new double[size * size];
        var albedo = new double[size * size];
        for (int i = 0; i < size * size; i++) { rough[i] = 0.5; albedo[i] = 0.5; }

        double Px(double mm) => mm * size / 23.0; // one tile ≈ 23 mm of skin

        // --- undulation: the 0.5–3 mm band's broad structure ---
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            int i = y * size + x;
            double u1 = PeriodicNoise(x, y, size, 4, 71);    // ≈5.8 mm wavelength
            double u2 = PeriodicNoise(x, y, size, 9, 73);    // ≈2.6 mm
            double u3 = PeriodicNoise(x, y, size, 17, 79);   // ≈1.35 mm
            height[i] += u1 * 0.34 + u2 * 0.20 + u3 * 0.09;
            rough[i] += u1 * 0.045 + u2 * 0.030;
            albedo[i] += u1 * 0.030 + u2 * 0.020;
            double blotch = PeriodicNoise(x, y, size, 5, 83);
            rough[i] += blotch * 0.055;
            albedo[i] += PeriodicNoise(x, y, size, 6, 89) * 0.016;
        }

        // --- sparse large pores: free placement, elliptical, varied ---
        int largePores = 380;
        for (int p = 0; p < largePores; p++)
        {
            double cx = rng.Unit() * size, cy = rng.Unit() * size;
            double rx = Px(rng.Range(0.22, 0.42)), ry = rx * rng.Range(0.6, 1.0);
            double rot = rng.Unit() * Math.PI;
            double depth = rng.Range(0.35, 0.8);
            int R = (int)Math.Ceiling(rx * 2.6);
            double cosr = Math.Cos(rot), sinr = Math.Sin(rot);
            for (int dy = -R; dy <= R; dy++)
            for (int dx = -R; dx <= R; dx++)
            {
                double ex = (dx * cosr + dy * sinr) / rx, ey = (-dx * sinr + dy * cosr) / ry;
                double d2 = ex * ex + ey * ey;
                if (d2 > 6.8) continue;
                double d = Math.Sqrt(d2);
                double bowl = -Math.Exp(-d2) * depth;
                double rim = 0.22 * Math.Exp(-Math.Pow(d - 1.4, 2) / 0.4) * depth;
                int x = ((int)Math.Round(cx) + dx % size + size) % size, y = ((int)Math.Round(cy) + dy % size + size) % size;
                int i = y * size + x;
                height[i] += bowl + rim;
                rough[i] += 0.07 * Math.Exp(-d2);
                albedo[i] -= 0.020 * Math.Exp(-d2);
            }
        }

        // --- fine lines: short curved grooves, horizontal bias ---
        int lines = 46;
        for (int ln = 0; ln < lines; ln++)
        {
            double x = rng.Unit() * size, y = rng.Unit() * size;
            double ang = rng.Gauss(0.6); // radians, biased to horizontal
            if (rng.Unit() < 0.5) ang += Math.PI;
            double depth = rng.Range(0.10, 0.22);
            int steps = (int)rng.Range(30, 88);
            for (int s = 0; s < steps; s++)
            {
                // groove cross-section: stamp a 3-px-wide soft trench
                for (int o = -2; o <= 2; o++)
                {
                    double ox = -Math.Sin(ang) * o, oy = Math.Cos(ang) * o;
                    int ix = ((int)Math.Round(x + ox) % size + size) % size;
                    int iy = ((int)Math.Round(y + oy) % size + size) % size;
                    int i = iy * size + ix;
                    double prof = Math.Exp(-o * o / 1.4);
                    height[i] -= depth * prof * 0.24;
                    albedo[i] -= 0.010 * prof;
                }
                ang += rng.Gauss(0.045);
                x += Math.Cos(ang) * 1.0; y += Math.Sin(ang) * 1.0;
            }
        }

        // --- height → normal (Sobel, periodic) ---
        var nImg = new RgbaImage(size, size);
        var rImg = new RgbaImage(size, size);
        var aImg = new RgbaImage(size, size);
        const double strength = 1.15;
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            int xm = (x - 1 + size) % size, xp = (x + 1) % size, ym = (y - 1 + size) % size, yp = (y + 1) % size;
            double dx = (height[y * size + xp] - height[y * size + xm]
                       + height[ym * size + xp] - height[ym * size + xm]
                       + height[yp * size + xp] - height[yp * size + xm]) / 3.0;
            double dy = (height[yp * size + x] - height[ym * size + x]
                       + height[yp * size + xp] - height[ym * size + xp]
                       + height[yp * size + xm] - height[ym * size + xm]) / 3.0;
            double nx = -dx * strength, ny = dy * strength, nz = 1.0;
            double il = 1.0 / Math.Sqrt(nx * nx + ny * ny + nz * nz);
            nImg.SetPixel(x, y, (byte)((nx * il * 0.5 + 0.5) * 255), (byte)((ny * il * 0.5 + 0.5) * 255), (byte)((nz * il * 0.5 + 0.5) * 255));
            int i = y * size + x;
            byte rb = (byte)(Math.Clamp(rough[i], 0.05, 0.95) * 255);
            byte ab = (byte)(Math.Clamp(albedo[i], 0.05, 0.95) * 255);
            rImg.SetPixel(x, y, rb, rb, rb);
            aImg.SetPixel(x, y, ab, ab, ab);
        }
        nImg.SavePng(nPath); rImg.SavePng(rPath); aImg.SavePng(aPath);
        Console.WriteLine($"mid detail set baked: {size}x{size}, {largePores} large pores, {lines} fine lines");
        return new Set { Normal = PngTexture.Load(nPath), Rough = PngTexture.Load(rPath), Albedo = PngTexture.Load(aPath) };
    }

    private static double PeriodicNoise(int x, int y, int size, int freq, int seed)
    {
        double fx = (double)x / size * freq, fy = (double)y / size * freq;
        int x0 = (int)Math.Floor(fx), y0 = (int)Math.Floor(fy);
        double tx = fx - x0, ty = fy - y0;
        tx = tx * tx * (3 - 2 * tx); ty = ty * ty * (3 - 2 * ty);
        double Lat(int ix, int iy) => Noise.Hash(((ix % freq) + freq) % freq, ((iy % freq) + freq) % freq, seed, seed) / (double)uint.MaxValue * 2 - 1;
        double a = Lat(x0, y0), b = Lat(x0 + 1, y0), c = Lat(x0, y0 + 1), d = Lat(x0 + 1, y0 + 1);
        return a + (b - a) * tx + (c - a) * ty + (a - b - c + d) * tx * ty;
    }
}
