namespace AdamAndEve.Rendering;

/// <summary>
/// An 8-bit RGBA image, row 0 at the top, straight (non-premultiplied)
/// alpha. This is the one image type the whole application layer trades
/// in: the renderer produces it, the contact sheet composes it, and the
/// PNG encoder writes it.
/// </summary>
public sealed class RgbaImage
{
    public int Width { get; }
    public int Height { get; }

    /// <summary>RGBA bytes, four per pixel, row-major from the top.</summary>
    public byte[] Pixels { get; }

    public RgbaImage(int width, int height)
    {
        if (width <= 0 || height <= 0)
            throw new ArgumentOutOfRangeException(nameof(width), "image dimensions must be positive");
        Width = width;
        Height = height;
        Pixels = new byte[checked(width * height * 4)];
    }

    public RgbaImage(int width, int height, byte[] pixels)
    {
        if (pixels.Length != width * height * 4)
            throw new ArgumentException("pixel buffer does not match the dimensions", nameof(pixels));
        Width = width;
        Height = height;
        Pixels = pixels;
    }

    public void Fill(byte r, byte g, byte b, byte a = 255)
    {
        for (var i = 0; i < Pixels.Length; i += 4)
        {
            Pixels[i] = r;
            Pixels[i + 1] = g;
            Pixels[i + 2] = b;
            Pixels[i + 3] = a;
        }
    }

    public (byte R, byte G, byte B, byte A) GetPixel(int x, int y)
    {
        var i = (y * Width + x) * 4;
        return (Pixels[i], Pixels[i + 1], Pixels[i + 2], Pixels[i + 3]);
    }

    public void SetPixel(int x, int y, byte r, byte g, byte b, byte a = 255)
    {
        if ((uint)x >= (uint)Width || (uint)y >= (uint)Height) return;
        var i = (y * Width + x) * 4;
        Pixels[i] = r;
        Pixels[i + 1] = g;
        Pixels[i + 2] = b;
        Pixels[i + 3] = a;
    }

    /// <summary>Alpha-composite <paramref name="source"/> over this image
    /// with its top-left corner at (<paramref name="dx"/>, <paramref name="dy"/>).
    /// Anything falling outside is clipped.</summary>
    public void Draw(RgbaImage source, int dx, int dy)
    {
        for (var y = 0; y < source.Height; y++)
        {
            var ty = dy + y;
            if ((uint)ty >= (uint)Height) continue;
            for (var x = 0; x < source.Width; x++)
            {
                var tx = dx + x;
                if ((uint)tx >= (uint)Width) continue;
                var si = (y * source.Width + x) * 4;
                var di = (ty * Width + tx) * 4;
                var a = source.Pixels[si + 3];
                if (a == 0) continue;
                if (a == 255)
                {
                    Pixels[di] = source.Pixels[si];
                    Pixels[di + 1] = source.Pixels[si + 1];
                    Pixels[di + 2] = source.Pixels[si + 2];
                    Pixels[di + 3] = 255;
                    continue;
                }
                var sa = a / 255.0;
                var da = Pixels[di + 3] / 255.0;
                var outA = sa + da * (1 - sa);
                for (var c = 0; c < 3; c++)
                {
                    var v = outA <= 0 ? 0
                        : (source.Pixels[si + c] * sa + Pixels[di + c] * da * (1 - sa)) / outA;
                    Pixels[di + c] = (byte)Math.Clamp(Math.Round(v), 0, 255);
                }
                Pixels[di + 3] = (byte)Math.Clamp(Math.Round(outA * 255), 0, 255);
            }
        }
    }

    /// <summary>Fill a rectangle, clipped to the image.</summary>
    public void FillRect(int x, int y, int width, int height, byte r, byte g, byte b, byte a = 255)
    {
        var x0 = Math.Max(x, 0);
        var y0 = Math.Max(y, 0);
        var x1 = Math.Min(x + width, Width);
        var y1 = Math.Min(y + height, Height);
        for (var ty = y0; ty < y1; ty++)
        for (var tx = x0; tx < x1; tx++)
            SetPixel(tx, ty, r, g, b, a);
    }

    public void SavePng(string path) => PngEncoder.Save(this, path);
}
