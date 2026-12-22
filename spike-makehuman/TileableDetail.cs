using AdamAndEve.Rendering;

namespace MhSpike;

/// <summary>
/// Round 6, task 5 — the detail-map layer (the game industry's standard
/// answer to a low-resolution base atlas).
///
/// The measured problem (NOTES round 6): the MH 2048² atlas gives the
/// face-front region 234k texels over 52,211 mm² ≈ 2.1 px/mm, so one
/// pore (0.3–0.5 mm) is under one texel — pores in the diffuse are
/// painted spots, and no amount of sharpening changes that. This
/// generator bakes a TILEABLE 512² detail set whose texel density at
/// the renderer's tiling factor (26 repeats over the atlas UV, ≈ 6
/// tiles across the face) is ≈ 130 px/mm:
///
///   height  — pore geometry: ~2,600 pores per tile on a jittered
///             lattice (wrapped splats, so the tile repeats cleanly),
///             each a Gaussian depression with a slightly raised rim,
///             plus two octaves of periodic value noise for the
///             sub-pore grain. Pore spacing ≈ 0.45 mm, radius
///             0.10–0.22 mm — measured skin numbers, not decoration.
///   normal  — Sobel of the height field (periodic differences).
///   rough   — multiplier map, 0.5-centred: pores rougher (+), broad
///             low-frequency sebum patches smoother (−).
///   albedo  — multiplier map, 0.5-centred: pores slightly darker,
///             fine mottling ±3%.
///
/// The renderer (Renderer6) samples these on a second, denser UV
/// (base UV × DetailTile, wrapped) and composites: normals by UDN
/// blend, roughness multiplicatively, albedo multiplicatively, all
/// masked to the head/neck region in world space so the layer fades
/// before the atlas's body islands and the neck seam.
/// </summary>
public static class TileableDetail
{
    public sealed class Set
    {
        public required PngTexture Normal, Rough, Albedo;
    }

    public static Set Generate(string derivDir, int size = 512)
    {
        Directory.CreateDirectory(derivDir);
        string nPath = Path.Combine(derivDir, "detail_normal.png");
        string rPath = Path.Combine(derivDir, "detail_rough.png");
        string aPath = Path.Combine(derivDir, "detail_albedo.png");
        if (File.Exists(nPath) && File.Exists(rPath) && File.Exists(aPath))
            return new Set { Normal = PngTexture.Load(nPath), Rough = PngTexture.Load(rPath), Albedo = PngTexture.Load(aPath) };

        var rng = new Noise.Rng(6006);
        var height = new double[size * size];
        var rough = new double[size * size];
        var albedo = new double[size * size];
        for (int i = 0; i < size * size; i++) { rough[i] = 0.5; albedo[i] = 0.5; }

        double Px(double mm) => mm * size / 23.0; // one tile ≈ 23 mm of skin at the chosen tiling

        // --- pores: jittered lattice, wrapped splats ---
        int cells = 58; // ≈ 0.4 mm lattice pitch
        double cell = (double)size / cells;
        for (int cy = 0; cy < cells; cy++)
        for (int cx = 0; cx < cells; cx++)
        {
            double px = (cx + 0.5 + rng.Gauss(0.28)) * cell;
            double py = (cy + 0.5 + rng.Gauss(0.28)) * cell;
            double rad = Px(rng.Range(0.08, 0.17));
            double depth = rng.Range(0.55, 1.0);
            int R = (int)Math.Ceiling(rad * 2.6);
            int ix = (int)Math.Round(px), iy = (int)Math.Round(py);
            for (int dy = -R; dy <= R; dy++)
            for (int dx = -R; dx <= R; dx++)
            {
                double d = Math.Sqrt(dx * dx + dy * dy) / rad;
                if (d > 2.6) continue;
                double bowl = -Math.Exp(-d * d) * depth;                 // depression
                double rim = 0.30 * Math.Exp(-Math.Pow(d - 1.35, 2) / 0.35) * depth; // raised rim
                int x = ((ix + dx) % size + size) % size, y = ((iy + dy) % size + size) % size;
                int i = y * size + x;
                height[i] += bowl + rim;
                rough[i] += 0.10 * Math.Exp(-d * d);
                albedo[i] -= 0.030 * Math.Exp(-d * d);
            }
        }

        // --- periodic value noise: sub-pore grain + sebum patches ---
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            int i = y * size + x;
            double grain = PeriodicNoise(x, y, size, 64, 11) * 0.6 + PeriodicNoise(x, y, size, 128, 23) * 0.4;
            height[i] += grain * 0.045;
            double sebum = PeriodicNoise(x, y, size, 6, 37);
            rough[i] -= 0.06 * sebum;
            albedo[i] += 0.013 * PeriodicNoise(x, y, size, 24, 51);
            rough[i] += 0.03 * grain;
        }

        // --- height → normal (Sobel, periodic) ---
        var nImg = new RgbaImage(size, size);
        var rImg = new RgbaImage(size, size);
        var aImg = new RgbaImage(size, size);
        const double strength = 0.9;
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
        Console.WriteLine($"detail set baked: {size}x{size}, {cells * cells} pores/tile");
        return new Set { Normal = PngTexture.Load(nPath), Rough = PngTexture.Load(rPath), Albedo = PngTexture.Load(aPath) };
    }

    /// <summary>Tileable value noise: lattice of `freq` cells wrapped over the tile.</summary>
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
