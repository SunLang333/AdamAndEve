namespace MhSpike;

/// <summary>
/// OUR procedural skin detail layer — the first of the "own things" stacked on
/// top of the CC0 MakeHuman diffuse. Everything here is generated from the
/// surface point's position in the head frame with our own noise code:
/// pore grain, low-frequency tone unevenness with a warmth bias, freckle
/// spots clustered on the nose bridge and cheeks, and a stubble field in the
/// beard region (lips excluded). No MakeHuman asset or code is involved;
/// the MH texture only supplies the base albedo underneath.
/// Strengths are 0..1 and independently switchable, so renders can prove the
/// layer exists by toggling it.
/// </summary>
public sealed record DetailParams(double Pores, double Tone, double Freckles, double Stubble, double Warmth, int Seed)
{
    public static readonly DetailParams Off = new(0, 0, 0, 0, 0, 0);
}

public static class SkinDetail
{
    public static (double R, double G, double B) Apply(
        (double R, double G, double B) rgb, (double X, double Y, double Z) p, HeadFrame f, DetailParams d)
    {
        if (d.Equals(DetailParams.Off)) return rgb;
        // Only touch the head/neck skin band; the borrowed texture covers the
        // whole body and detail noise on the torso would just be dirt.
        if (p.Y < f.Chin.Y - 0.30) return rgb;
        double r = rgb.R, g = rgb.G, b = rgb.B;

        // Low-frequency tone unevenness + warmth.
        if (d.Tone > 0)
        {
            double low = Noise.Fbm3(p.X * 5.0, p.Y * 5.0, p.Z * 5.0, d.Seed + 3);
            double m = 1.0 + (low - 0.5) * 0.16 * d.Tone;
            r *= m; g *= m; b *= m;
            double warm = (low - 0.5) * d.Warmth;
            r *= 1.0 + 0.05 * warm; b *= 1.0 - 0.04 * warm;
        }

        // Pore grain: fine fbm, kept subtle so it reads as skin texture, not sand.
        if (d.Pores > 0)
        {
            double grain = Noise.Fbm3(p.X * 150.0, p.Y * 150.0, p.Z * 150.0, d.Seed + 7, 2);
            double m = 1.0 + (grain - 0.5) * 0.11 * d.Pores;
            r *= m; g *= m; b *= m;
        }

        // Freckles: spot field clustered around the nose bridge and cheek apples.
        if (d.Freckles > 0)
        {
            var bridge = ((f.EyeL.X + f.EyeR.X) / 2, f.EyeY - 0.10, f.NoseTip.Z - 0.16);
            double mask = Gauss(p, bridge, 0.34);
            mask = Math.Max(mask, Gauss(p, (f.Centre.X - 0.44, f.EyeY - 0.30, f.Centre.Z + 0.40), 0.30));
            mask = Math.Max(mask, Gauss(p, (f.Centre.X + 0.44, f.EyeY - 0.30, f.Centre.Z + 0.40), 0.30));
            if (mask > 0.03)
            {
                double s = Noise.Value3(p.X * 58.0, p.Y * 58.0, p.Z * 58.0, d.Seed + 21);
                double spot = Smooth01((s - 0.77) / 0.09) * mask * d.Freckles * 0.85;
                // Freckle tint: warm brown, stronger in red than blue.
                r = Mix(r, r * 0.62, spot); g = Mix(g, g * 0.45, spot); b = Mix(b, b * 0.34, spot);
            }
        }

        // Stubble: speckle field in the beard region, lips cut out, density
        // fading upward from the jaw.
        if (d.Stubble > 0)
        {
            double top = f.NoseTip.Y - 0.12;
            if (p.Y < top && p.Y > f.Chin.Y - 0.05 && p.Z > f.Centre.Z + 0.05)
            {
                double dx = (p.X - f.Mouth.X) / 0.30, dy = (p.Y - f.Mouth.Y) / 0.15;
                double lip = dx * dx + dy * dy;
                if (lip > 1.0)
                {
                    double grad = Math.Clamp((top - p.Y) / 0.85, 0.25, 1.0);
                    double n = Noise.Value3(p.X * 240.0, p.Y * 240.0, p.Z * 240.0, d.Seed + 33);
                    double dark = Smooth01((n - 0.50) / 0.20) * grad * d.Stubble;
                    r = Mix(r, 0.055, dark * 0.62); g = Mix(g, 0.048, dark * 0.62); b = Mix(b, 0.045, dark * 0.62);
                }
            }
        }
        return (r, g, b);
    }

    private static double Gauss((double X, double Y, double Z) p, (double X, double Y, double Z) c, double sigma)
    {
        double dx = p.X - c.X, dy = p.Y - c.Y, dz = p.Z - c.Z;
        return Math.Exp(-(dx * dx + dy * dy + dz * dz) / (2 * sigma * sigma));
    }

    private static double Smooth01(double t)
    {
        t = Math.Clamp(t, 0, 1);
        return t * t * (3 - 2 * t);
    }

    private static double Mix(double a, double b, double t) => a + (b - a) * Math.Clamp(t, 0, 1);
}
