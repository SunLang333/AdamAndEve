using AdamAndEve.Rendering;

namespace MhSpike;

/// <summary>
/// Round 9, task 3 — procedural repaint of the MH eye texture.
///
/// Round 6's verdict on the eyes was "fit solved; texture is the
/// ceiling": the shipped 1024² texture paints a flat iris (fibres are
/// a low-contrast smudge at ball scale), an oversized hard black
/// pupil disc, no limbal ring, and a hard pink caruncle wedge that
/// rotates into view at three-quarter angles. This painter keeps the
/// original texture's LAYOUT — the two eyeball discs and the dark
/// corner disc are detected from the original by the same saturation
/// classifier EyeFit uses, and the new discs are painted at exactly
/// those centres/radii — so EyeFit's measurement and UV remap land
/// unchanged, and everything else is new paint at 2048²:
///
///   sclera  — warm off-white with low-frequency mottling and faint
///             random-walk veins (no photographic wedge anywhere);
///   iris    — radial fibre strokes (~1,100 per iris, per-stroke
///             value/hue jitter, light flecks), a zigzag collarette
///             ring, darker crypt wedges, a dark limbal ring at the
///             outer edge, and a warm inner zone around the pupil;
///   pupil   — Ø 0.32 of the iris (anatomical mid-light size, vs the
///             original's hard disc), near-black with a soft edge
///             and a dark pigment-ruff fringe.
/// </summary>
public static class IrisPaint
{
    public sealed record Palette(
        (double R, double G, double B) Inner,
        (double R, double G, double B) Mid,
        (double R, double G, double B) Outer,
        (double R, double G, double B) Limbal);

    public static readonly Palette Green = new(
        (0.52, 0.58, 0.27), (0.145, 0.44, 0.20), (0.075, 0.30, 0.135), (0.045, 0.15, 0.085));
    public static readonly Palette Brown = new(
        (0.50, 0.29, 0.115), (0.295, 0.155, 0.070), (0.185, 0.092, 0.042), (0.095, 0.048, 0.024));

    private sealed class Disc { public double Cx, Cy, R; }

    public static PngTexture Paint(string srcEyePng, string outPng, Palette pal, int seed, int outSize = 2048)
    {
        if (File.Exists(outPng)) return PngTexture.Load(outPng);
        var src = PngTexture.Load(srcEyePng);
        int sw = src.Width, sh = src.Height;
        double scale = (double)outSize / sw;

        // ---- detect the layout from the original ----
        // Iris blobs: saturated texels (EyeFit's classifier), coarse scan.
        int step = 3;
        var pts = new List<(int X, int Y)>();
        for (int y = 0; y < sh; y += step)
        for (int x = 0; x < sw; x += step)
        {
            var s = src.SampleRaw((x + 0.5) / sw, 1.0 - (y + 0.5) / sh);
            double mx = Math.Max(s.R, Math.Max(s.G, s.B)), mn = Math.Min(s.R, Math.Min(s.G, s.B));
            if (mx > 0.05 && (mx - mn) / mx > 0.30) pts.Add((x, y));
        }
        // Cluster by proximity (two eyeballs, well separated).
        List<List<(int X, int Y)>> Cluster(List<(int X, int Y)> points)
        {
            var clusters = new List<List<(int X, int Y)>>();
            var usedC = new bool[points.Count];
            for (int i = 0; i < points.Count; i++)
            {
                if (usedC[i]) continue;
                var blob = new List<(int X, int Y)>();
                var q = new Queue<int>(); q.Enqueue(i); usedC[i] = true;
                while (q.Count > 0)
                {
                    int cur = q.Dequeue(); blob.Add(points[cur]);
                    for (int j = 0; j < points.Count; j++)
                    {
                        if (usedC[j]) continue;
                        int dx = points[j].X - points[cur].X, dy = points[j].Y - points[cur].Y;
                        if (dx * dx + dy * dy < 30 * 30) { usedC[j] = true; q.Enqueue(j); }
                    }
                }
                clusters.Add(blob);
            }
            return clusters;
        }
        var discs = new List<Disc>();
        foreach (var blob in Cluster(pts))
        {
            if (blob.Count < 200) continue;
            double cx = blob.Average(p => (double)p.X), cy = blob.Average(p => (double)p.Y);
            double area = blob.Count * step * step;
            discs.Add(new Disc { Cx = cx * scale, Cy = cy * scale, R = Math.Sqrt(area / Math.PI) * scale });
        }
        // Dark corner disc: near-black clusters are the two pupils
        // (inside the irises) plus the corner disc — keep only a
        // cluster whose centre is far from every iris centre.
        var dark = new List<(int X, int Y)>();
        for (int y = 0; y < sh; y += step)
        for (int x = 0; x < sw; x += step)
        {
            var s = src.SampleRaw((x + 0.5) / sw, 1.0 - (y + 0.5) / sh);
            if (Math.Max(s.R, Math.Max(s.G, s.B)) < 0.04) dark.Add((x, y));
        }
        Disc? darkDisc = null;
        foreach (var blob in Cluster(dark))
        {
            if (blob.Count < 100) continue;
            double cx = blob.Average(p => (double)p.X), cy = blob.Average(p => (double)p.Y);
            bool nearIris = discs.Any(d =>
            {
                double dx = d.Cx / scale - cx, dy = d.Cy / scale - cy;
                return Math.Sqrt(dx * dx + dy * dy) < d.R / scale * 1.3;
            });
            if (!nearIris)
                darkDisc = new Disc { Cx = cx * scale, Cy = cy * scale, R = Math.Sqrt(blob.Count * step * step / Math.PI) * scale };
        }
        Console.WriteLine($"  iris paint: {discs.Count} iris discs detected" +
            (discs.Count > 0 ? $" (R {string.Join(", ", discs.Select(d => (d.R / scale).ToString("F0")))} px @1024)" : "") +
            (darkDisc is not null ? $", dark disc R {darkDisc.R / scale:F0} px" : ", no dark disc"));

        // ---- paint ----
        int S = outSize;
        var px = new float[S * S * 3];
        var rng = new Noise.Rng(seed);
        // Background: mean of the original's corners.
        (double R, double G, double B) bg = (0, 0, 0);
        int bn = 0;
        foreach (var (ux, uy) in new[] { (0.03, 0.03), (0.97, 0.03), (0.03, 0.97), (0.97, 0.97), (0.5, 0.03), (0.5, 0.97) })
        {
            var s = src.SampleRaw(ux, uy);
            bg = (bg.R + s.R, bg.G + s.G, bg.B + s.B); bn++;
        }
        bg = (bg.R / bn, bg.G / bn, bg.B / bn);
        for (int i = 0; i < S * S; i++) { px[i * 3] = (float)bg.R; px[i * 3 + 1] = (float)bg.G; px[i * 3 + 2] = (float)bg.B; }

        void Stamp(double x, double y, double rad, (double R, double G, double B) c, double alpha)
        {
            int x0 = Math.Max(0, (int)(x - rad - 1)), x1 = Math.Min(S - 1, (int)(x + rad + 1));
            int y0 = Math.Max(0, (int)(y - rad - 1)), y1 = Math.Min(S - 1, (int)(y + rad + 1));
            for (int yy = y0; yy <= y1; yy++)
            for (int xx = x0; xx <= x1; xx++)
            {
                double d = Math.Sqrt((xx - x) * (xx - x) + (yy - y) * (yy - y));
                double a = alpha * Math.Clamp(rad + 0.5 - d, 0, 1);
                if (a <= 0) continue;
                int i = (yy * S + xx) * 3;
                px[i] = (float)(px[i] * (1 - a) + c.R * a);
                px[i + 1] = (float)(px[i + 1] * (1 - a) + c.G * a);
                px[i + 2] = (float)(px[i + 2] * (1 - a) + c.B * a);
            }
        }
        void FillDisc(double cx, double cy, double r, Func<double, double, (double R, double G, double B)> shade)
        {
            int x0 = Math.Max(0, (int)(cx - r)), x1 = Math.Min(S - 1, (int)(cx + r));
            int y0 = Math.Max(0, (int)(cy - r)), y1 = Math.Min(S - 1, (int)(cy + r));
            for (int yy = y0; yy <= y1; yy++)
            for (int xx = x0; xx <= x1; xx++)
            {
                double dx = xx - cx, dy = yy - cy;
                double d = Math.Sqrt(dx * dx + dy * dy);
                if (d > r) continue;
                var c = shade(d / r, Math.Atan2(dy, dx));
                int i = (yy * S + xx) * 3;
                px[i] = (float)c.R; px[i + 1] = (float)c.G; px[i + 2] = (float)c.B;
            }
        }

        foreach (var disc in discs)
        {
            double R = disc.R;
            double Rs = R * 1.92; // sclera disc radius in the original layout
            // Sclera: warm off-white, low-frequency mottle, soft edge.
            FillDisc(disc.Cx, disc.Cy, Rs, (t, th) =>
            {
                double m = 0.97 + 0.05 * Noise.Fbm3(Math.Cos(th) * 2.2 + disc.Cx * 0.01 + t * 3.0, Math.Sin(th) * 2.2 + t * 2.0, 0.0, seed);
                double edge = t > 0.86 ? 1.0 - 0.10 * (t - 0.86) / 0.14 : 1.0;
                double k = m * edge;
                return (0.935 * k, 0.905 * k, 0.865 * k);
            });
            // Veins: faint random walks in from the sclera edge.
            for (int vn = 0; vn < 26; vn++)
            {
                double th = rng.Unit() * Math.PI * 2;
                double r = Rs * rng.Range(0.80, 0.97);
                double x = disc.Cx + Math.Cos(th) * r, y = disc.Cy + Math.Sin(th) * r;
                var vc = (0.72, 0.44, 0.41);
                int steps = (int)rng.Range(14, 42);
                for (int s2 = 0; s2 < steps; s2++)
                {
                    Stamp(x, y, rng.Range(0.8, 1.7) * scale, vc, 0.16);
                    double inward = Math.Atan2(disc.Cy - y, disc.Cx - x) + rng.Gauss(0.35);
                    double len = rng.Range(2.5, 5.0) * scale;
                    x += Math.Cos(inward) * len; y += Math.Sin(inward) * len;
                    double dd = Math.Sqrt((x - disc.Cx) * (x - disc.Cx) + (y - disc.Cy) * (y - disc.Cy));
                    if (dd < R * 1.06) break;
                }
            }
            // Iris base: radial zones.
            FillDisc(disc.Cx, disc.Cy, R, (t, th) =>
            {
                (double R, double G, double B) c =
                    t < 0.34 ? pal.Inner :
                    t < 0.62 ? Mix(pal.Inner, pal.Mid, (t - 0.34) / 0.28) :
                    t < 0.90 ? Mix(pal.Mid, pal.Outer, (t - 0.62) / 0.28) :
                               Mix(pal.Outer, pal.Limbal, 0.8 * Math.Min(1, (t - 0.90) / 0.10));
                double grain = 0.94 + 0.12 * Noise.Fbm3(th * 3.0 + disc.Cx, t * 9.0, 0.0, seed + 4);
                return (c.R * grain, c.G * grain, c.B * grain);
            });
            // Crypts: darker radial wedges in the mid zone.
            for (int cn = 0; cn < 40; cn++)
            {
                double th0 = rng.Unit() * Math.PI * 2;
                double wdt = rng.Range(0.008, 0.030);
                for (double t = 0.50; t < 0.88; t += 0.03)
                {
                    double th = th0 + rng.Gauss(0.004);
                    double x = disc.Cx + Math.Cos(th) * t * R, y = disc.Cy + Math.Sin(th) * t * R;
                    Stamp(x, y, wdt * R * 0.5, Mul(pal.Mid, 0.72), 0.35);
                }
            }
            // Fibres: radial strokes with per-stroke jitter.
            for (int fn = 0; fn < 1150; fn++)
            {
                double th = rng.Unit() * Math.PI * 2;
                double t0 = rng.Range(0.26, 0.55), t1 = Math.Min(0.995, t0 + rng.Range(0.18, 0.55));
                double vmul = rng.Range(0.60, 1.45);
                bool fleck = rng.Unit() < 0.12;
                var baseC = t0 < 0.45 ? pal.Inner : pal.Mid;
                var c = fleck ? Mix(baseC, (0.92, 0.85, 0.60), 0.45) : baseC;
                c = Mul(c, vmul);
                double width = rng.Range(0.9, 2.6) * scale;
                int steps = 7;
                double thCur = th;
                for (int s2 = 0; s2 <= steps; s2++)
                {
                    double t = t0 + (t1 - t0) * s2 / steps;
                    thCur += rng.Gauss(0.0035);
                    double x = disc.Cx + Math.Cos(thCur) * t * R, y = disc.Cy + Math.Sin(thCur) * t * R;
                    Stamp(x, y, width, c, 0.42);
                }
            }
            // Collarette: zigzag dark ring at t ≈ 0.44.
            for (int an = 0; an < 340; an++)
            {
                double th = an / 340.0 * Math.PI * 2;
                double t = 0.44 + 0.035 * Math.Sin(th * 34 + Noise.Fbm3(th * 2.0, disc.Cy * 0.01, 0.0, seed + 9) * 6.0);
                double x = disc.Cx + Math.Cos(th) * t * R, y = disc.Cy + Math.Sin(th) * t * R;
                Stamp(x, y, 1.5 * scale, Mul(pal.Mid, 0.55), 0.55);
            }
            // Pupil: near-black, soft edge, pigment ruff.
            double Rp = R * 0.32;
            FillDisc(disc.Cx, disc.Cy, Rp * 1.10, (t, th) =>
            {
                double tt = t * 1.10; // 0..1.10 across the stamped disc
                if (tt <= 0.94) return (0.012, 0.010, 0.010);
                double k = (tt - 0.94) / 0.16;
                var ruff = (0.085, 0.042, 0.026);
                var inner = (0.012, 0.010, 0.010);
                return Mix(inner, ruff, Math.Min(1, k));
            });
        }
        if (darkDisc is not null)
            FillDisc(darkDisc.Cx, darkDisc.Cy, darkDisc.R, (t, th) => (0.012, 0.012, 0.012));

        var img = new RgbaImage(S, S);
        for (int i = 0; i < S * S; i++)
            img.SetPixel(i % S, i / S,
                (byte)Math.Clamp(px[i * 3] * 255, 0, 255),
                (byte)Math.Clamp(px[i * 3 + 1] * 255, 0, 255),
                (byte)Math.Clamp(px[i * 3 + 2] * 255, 0, 255));
        Directory.CreateDirectory(Path.GetDirectoryName(outPng)!);
        img.SavePng(outPng);
        Console.WriteLine($"  iris paint: wrote {outPng} ({S}x{S})");
        return PngTexture.Load(outPng);
    }

    private static (double R, double G, double B) Mix((double R, double G, double B) a, (double R, double G, double B) b, double t) =>
        (a.R + (b.R - a.R) * t, a.G + (b.G - a.G) * t, a.B + (b.B - a.B) * t);
    private static (double R, double G, double B) Mul((double R, double G, double B) a, double s) =>
        (Math.Min(1, a.R * s), Math.Min(1, a.G * s), Math.Min(1, a.B * s));
}
