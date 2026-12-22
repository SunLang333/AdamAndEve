namespace MhSpike;

/// <summary>
/// Round 5, task 1: REAL subsurface scattering by pre-integrated skin
/// shading (Penner 2010), replacing round 4's empirical wrap+travelled
/// tint. The physics input is the measured human-skin diffusion profile
/// in the six-Gaussian parameterisation of d'Eon &amp; Luebke (2007),
/// which is a fit to Donner &amp; Jensen's measured profile:
///
///   R(d) = Σ_i w_i · G(v_i, d),   G(v, d) = exp(−d²/(2v)) / (2πv),
///   v = [0.0064, 0.0484, 0.187, 0.567, 1.99, 7.72] mm²,
///   w per channel (R,G,B):
///     (0.233, 0.455, 0.649) (0.100, 0.336, 0.344) (0.118, 0.198, 0.000)
///     (0.113, 0.007, 0.007) (0.358, 0.004, 0.000) (0.078, 0.000, 0.000)
///   each channel's weights sum to ≈1 (unit-energy profile).
///
/// The LUT pre-integrates this profile over a sphere. For an exit point
/// P whose normal makes angle θ with the light, on a sphere of radius r
/// (mm), entry points Q are parameterised by the centre angle ψ between
/// P and Q and the azimuth φ around the P axis. The chord distance is
/// d = 2r·sin(ψ/2) and, by the spherical law of cosines,
/// N_Q·L = cosθ·cosψ + sinθ·sinψ·cosφ, whose positive part integrates
/// over φ in closed form. So
///   D_c(θ, r) = ∫ R_c(2r sin(ψ/2)) · Φ(θ, ψ) · r² sinψ dψ,
///   Φ = ∫₀^2π max(0, cosθcosψ + sinθsinψcosφ) dφ.
/// The ψ quadrature is log-spaced (the profile's support is ~0.01–8 mm
/// of chord while r spans 1.5–100 mm; a uniform surface sampling of the
/// sphere — the first attempt — puts essentially zero samples inside
/// the profile at large r and is numerically useless, which the raw
/// D(0, Rmax) ≈ 0.0006 for green in that build demonstrated).
///
/// This is exactly the convolution Penner's method tabulates: light
/// entering around the terminator and re-emerging past it produces the
/// softened, red-shifted terminator band — it comes out of the
/// integral, not out of a hand-tuned wrap constant. Each channel is
/// normalised by D_c(0, r_max) so a flat, fully lit surface returns
/// exactly the albedo (profile colour emerges only through curvature
/// and grazing angles, as it should).
///
/// Coupling to task 2 (one parameter set, not two skins): the profile
/// WIDTH per channel is driven by the diffusion lengths δ_c(fm, fh)
/// computed in SkinOptics from the same melanin/haemoglobin fields as
/// the albedo. The renderer scales the geometric radius per channel,
/// r_eff,c = r_geom / (δ_c,local / δ_c,mean), because the wrap extent
/// depends on the dimensionless ratio δ/r. Bloodier skin → shorter δ in
/// G/B → larger r_eff → less wrap in those channels → the red band
/// narrows exactly where anatomy says it should.
/// </summary>
public sealed class SkinProfile
{
    public static readonly double[] Var = { 0.0064, 0.0484, 0.187, 0.567, 1.99, 7.72 };
    public static readonly double[,] W =
    {
        { 0.233, 0.100, 0.118, 0.113, 0.358, 0.078 }, // R
        { 0.455, 0.336, 0.198, 0.007, 0.004, 0.000 }, // G
        { 0.649, 0.344, 0.000, 0.007, 0.000, 0.000 }, // B
    };

    /// <summary>Diffusion profile R_c(d), d in mm, per unit area.</summary>
    public static double Profile(int c, double d)
    {
        double d2 = d * d, sum = 0;
        for (int i = 0; i < 6; i++)
        {
            double w = W[c, i];
            if (w <= 0) continue;
            double v = Var[i];
            sum += w * Math.Exp(-d2 / (2 * v)) / (2 * Math.PI * v);
        }
        return sum;
    }

    // ---- LUT ----
    public const int NTheta = 192;
    public const int NR = 48;
    public const double RMin = 1.5, RMax = 100.0;
    private readonly float[,,] _lut = new float[3, NTheta, NR]; // [channel, theta, r]

    /// <summary>∫₀^2π max(0, A + B·cosφ) dφ in closed form.</summary>
    private static double PhiIntegral(double A, double B)
    {
        double bAbs = Math.Abs(B);
        if (bAbs < 1e-12) return A > 0 ? 2 * Math.PI * A : 0.0;
        if (A >= bAbs) return 2 * Math.PI * A;
        if (A <= -bAbs) return 0.0;
        double phi0 = Math.Acos(Math.Clamp(-A / bAbs, -1, 1));
        return 2 * (A * phi0 + bAbs * Math.Sin(phi0));
    }

    public static SkinProfile Build()
    {
        var prof = new SkinProfile();
        // Log-spaced centre-angle grid ψ ∈ [2e-4, π].
        const int NPsi = 220;
        var psi = new double[NPsi];
        for (int i = 0; i < NPsi; i++)
            psi[i] = 2e-4 * Math.Pow(Math.PI / 2e-4, i / (double)(NPsi - 1));

        for (int ri = 0; ri < NR; ri++)
        {
            double r = RMin * Math.Pow(RMax / RMin, ri / (double)(NR - 1));
            // Profile values depend on ψ only through the chord d.
            var profAt = new double[NPsi, 3];
            for (int pi = 0; pi < NPsi; pi++)
            {
                double d = 2 * r * Math.Sin(psi[pi] / 2);
                for (int c = 0; c < 3; c++) profAt[pi, c] = Profile(c, d);
            }
            for (int ti = 0; ti < NTheta; ti++)
            {
                double theta = ti / (double)(NTheta - 1) * Math.PI;
                double ct = Math.Cos(theta), st = Math.Sin(theta);
                var acc = new double[3];
                for (int pi = 0; pi < NPsi - 1; pi++)
                {
                    double dPsi = psi[pi + 1] - psi[pi];
                    for (int half = 0; half < 2; half++)
                    {
                        int k = pi + half;
                        double ps = psi[k];
                        double phi = PhiIntegral(ct * Math.Cos(ps), st * Math.Sin(ps));
                        if (phi <= 0) continue;
                        double wgt = 0.5 * phi * r * r * Math.Sin(ps) * dPsi;
                        for (int c = 0; c < 3; c++) acc[c] += profAt[k, c] * wgt;
                    }
                }
                for (int c = 0; c < 3; c++) prof._lut[c, ti, ri] = (float)acc[c];
            }
        }
        // Normalise per channel by D_c(0, Rmax) so flat fully-lit = 1.
        for (int c = 0; c < 3; c++)
        {
            double norm = prof._lut[c, 0, NR - 1];
            Console.WriteLine($"  SSS LUT channel {c}: raw D(0, Rmax) = {norm:F4} (normaliser, expect ~0.85-1.0)");
            for (int ti = 0; ti < NTheta; ti++)
            for (int ri = 0; ri < NR; ri++)
                prof._lut[c, ti, ri] = (float)(prof._lut[c, ti, ri] / norm);
        }
        // Sanity readout for NOTES: terminator softness at a cheek radius.
        int rIdx = (int)((Math.Log(12.0 / RMin) / Math.Log(RMax / RMin)) * (NR - 1));
        string Row(double deg)
        {
            int ti = (int)(deg / 180.0 * (NTheta - 1));
            return $"θ={deg,5:F0}°  R={prof._lut[0, ti, rIdx]:F3} G={prof._lut[1, ti, rIdx]:F3} B={prof._lut[2, ti, rIdx]:F3}";
        }
        Console.WriteLine($"  SSS LUT at r=12mm: {Row(60)} | {Row(90)} | {Row(110)} | {Row(130)}");
        Console.WriteLine($"  SSS LUT at r=12mm: {Row(75)} | {Row(100)} | {Row(120)}");
        return prof;
    }

    /// <summary>Bilinear sample: ndlRaw = N·L (unclamped); radii are the
    /// per-channel effective radii of curvature (mm).</summary>
    public (double R, double G, double B) Sample(double ndlRaw, double radiusMmR, double radiusMmG, double radiusMmB)
    {
        double theta = Math.Acos(Math.Clamp(ndlRaw, -1.0, 1.0));
        return (SampleC(0, theta, radiusMmR), SampleC(1, theta, radiusMmG), SampleC(2, theta, radiusMmB));
    }

    private double SampleC(int c, double theta, double radiusMm)
    {
        double ft = Math.Clamp(theta / Math.PI, 0, 1) * (NTheta - 1);
        double fr = Math.Clamp(Math.Log(Math.Max(radiusMm, RMin) / RMin) / Math.Log(RMax / RMin), 0, 1) * (NR - 1);
        int t0 = (int)Math.Floor(ft), r0 = (int)Math.Floor(fr);
        int t1 = Math.Min(t0 + 1, NTheta - 1), r1 = Math.Min(r0 + 1, NR - 1);
        double at = ft - t0, ar = fr - r0;
        double v00 = _lut[c, t0, r0], v10 = _lut[c, t1, r0], v01 = _lut[c, t0, r1], v11 = _lut[c, t1, r1];
        return (v00 * (1 - at) + v10 * at) * (1 - ar) + (v01 * (1 - at) + v11 * at) * ar;
    }
}
