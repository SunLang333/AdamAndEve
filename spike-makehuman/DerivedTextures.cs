using AdamAndEve.Rendering;

namespace MhSpike;

/// <summary>
/// Round 3 textures we derive ourselves:
///
/// 1. A tangent-space normal map for the skin, DERIVED from the CC0 diffuse.
///    Why derived and not shipped: the MakeHuman 1.2.0 release package
///    contains no skin normal map at all — the bundled skin .mhmat files
///    literally set `shaderConfig normal False` (bump True, but no bump
///    file ships for skins either; normal maps in the package exist only
///    for clothes/hair assets). So the "wire in the release normal maps"
///    step has nothing to wire for skin. What we do instead: height =
///    high-pass of the diffuse luminance (box-blur subtraction, so painted
///    low-frequency shading doesn't become false relief), Sobel gradient,
///    tangent-space normal. Pores, lip grain and nostril rims become real
///    relief; broad shading stays in the diffuse where it belongs.
///    The output file is named *_normal_derived.png and lives in renders3/,
///    NOT in the CC0 asset tree — it is our product, not an MH asset.
///
/// 2. A procedural hair-card texture: vertical strand streaks (alpha +
///    brightness variation), generated with our Noise kit. No external
///    asset. v runs root(0) → tip(1) along the card.
/// </summary>
public static class DerivedTextures
{
    public static PngTexture NormalFromDiffuse(PngTexture diffuse, string outPng, double strength = 2.2)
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
        var blur = BoxBlur(lum, W, H, 4);
        var height = new double[W * H];
        for (int i = 0; i < lum.Length; i++) height[i] = lum[i] - blur[i];
        // Soften the heightfield itself: iteration 1 fed raw pixel noise
        // (diffuse grain + freckle edges at 2048²) straight into the Sobel,
        // and at strength 1.15 the cheeks read as hammered leather. A
        // radius-2 blur keeps pore-scale relief and drops the harshness.
        height = BoxBlur(height, W, H, 2);

        var img = new RgbaImage(W, H);
        for (int j = 0; j < H; j++)
        for (int i = 0; i < W; i++)
        {
            double gx = Sobel(height, W, H, i, j, true);
            double gy = Sobel(height, W, H, i, j, false);
            // Tangent-space normal, OpenGL convention. Image rows run
            // downward = −v, so the bitangent component flips sign vs the
            // row gradient: n = normalize(−dh/du·s, +dh/drow·s, 1).
            double nx = -gx * strength, ny = gy * strength, nz = 1.0;
            double l = Math.Sqrt(nx * nx + ny * ny + nz * nz);
            int p = (j * W + i) * 4;
            img.Pixels[p] = (byte)Math.Clamp((nx / l * 0.5 + 0.5) * 255, 0, 255);
            img.Pixels[p + 1] = (byte)Math.Clamp((ny / l * 0.5 + 0.5) * 255, 0, 255);
            img.Pixels[p + 2] = (byte)Math.Clamp((nz / l * 0.5 + 0.5) * 255, 0, 255);
            img.Pixels[p + 3] = 255;
        }
        img.SavePng(outPng);
        Console.WriteLine($"  derived normal map {W}x{H} -> {outPng}");
        return PngTexture.Load(outPng);
    }

    private static double Sobel(double[] h, int W, int H, int x, int y, bool xDir)
    {
        double At(int xx, int yy) => h[Math.Clamp(yy, 0, H - 1) * W + Math.Clamp(xx, 0, W - 1)];
        if (xDir)
            return (At(x + 1, y - 1) + 2 * At(x + 1, y) + At(x + 1, y + 1))
                 - (At(x - 1, y - 1) + 2 * At(x - 1, y) + At(x - 1, y + 1));
        return (At(x - 1, y + 1) + 2 * At(x, y + 1) + At(x + 1, y + 1))
             - (At(x - 1, y - 1) + 2 * At(x, y - 1) + At(x + 1, y - 1));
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

    /// <summary>Procedural hair-card texture, 256×256. RGB = brightness
    /// streaks (multiplies the hair colour), A = strand alpha.</summary>
    public static PngTexture HairCardTexture(string outPng)
    {
        if (File.Exists(outPng)) return PngTexture.Load(outPng);
        const int W = 256, H = 256;
        var img = new RgbaImage(W, H);
        for (int j = 0; j < H; j++)
        {
            double v = 1.0 - j / (double)(H - 1); // v: 0 root → 1 tip (sampling flips rows)
            double tipFade = 1.0 - Smooth01((v - 0.82) / 0.18) * 0.55;
            double rootFade = 0.75 + 0.25 * Smooth01(v / 0.10);
            for (int i = 0; i < W; i++)
            {
                double u = i / (double)(W - 1);
                double wob = Math.Sin(v * 9.0 + u * 40.0) * 0.004;
                double s1 = Noise.Value3((u + wob) * 46.0, 3.7, 8.1, 991);
                double s2 = Noise.Value3((u + wob) * 13.0, 17.3, 4.2, 517);
                double streak = 0.30 + 0.85 * Math.Pow(s1, 1.6) * (0.55 + 0.45 * s2);
                double alpha = Math.Clamp(streak, 0, 1) * tipFade * rootFade;
                double bright = Math.Min(1.02, 0.72 + 0.5 * s1 * s2 + 0.18 * s2);
                int p = (j * W + i) * 4;
                img.Pixels[p] = img.Pixels[p + 1] = img.Pixels[p + 2] = (byte)Math.Clamp(bright * 255, 0, 255);
                img.Pixels[p + 3] = (byte)Math.Clamp(alpha * 255, 0, 255);
            }
        }
        img.SavePng(outPng);
        Console.WriteLine($"  procedural hair-card texture -> {outPng}");
        return PngTexture.Load(outPng);
    }

    private static double Smooth01(double t)
    {
        t = Math.Clamp(t, 0, 1);
        return t * t * (3 - 2 * t);
    }
}
