using AdamAndEve.Rendering;

namespace MhSpike;

/// <summary>
/// Round 5, task 2: skin parameter maps COMPUTED from a two-layer skin
/// optics model — not reverse-engineered from the diffuse (round 4's
/// admitted heuristic). The chain is:
///
///   parameter fields fm(x), fh(x)   melanin / haemoglobin volume
///                                   fractions, from facial-region priors
///                                   + procedural noise fields in 3D
///                                   surface space (baked through the UV
///                                   atlas by triangle rasterisation, so
///                                   the fields live on the surface, not
///                                   in stretched UV space)
///   per-texel optics                Kubelka–Munk two-flux model of an
///                                   epidermis layer (melanin absorption,
///                                   d_e = 0.08 mm) over a semi-infinite
///                                   dermis (haemoglobin absorption),
///                                   evaluated at three representative
///                                   wavelengths (650 / 540 / 460 nm)
///   outputs                         albedo, roughness (sebum model),
///                                   per-channel diffusion-length ratio
///                                   δ_c(fm,fh)/δ_c(mean) — the SAME
///                                   optical parameters that drive the
///                                   round-5 SSS profile width in
///                                   SkinProfile / Renderer5.
///
/// Optical constants (representative literature values, stated here so
/// the numbers in NOTES can be checked):
///   melanin absorption per unit volume fraction (Jacques 2013):
///     μa,mel(λ) = 6.6e11 · λ^-3.33 cm^-1, λ in nm
///       → 650 nm: 11.5, 540 nm: 52.8, 460 nm: 89.7 mm^-1
///   whole-blood absorption (Prahl's table, Hct 45 %, oxygenated):
///     650 nm: 0.35, 540 nm: 26.0, 460 nm: 12.0 mm^-1
///   dermal baseline absorption: 0.02 / 0.03 / 0.05 mm^-1
///   reduced scattering: epidermis 2.5·(540/λ)^1.0,
///                       dermis    1.8·(540/λ)^1.5  mm^-1
///     (ranges as reported by Donner &amp; Jensen 2005 / Jacques 2013)
///   Kubelka–Munk mapping: K = 2·μa, S = μs′.
/// </summary>
public static class SkinOptics
{
    // Representative wavelengths for the R / G / B channels (nm).
    public static readonly double[] Lambda = { 650.0, 540.0, 460.0 };

    // Per-channel optical constants, index 0=R(650), 1=G(540), 2=B(460).
    public static readonly double[] MuMel = { 11.5, 52.8, 89.7 };    // mm^-1 per unit melanin fraction
    public static readonly double[] MuBlood = { 0.35, 26.0, 12.0 };  // mm^-1 whole blood
    public static readonly double[] MuDermBase = { 0.02, 0.03, 0.05 };
    public static readonly double[] MusEpi = { 2.08, 2.50, 2.93 };
    public static readonly double[] MusDerm = { 1.36, 1.80, 2.29 };
    public const double EpiThicknessMm = 0.08;

    /// <summary>Kubelka–Munk reflectance of a finite layer (K, S, d).</summary>
    private static (double R, double T) KmLayer(double muA, double muS, double d)
    {
        double K = 2.0 * muA, S = Math.Max(muS, 1e-6);
        double a = 1.0 + K / S;
        double b = Math.Sqrt(Math.Max(a * a - 1.0, 0.0));
        double bSd = b * S * d;
        double sinh = Math.Sinh(bSd), cosh = Math.Cosh(bSd);
        double den = a * sinh + b * cosh;
        return (sinh / den, b / den);
    }

    /// <summary>Kubelka–Munk reflectance of a semi-infinite layer.</summary>
    private static double KmSemiInfinite(double muA, double muS)
    {
        double K = 2.0 * muA, S = Math.Max(muS, 1e-6);
        double a = 1.0 + K / S;
        double b = Math.Sqrt(Math.Max(a * a - 1.0, 0.0));
        return a - b;
    }

    /// <summary>Two-layer skin reflectance at channel c for volume
    /// fractions fm (melanin) and fh (blood): epidermis of thickness
    /// EpiThicknessMm over a semi-infinite dermis, combined with the
    /// standard adding formula R = R1 + T1²·R2 / (1 − R1·R2).</summary>
    public static double Reflectance(int c, double fm, double fh)
    {
        double muE = fm * MuMel[c];
        var (rE, tE) = KmLayer(muE, MusEpi[c], EpiThicknessMm);
        double muD = fh * MuBlood[c] + (1.0 - fh) * MuDermBase[c];
        double rD = KmSemiInfinite(muD, MusDerm[c]);
        return rE + tE * tE * rD / (1.0 - rE * rD);
    }

    /// <summary>Diffusion length δ_c = 1/μeff, μeff = sqrt(3·μa·(μa+μs′)),
    /// with total absorption = dermal (blood-driven) + epidermal melanin
    /// (light crosses the epidermis on the way in and out, so melanin
    /// genuinely shortens the profile — this is why dark skin shows less
    /// SSS redness) and dermal reduced scattering.</summary>
    public static double DiffusionLength(int c, double fm, double fh)
    {
        double muA = fh * MuBlood[c] + (1.0 - fh) * MuDermBase[c] + fm * MuMel[c];
        double muS = MusDerm[c];
        double muEff = Math.Sqrt(3.0 * muA * (muA + muS));
        return 1.0 / muEff;
    }

    // ---------- parameter fields in 3D surface space ----------

    /// <summary>Melanin volume fraction field. Base 0.05 (light skin),
    /// low-frequency mottling, a sparse high-frequency spot term
    /// (freckle-scale melanin clustering), mild regional priors.</summary>
    public static double MelaninField((double X, double Y, double Z) p, HeadFrame f)
    {
        double mottling = Noise.Fbm3(p.X * 3.0, p.Y * 3.0, p.Z * 3.0, 5101);
        double fm = 0.05 * (0.85 + 0.30 * mottling);
        // Sparse melanin spots (freckle scale, ~2-4 mm): only where the
        // high-frequency field crosses a threshold.
        double spots = Noise.Fbm3(p.X * 13.0, p.Y * 13.0, p.Z * 13.0, 5102, 2);
        if (spots > 0.68) fm += (spots - 0.68) * 0.08;
        // Regional priors: forehead / nose bridge slightly more exposed,
        // periorbital skin slightly less.
        fm *= 1.0 + 0.10 * Gauss(p, (f.Centre.X, f.EyeY + 0.62, f.Centre.Z + 0.42), 0.36);
        fm *= 1.0 - 0.18 * Math.Max(Gauss(p, f.EyeL, 0.26), Gauss(p, f.EyeR, 0.26));
        return Math.Clamp(fm, 0.015, 0.16);
    }

    /// <summary>Haemoglobin (blood) volume fraction field. Base 0.005,
    /// strong priors where anatomy says blood is near the surface:
    /// lips +0.025, cheek blush +0.004, nose tip +0.005 / alae +0.004,
    /// eyelids +0.004, plus low-frequency blotchiness. (Amplitudes were
    /// reined in after the first round-5 bake rendered as sunburn
    /// patches — see NOTES round 5.)</summary>
    public static double HaemoglobinField((double X, double Y, double Z) p, HeadFrame f)
    {
        double blotch = Noise.Fbm3(p.X * 2.2, p.Y * 2.2, p.Z * 2.2, 5201);
        double fh = 0.005 * (0.85 + 0.30 * blotch);
        // Lips: vermilion — dense capillary bed, thin epithelium.
        double dx = (p.X - f.Mouth.X) / 0.30, dy = (p.Y - f.Mouth.Y) / 0.15;
        double lipD = dx * dx + dy * dy;
        if (lipD < 1.6) fh += 0.025 * Math.Exp(-lipD * 1.4);
        // Cheek blush.
        fh += 0.0025 * Math.Max(
            Gauss(p, (f.Centre.X - 0.46, f.EyeY - 0.34, f.Centre.Z + 0.38), 0.38),
            Gauss(p, (f.Centre.X + 0.46, f.EyeY - 0.34, f.Centre.Z + 0.38), 0.38));
        // Nose tip and alae: dense superficial vasculature.
        fh += 0.005 * Gauss(p, f.NoseTip, 0.22);
        fh += 0.004 * Math.Max(
            Gauss(p, (f.Centre.X - 0.17, f.NoseTip.Y - 0.06, f.NoseTip.Z - 0.06), 0.13),
            Gauss(p, (f.Centre.X + 0.17, f.NoseTip.Y - 0.06, f.NoseTip.Z - 0.06), 0.13));
        // Eyelids: thin skin over a vascular bed.
        fh += 0.004 * Math.Max(Gauss(p, f.EyeL, 0.24), Gauss(p, f.EyeR, 0.24));
        // Chin: mildly vascular.
        fh += 0.002 * Gauss(p, (f.Centre.X, f.Chin.Y + 0.10, f.Chin.Z - 0.02), 0.24);
        return Math.Clamp(fh, 0.0015, 0.040);
    }

    private static double Gauss((double X, double Y, double Z) p, (double X, double Y, double Z) c, double sigma)
    {
        double dx = p.X - c.X, dy = p.Y - c.Y, dz = p.Z - c.Z;
        return Math.Exp(-(dx * dx + dy * dy + dz * dz) / (2 * sigma * sigma));
    }

    // ---------- UV-atlas bake ----------

    /// <summary>Result of the optics bake: textures (saved under
    /// renders5/derived/) plus the field means over the face region.</summary>
    public sealed class Baked
    {
        public required PngTexture Albedo;       // computed albedo (sRGB-encoded like the MH diffuse)
        public required PngTexture Roughness;    // computed roughness (raw data)
        public required PngTexture DeltaRatio;   // δ_c(fm,fh)/δ_c(mean) per channel (raw data)
        public required double MeanMelanin;
        public required double MeanHaemoglobin;
    }

    /// <summary>Bake the parameter fields and the optics into atlas
    /// textures. Head-band body triangles are rasterised with the world
    /// position interpolated per texel, so the 3D fields are evaluated on
    /// the surface itself; texels outside the head band keep body-average
    /// defaults. δ ratios need the field means, so the bake runs in two
    /// passes: fields first, means, then per-texel optics.</summary>
    public static Baked Bake(MhMesh mesh, float[] pos, HeadFrame frame, string derivDir, int size = 1024)
    {
        Directory.CreateDirectory(derivDir);
        string albPath = Path.Combine(derivDir, "skin_albedo_computed.png");
        string rghPath = Path.Combine(derivDir, "skin_roughness_computed.png");
        string dltPath = Path.Combine(derivDir, "skin_delta_ratio.png");
        string melPath = Path.Combine(derivDir, "skin_melanin.png");
        string hemPath = Path.Combine(derivDir, "skin_haemoglobin.png");

        var fmArr = new double[size * size];
        var fhArr = new double[size * size];
        var rghArr = new double[size * size];
        var covered = new bool[size * size];
        // Smallest-UV-area-wins: the atlas contains stretched outlier
        // triangles (huge UV footprint, tiny surface) whose interpolated
        // positions belong to a different body part; if one of them is
        // rasterised after the dense face island it paints a straight-
        // edged band of wrong field values across the cheek. The dense
        // (small UV area) mapping is the intended one, so it wins.
        var bestArea = new double[size * size];
        for (int i = 0; i < size * size; i++) { fmArr[i] = 0.05; fhArr[i] = 0.005; rghArr[i] = 0.55; bestArea[i] = double.PositiveInfinity; }

        // Head-band body triangles (same band as the thickness map).
        double yMin = frame.Chin.Y - 0.35;
        var tris = new List<(int A, int B, int C)>();
        for (int q = 0; q < mesh.QuadCount; q++)
        {
            if (mesh.QuadGroups[q] != "body") continue;
            int a = mesh.QuadIndices[q * 4], b = mesh.QuadIndices[q * 4 + 1],
                c = mesh.QuadIndices[q * 4 + 2], d = mesh.QuadIndices[q * 4 + 3];
            double cy = (pos[a * 3 + 1] + pos[b * 3 + 1] + pos[c * 3 + 1] + pos[d * 3 + 1]) / 4;
            if (cy < yMin) continue;
            tris.Add((a, b, c)); tris.Add((a, c, d));
        }

        foreach (var (a, b, c) in tris)
        {
            (double U, double V) ua = (mesh.Uvs[a * 2], mesh.Uvs[a * 2 + 1]);
            (double U, double V) ub = (mesh.Uvs[b * 2], mesh.Uvs[b * 2 + 1]);
            (double U, double V) uc = (mesh.Uvs[c * 2], mesh.Uvs[c * 2 + 1]);
            // UV seam unwrap: the MH atlas wraps (the face strip crosses
            // u≈0/1), so a triangle whose u spans > 0.5 is a seam
            // triangle — shift its low-u vertices by +1 to make it
            // contiguous, and wrap pixel writes modulo size. Without
            // this, seam triangles rasterise across the whole atlas and
            // paint straight garbage bands over the face (round-5 first
            // bake showed exactly that).
            double[] us = { ua.U, ub.U, uc.U };
            double[] vs = { ua.V, ub.V, uc.V };
            if (us.Max() - us.Min() > 0.5)
                for (int k = 0; k < 3; k++) if (us[k] < 0.5) us[k] += 1.0;
            if (vs.Max() - vs.Min() > 0.5)
                for (int k = 0; k < 3; k++) if (vs[k] < 0.5) vs[k] += 1.0;
            // Image space: x = u·size, y = (1−v)·size (PNG row 0 = top, v=1).
            double x0 = us[0] * size, y0 = (1 - vs[0]) * size;
            double x1 = us[1] * size, y1 = (1 - vs[1]) * size;
            double x2 = us[2] * size, y2 = (1 - vs[2]) * size;
            double area = (x1 - x0) * (y2 - y0) - (x2 - x0) * (y1 - y0);
            if (Math.Abs(area) < 1e-9) continue;
            int minX = (int)Math.Floor(Math.Min(x0, Math.Min(x1, x2)));
            int maxX = (int)Math.Ceiling(Math.Max(x0, Math.Max(x1, x2)));
            int minY = (int)Math.Floor(Math.Min(y0, Math.Min(y1, y2)));
            int maxY = (int)Math.Ceiling(Math.Max(y0, Math.Max(y1, y2)));
            var pa = (X: (double)pos[a * 3], Y: (double)pos[a * 3 + 1], Z: (double)pos[a * 3 + 2]);
            var pb = (X: (double)pos[b * 3], Y: (double)pos[b * 3 + 1], Z: (double)pos[b * 3 + 2]);
            var pc = (X: (double)pos[c * 3], Y: (double)pos[c * 3 + 1], Z: (double)pos[c * 3 + 2]);
            for (int y = minY; y <= maxY; y++)
            for (int x = minX; x <= maxX; x++)
            {
                double w0 = ((x1 - x) * (y2 - y) - (x2 - x) * (y1 - y)) / area;
                double w1 = ((x2 - x) * (y0 - y) - (x0 - x) * (y2 - y)) / area;
                double w2 = 1 - w0 - w1;
                if (w0 < 0 || w1 < 0 || w2 < 0) continue;
                var wp = (X: w0 * pa.X + w1 * pb.X + w2 * pc.X,
                          Y: w0 * pa.Y + w1 * pb.Y + w2 * pc.Y,
                          Z: w0 * pa.Z + w1 * pb.Z + w2 * pc.Z);
                int idx = ((y % size + size) % size) * size + ((x % size + size) % size);
                if (Math.Abs(area) >= bestArea[idx]) continue;
                bestArea[idx] = Math.Abs(area);
                double fmT = MelaninField(wp, frame);
                double fhT = HaemoglobinField(wp, frame);
                fmArr[idx] = fmT;
                fhArr[idx] = fhT;
                // Sebum roughness, evaluated here while the world
                // position is available: satin base 0.55 shaped by the
                // round-4 region factor (T-zone oilier, cheeks drier),
                // a fine grain term, and a small hydration term for
                // blood-rich skin. The renderer must NOT apply the
                // region factor a second time to this map.
                double grain = Noise.Fbm3(wp.X * 9.0, wp.Y * 9.0, wp.Z * 9.0, 5301, 2);
                rghArr[idx] = Math.Clamp(
                    0.55 * SkinMaps.RegionRoughness(wp, frame)
                    + (grain - 0.5) * 0.06
                    - (fhT - 0.005) * 1.2, 0.48, 0.80);
                covered[idx] = true;
            }
        }

        double fmMean = 0, fhMean = 0; int nCov = 0;
        for (int i = 0; i < size * size; i++)
            if (covered[i]) { fmMean += fmArr[i]; fhMean += fhArr[i]; nCov++; }
        fmMean /= Math.Max(1, nCov); fhMean /= Math.Max(1, nCov);
        Console.WriteLine($"  optics bake: {nCov} head texels, mean fm={fmMean:F4}, fh={fhMean:F4}");

        var dRef = new double[3];
        for (int c = 0; c < 3; c++) dRef[c] = DiffusionLength(c, fmMean, fhMean);
        Console.WriteLine($"  diffusion lengths at mean params: R={dRef[0]:F2} G={dRef[1]:F2} B={dRef[2]:F2} mm");

        var alb = new RgbaImage(size, size);
        var rgh = new RgbaImage(size, size);
        var dlt = new RgbaImage(size, size);
        var mel = new RgbaImage(size, size);
        var hem = new RgbaImage(size, size);
        for (int i = 0; i < size * size; i++)
        {
            double fm = fmArr[i], fh = fhArr[i];
            int p = i * 4;
            // Albedo: linear reflectance from the KM model, encoded to
            // sRGB before storage because PngTexture.SampleLinear decodes
            // sRGB on sampling — same convention as the MH diffuse.
            for (int c = 0; c < 3; c++)
            {
                double rLin = Math.Clamp(Reflectance(c, fm, fh), 0.0, 1.0);
                alb.Pixels[p + c] = (byte)Math.Clamp(LinearToSrgb(rLin) * 255, 0, 255);
                double ratio = DiffusionLength(c, fm, fh) / dRef[c];
                dlt.Pixels[p + c] = (byte)Math.Clamp(ratio / 2.0 * 255, 0, 255); // ratio stored ×0.5, range 0..2
            }
            alb.Pixels[p + 3] = 255; dlt.Pixels[p + 3] = 255;
            byte rb = (byte)Math.Clamp(rghArr[i] * 255, 0, 255);
            rgh.Pixels[p] = rgh.Pixels[p + 1] = rgh.Pixels[p + 2] = rb; rgh.Pixels[p + 3] = 255;
            byte mb = (byte)Math.Clamp(fm / 0.16 * 255, 0, 255);
            mel.Pixels[p] = mel.Pixels[p + 1] = mel.Pixels[p + 2] = mb; mel.Pixels[p + 3] = 255;
            byte hb = (byte)Math.Clamp(fh / 0.040 * 255, 0, 255);
            hem.Pixels[p] = hem.Pixels[p + 1] = hem.Pixels[p + 2] = hb; hem.Pixels[p + 3] = 255;
        }
        alb.SavePng(albPath); rgh.SavePng(rghPath); dlt.SavePng(dltPath);
        mel.SavePng(melPath); hem.SavePng(hemPath);
        Console.WriteLine($"  optics maps -> {derivDir}");

        return new Baked
        {
            Albedo = PngTexture.Load(albPath),
            Roughness = PngTexture.Load(rghPath),
            DeltaRatio = PngTexture.Load(dltPath),
            MeanMelanin = fmMean,
            MeanHaemoglobin = fhMean,
        };
    }

    private static double LinearToSrgb(double c) =>
        c <= 0.0031308 ? 12.92 * c : 1.055 * Math.Pow(c, 1.0 / 2.4) - 0.055;

    // ---------- curvature (for the pre-integrated SSS LUT) ----------

    /// <summary>Per-vertex local radius of curvature (mm) from the
    /// cotangent Laplace–Beltrami operator on the morphed mesh:
    /// Δp = (1/(2A))·Σ (cotα+cotβ)(p_j − p_i) = −2H·n, so the radius is
    /// r = 1/H = 4A / |Σ (cotα+cotβ)(p_j − p_i)| with A the mixed
    /// (Voronoi) area A ≈ (1/8)·Σ (cotα+cotβ)|p_j − p_i|². Positions are
    /// converted dm → mm first. Result clamped to [1.5, 120] mm and
    /// smoothed over the 1-ring (3 passes, head band only); vertices
    /// outside the head band stay at 120 mm (locally flat).</summary>
    public static float[] CurvatureRadiusMm(MhMesh mesh, float[] pos, HeadFrame frame)
    {
        int n = mesh.VertexCount;
        var p = new double[n * 3];
        for (int i = 0; i < n * 3; i++) p[i] = pos[i] * 100.0; // dm -> mm

        // Edge table: (i,j) -> sum of cotangents of opposite angles.
        var cotSum = new Dictionary<(int, int), double>();
        var edges = new HashSet<(int, int)>();
        void AddTri(int a, int b, int c)
        {
            AddCot(b, c, a); AddCot(a, c, b); AddCot(a, b, c);
            edges.Add((Math.Min(a, b), Math.Max(a, b)));
            edges.Add((Math.Min(b, c), Math.Max(b, c)));
            edges.Add((Math.Min(a, c), Math.Max(a, c)));
        }
        void AddCot(int i, int j, int opp)
        {
            double ux = p[i * 3] - p[opp * 3], uy = p[i * 3 + 1] - p[opp * 3 + 1], uz = p[i * 3 + 2] - p[opp * 3 + 2];
            double vx = p[j * 3] - p[opp * 3], vy = p[j * 3 + 1] - p[opp * 3 + 1], vz = p[j * 3 + 2] - p[opp * 3 + 2];
            double dot = ux * vx + uy * vy + uz * vz;
            double cx = uy * vz - uz * vy, cy = uz * vx - ux * vz, cz = ux * vy - uy * vx;
            double cross = Math.Sqrt(cx * cx + cy * cy + cz * cz);
            double cot = cross < 1e-12 ? 0.0 : Math.Clamp(dot / cross, -10.0, 10.0);
            var key = (Math.Min(i, j), Math.Max(i, j));
            cotSum[key] = cotSum.GetValueOrDefault(key) + cot;
        }
        for (int q = 0; q < mesh.QuadCount; q++)
        {
            if (mesh.QuadGroups[q] != "body") continue;
            int a = mesh.QuadIndices[q * 4], b = mesh.QuadIndices[q * 4 + 1],
                c = mesh.QuadIndices[q * 4 + 2], d = mesh.QuadIndices[q * 4 + 3];
            AddTri(a, b, c); AddTri(a, c, d);
        }

        var adj = new List<int>[n];
        for (int i = 0; i < n; i++) adj[i] = new List<int>();
        foreach (var (i, j) in edges) { adj[i].Add(j); adj[j].Add(i); }

        double yMinMm = (frame.Chin.Y - 0.35) * 100.0;
        var radius = new float[n];
        for (int i = 0; i < n; i++)
        {
            radius[i] = 120f;
            if (p[i * 3 + 1] < yMinMm) continue;
            double sx = 0, sy = 0, sz = 0, area8 = 0;
            foreach (int j in adj[i])
            {
                var key = (Math.Min(i, j), Math.Max(i, j));
                double w = cotSum.GetValueOrDefault(key);
                double dx = p[j * 3] - p[i * 3], dy = p[j * 3 + 1] - p[i * 3 + 1], dz = p[j * 3 + 2] - p[i * 3 + 2];
                sx += w * dx; sy += w * dy; sz += w * dz;
                area8 += w * (dx * dx + dy * dy + dz * dz);
            }
            double area = area8 / 8.0;
            double mag = Math.Sqrt(sx * sx + sy * sy + sz * sz);
            if (area > 1e-9 && mag > 1e-9)
            {
                double r = 4.0 * area / mag;
                radius[i] = (float)Math.Clamp(r, 1.5, 120.0);
            }
        }
        // Smooth over the 1-ring (head band), 3 passes.
        for (int pass = 0; pass < 3; pass++)
        {
            var next = (float[])radius.Clone();
            for (int i = 0; i < n; i++)
            {
                if (p[i * 3 + 1] < yMinMm || adj[i].Count == 0) continue;
                double s = radius[i]; int cnt = 1;
                foreach (int j in adj[i]) { s += radius[j]; cnt++; }
                next[i] = (float)(s / cnt);
            }
            radius = next;
        }
        // Report the face distribution for NOTES.
        var face = new List<double>();
        for (int i = 0; i < n; i++)
        {
            double y = pos[i * 3 + 1];
            if (y > frame.EyeY - 1.15 && y < frame.EyeY + 0.85 && pos[i * 3 + 2] > frame.Centre.Z + 0.1)
                face.Add(radius[i]);
        }
        face.Sort();
        if (face.Count > 0)
            Console.WriteLine($"  curvature radius (face): p10={face[face.Count / 10]:F1} median={face[face.Count / 2]:F1} p90={face[face.Count * 9 / 10]:F1} mm");
        return radius;
    }

    /// <summary>Rasterise a per-vertex scalar field into an atlas image
    /// (for the parameter panel): same head-band triangle set as the
    /// bake, barycentric interpolation, value mapped through `shade`.</summary>
    public static void BakeVertexScalar(MhMesh mesh, float[] pos, HeadFrame frame,
        float[] values, Func<double, (byte R, byte G, byte B)> shade, string outPng, int size = 1024)
    {
        var img = new RgbaImage(size, size);
        for (int i = 0; i < size * size; i++) { img.Pixels[i * 4 + 3] = 255; }
        var bestArea = new double[size * size];
        for (int i = 0; i < size * size; i++) bestArea[i] = double.PositiveInfinity;
        double yMin = frame.Chin.Y - 0.35;
        for (int q = 0; q < mesh.QuadCount; q++)
        {
            if (mesh.QuadGroups[q] != "body") continue;
            int a = mesh.QuadIndices[q * 4], b = mesh.QuadIndices[q * 4 + 1],
                c = mesh.QuadIndices[q * 4 + 2], d = mesh.QuadIndices[q * 4 + 3];
            double cy = (pos[a * 3 + 1] + pos[b * 3 + 1] + pos[c * 3 + 1] + pos[d * 3 + 1]) / 4;
            if (cy < yMin) continue;
            RasterTri(img, mesh, a, b, c, values, shade, size, bestArea);
            RasterTri(img, mesh, a, c, d, values, shade, size, bestArea);
        }
        img.SavePng(outPng);
    }

    private static void RasterTri(RgbaImage img, MhMesh mesh, int a, int b, int c,
        float[] values, Func<double, (byte R, byte G, byte B)> shade, int size, double[] bestArea)
    {
        double[] us = { mesh.Uvs[a * 2], mesh.Uvs[b * 2], mesh.Uvs[c * 2] };
        double[] vs = { mesh.Uvs[a * 2 + 1], mesh.Uvs[b * 2 + 1], mesh.Uvs[c * 2 + 1] };
        if (us.Max() - us.Min() > 0.5)
            for (int k = 0; k < 3; k++) if (us[k] < 0.5) us[k] += 1.0;
        if (vs.Max() - vs.Min() > 0.5)
            for (int k = 0; k < 3; k++) if (vs[k] < 0.5) vs[k] += 1.0;
        double x0 = us[0] * size, y0 = (1 - vs[0]) * size;
        double x1 = us[1] * size, y1 = (1 - vs[1]) * size;
        double x2 = us[2] * size, y2 = (1 - vs[2]) * size;
        double area = (x1 - x0) * (y2 - y0) - (x2 - x0) * (y1 - y0);
        if (Math.Abs(area) < 1e-9) return;
        int minX = (int)Math.Floor(Math.Min(x0, Math.Min(x1, x2)));
        int maxX = (int)Math.Ceiling(Math.Max(x0, Math.Max(x1, x2)));
        int minY = (int)Math.Floor(Math.Min(y0, Math.Min(y1, y2)));
        int maxY = (int)Math.Ceiling(Math.Max(y0, Math.Max(y1, y2)));
        for (int y = minY; y <= maxY; y++)
        for (int x = minX; x <= maxX; x++)
        {
            double w0 = ((x1 - x) * (y2 - y) - (x2 - x) * (y1 - y)) / area;
            double w1 = ((x2 - x) * (y0 - y) - (x0 - x) * (y2 - y)) / area;
            double w2 = 1 - w0 - w1;
            if (w0 < 0 || w1 < 0 || w2 < 0) continue;
            int idx = ((y % size + size) % size) * size + ((x % size + size) % size);
            if (Math.Abs(area) >= bestArea[idx]) continue;
            bestArea[idx] = Math.Abs(area);
            double v = w0 * values[a] + w1 * values[b] + w2 * values[c];
            var (r, g, bl) = shade(v);
            int p = idx * 4;
            img.Pixels[p] = r; img.Pixels[p + 1] = g; img.Pixels[p + 2] = bl;
        }
    }
}
