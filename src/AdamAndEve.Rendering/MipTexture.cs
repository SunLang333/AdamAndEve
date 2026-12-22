using AdamAndEve.Core;

namespace AdamAndEve.Rendering;

/// <summary>
/// A texture prepared for shading: linear light, premultiplied alpha,
/// and a full mip chain.
///
/// Mipmaps earn their keep here even with supersampling. The hair and
/// the skin detail sit near one texel per output pixel across the face,
/// but they compress hard toward the silhouette and in profile, and
/// bilinear alone turns that compression into shimmering speckle that
/// reads as bad geometry. Premultiplying before the box filter keeps
/// the colour of transparent texels from bleeding a dark fringe into
/// cut-out edges such as hair cards or lashes.
/// </summary>
internal sealed class MipTexture
{
    private sealed record Level(int Width, int Height, float[] Rgba);

    private readonly Level[] _levels;

    /// <summary>True when any texel is meaningfully transparent, which
    /// is what turns on alpha cut-out for meshes using this texture.</summary>
    public bool HasAlpha { get; }

    public int Width => _levels[0].Width;
    public int Height => _levels[0].Height;
    public int LevelCount => _levels.Length;

    public MipTexture(TextureData texture, bool albedoIsLinear)
    {
        var width = Math.Max(texture.Width, 1);
        var height = Math.Max(texture.Height, 1);
        var rgba = new float[width * height * 4];
        var hasAlpha = false;
        for (var i = 0; i < width * height; i++)
        {
            var s = i * 4;
            byte r = s < texture.Rgba.Length ? texture.Rgba[s] : (byte)255;
            byte g = s + 1 < texture.Rgba.Length ? texture.Rgba[s + 1] : (byte)255;
            byte b = s + 2 < texture.Rgba.Length ? texture.Rgba[s + 2] : (byte)255;
            byte a = s + 3 < texture.Rgba.Length ? texture.Rgba[s + 3] : (byte)255;
            if (a < 250) hasAlpha = true;
            var alpha = a / 255f;
            rgba[s] = Linear(r, albedoIsLinear) * alpha;
            rgba[s + 1] = Linear(g, albedoIsLinear) * alpha;
            rgba[s + 2] = Linear(b, albedoIsLinear) * alpha;
            rgba[s + 3] = alpha;
        }
        HasAlpha = hasAlpha;

        var levels = new List<Level> { new(width, height, rgba) };
        while (levels[^1].Width > 1 || levels[^1].Height > 1)
            levels.Add(Downsample(levels[^1]));
        _levels = levels.ToArray();
    }

    private static float Linear(byte value, bool alreadyLinear) =>
        alreadyLinear ? value / 255f : Colour.ByteToLinear[value];

    private static Level Downsample(Level source)
    {
        var width = Math.Max(source.Width / 2, 1);
        var height = Math.Max(source.Height / 2, 1);
        var rgba = new float[width * height * 4];
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            // Cover the full footprint even when a dimension is odd, so
            // the last row and column are not quietly dropped.
            var x0 = x * 2;
            var y0 = y * 2;
            var x1 = x == width - 1 ? source.Width : Math.Min(x0 + 2, source.Width);
            var y1 = y == height - 1 ? source.Height : Math.Min(y0 + 2, source.Height);
            var count = (x1 - x0) * (y1 - y0);
            var d = (y * width + x) * 4;
            for (var sy = y0; sy < y1; sy++)
            for (var sx = x0; sx < x1; sx++)
            {
                var s = (sy * source.Width + sx) * 4;
                for (var c = 0; c < 4; c++) rgba[d + c] += source.Rgba[s + c];
            }
            for (var c = 0; c < 4; c++) rgba[d + c] /= count;
        }
        return new Level(width, height, rgba);
    }

    /// <summary>
    /// Trilinear sample. <paramref name="u"/> runs right and
    /// <paramref name="v"/> runs up, so v = 1 is the top row of the
    /// image, matching the core's convention. Coordinates clamp rather
    /// than wrap: the head's UV seam duplicates vertices at u = 0 and
    /// u = 1, and wrapping would let each side of the seam bleed into
    /// the other.
    /// </summary>
    public (Rgb Colour, double Alpha) Sample(double u, double v, double level)
    {
        level = Math.Clamp(level, 0, _levels.Length - 1);
        var lower = (int)Math.Floor(level);
        var upper = Math.Min(lower + 1, _levels.Length - 1);
        var a = SampleLevel(_levels[lower], u, v);
        if (upper == lower) return Unpremultiply(a);
        var b = SampleLevel(_levels[upper], u, v);
        var t = level - lower;
        return Unpremultiply((
            a.R + (b.R - a.R) * t,
            a.G + (b.G - a.G) * t,
            a.B + (b.B - a.B) * t,
            a.A + (b.A - a.A) * t));
    }

    private static (Rgb, double) Unpremultiply((double R, double G, double B, double A) c)
    {
        if (c.A <= 1e-6) return (Rgb.Black, 0.0);
        return (new Rgb(c.R / c.A, c.G / c.A, c.B / c.A), c.A);
    }

    private static (double R, double G, double B, double A) SampleLevel(Level level, double u, double v)
    {
        var x = Math.Clamp(u, 0.0, 1.0) * level.Width - 0.5;
        var y = (1.0 - Math.Clamp(v, 0.0, 1.0)) * level.Height - 0.5;
        var x0 = (int)Math.Floor(x);
        var y0 = (int)Math.Floor(y);
        var fx = x - x0;
        var fy = y - y0;
        var xa = Math.Clamp(x0, 0, level.Width - 1);
        var xb = Math.Clamp(x0 + 1, 0, level.Width - 1);
        var ya = Math.Clamp(y0, 0, level.Height - 1);
        var yb = Math.Clamp(y0 + 1, 0, level.Height - 1);

        Span<double> result = stackalloc double[4];
        Accumulate(level, xa, ya, (1 - fx) * (1 - fy), result);
        Accumulate(level, xb, ya, fx * (1 - fy), result);
        Accumulate(level, xa, yb, (1 - fx) * fy, result);
        Accumulate(level, xb, yb, fx * fy, result);
        return (result[0], result[1], result[2], result[3]);
    }

    private static void Accumulate(Level level, int x, int y, double weight, Span<double> result)
    {
        if (weight == 0) return;
        var i = (y * level.Width + x) * 4;
        for (var c = 0; c < 4; c++) result[c] += level.Rgba[i + c] * weight;
    }
}
