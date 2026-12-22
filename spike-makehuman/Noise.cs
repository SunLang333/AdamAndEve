namespace MhSpike;

/// <summary>
/// Our own small deterministic noise kit (hash-based value noise + fbm in 3D),
/// in the same spirit as the main project's Rng module but written fresh for
/// the spike. Used by the procedural skin detail layer, the own-offset
/// asymmetry field, and the seed sampler.
/// </summary>
public static class Noise
{
    public static uint Hash(int x, int y, int z, int seed)
    {
        unchecked
        {
            uint h = (uint)seed * 374761393u + (uint)x * 668265263u + (uint)y * 2246822519u + (uint)z * 1274126177u;
            h = (h ^ (h >> 13)) * 1274126177u;
            return h ^ (h >> 16);
        }
    }

    private static double Lattice(int x, int y, int z, int seed) => (Hash(x, y, z, seed) & 0xFFFFFF) / (double)0x1000000;

    private static double Smooth(double t) => t * t * (3 - 2 * t);

    /// <summary>Trilinear value noise, roughly 0..1.</summary>
    public static double Value3(double x, double y, double z, int seed)
    {
        int x0 = (int)Math.Floor(x), y0 = (int)Math.Floor(y), z0 = (int)Math.Floor(z);
        double fx = Smooth(x - x0), fy = Smooth(y - y0), fz = Smooth(z - z0);
        double v = 0;
        for (int dz = 0; dz <= 1; dz++)
        for (int dy = 0; dy <= 1; dy++)
        for (int dx = 0; dx <= 1; dx++)
        {
            double w = (dx == 0 ? 1 - fx : fx) * (dy == 0 ? 1 - fy : fy) * (dz == 0 ? 1 - fz : fz);
            v += Lattice(x0 + dx, y0 + dy, z0 + dz, seed) * w;
        }
        return v;
    }

    /// <summary>Fractal sum, roughly 0..1 centred near 0.5.</summary>
    public static double Fbm3(double x, double y, double z, int seed, int octaves = 3)
    {
        double sum = 0, amp = 0.5, norm = 0;
        for (int i = 0; i < octaves; i++)
        {
            sum += amp * Value3(x, y, z, seed + i * 101);
            norm += amp; amp *= 0.5; x *= 2.03; y *= 2.03; z *= 2.03;
        }
        return sum / norm;
    }

    /// <summary>Small seeded RNG for character sampling (xoshiro-style splitmix).</summary>
    public sealed class Rng
    {
        private ulong _s;
        public Rng(int seed) { _s = (ulong)(seed * 6364136223846793005L + 1442695040888963407L); Next(); }
        public ulong Next()
        {
            _s += 0x9E3779B97F4A7C15UL;
            ulong z = _s;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }
        public double Unit() => (Next() >> 11) / (double)(1UL << 53);
        public double Range(double lo, double hi) => lo + (hi - lo) * Unit();
        /// <summary>Approximate normal via sum of uniforms, clamped to ±2.2 sigma-ish.</summary>
        public double Gauss(double sigma) => Math.Clamp((Unit() + Unit() + Unit() - 1.5) * 2.0, -2.2, 2.2) * sigma;
    }
}
