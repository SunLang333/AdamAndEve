using System.IO.Compression;

namespace MhSpike;

/// <summary>
/// Minimal PNG decoder written for this spike (the main project only encodes
/// PNGs). Supports the subset the MakeHuman textures use: 8-bit (and 16-bit,
/// truncated to the high byte), colour types 0/2/3/4/6, non-interlaced.
/// Pixels are stored as float RGBA in sRGB space; sampling converts to linear.
/// </summary>
public sealed class PngTexture
{
    public int Width { get; }
    public int Height { get; }
    private readonly float[] _px; // RGBA, sRGB 0..1, row 0 = top of image

    private PngTexture(int w, int h, float[] px) { Width = w; Height = h; _px = px; }

    public static PngTexture Load(string path)
    {
        var data = File.ReadAllBytes(path);
        if (data.Length < 8 || data[0] != 0x89 || data[1] != (byte)'P')
            throw new InvalidDataException($"not a PNG: {path}");
        int pos = 8, width = 0, height = 0, bitDepth = 0, colourType = 0, interlace = 0;
        var palette = new List<byte>();
        var trns = new List<byte>();
        using var idat = new MemoryStream();
        while (pos + 8 <= data.Length)
        {
            int len = ReadBE32(data, pos);
            string type = System.Text.Encoding.ASCII.GetString(data, pos + 4, 4);
            var chunk = new ReadOnlySpan<byte>(data, pos + 8, len);
            switch (type)
            {
                case "IHDR":
                    width = ReadBE32(data, pos + 8); height = ReadBE32(data, pos + 12);
                    bitDepth = data[pos + 16]; colourType = data[pos + 17]; interlace = data[pos + 20];
                    break;
                case "PLTE": palette.AddRange(chunk.ToArray()); break;
                case "tRNS": trns.AddRange(chunk.ToArray()); break;
                case "IDAT": idat.Write(chunk); break;
                case "IEND": pos = data.Length; break;
            }
            pos += 12 + len;
        }
        if (interlace != 0) throw new NotSupportedException("interlaced PNG not supported");
        if (bitDepth != 8 && bitDepth != 16) throw new NotSupportedException($"bit depth {bitDepth}");
        int channels = colourType switch { 0 => 1, 2 => 3, 3 => 1, 4 => 2, 6 => 4, _ => throw new NotSupportedException($"colour type {colourType}") };
        int bytesPerSample = bitDepth / 8;
        int bpp = channels * bytesPerSample; // bytes per pixel (for filtering)
        int rowBytes = width * bpp;
        idat.Position = 0;
        using var zlib = new ZLibStream(idat, CompressionMode.Decompress);
        using var rawMs = new MemoryStream();
        zlib.CopyTo(rawMs);
        var raw = rawMs.ToArray();
        var img = new byte[height * rowBytes];
        int src = 0;
        for (int y = 0; y < height; y++)
        {
            int filter = raw[src++];
            int rowOff = y * rowBytes;
            int prevOff = rowOff - rowBytes;
            for (int x = 0; x < rowBytes; x++)
            {
                int a = x >= bpp ? img[rowOff + x - bpp] : 0;
                int b = y > 0 ? img[prevOff + x] : 0;
                int c = (x >= bpp && y > 0) ? img[prevOff + x - bpp] : 0;
                int v = raw[src++];
                img[rowOff + x] = filter switch
                {
                    0 => (byte)v,
                    1 => (byte)(v + a),
                    2 => (byte)(v + b),
                    3 => (byte)(v + (a + b) / 2),
                    4 => (byte)(v + Paeth(a, b, c)),
                    _ => throw new InvalidDataException($"filter {filter}"),
                };
            }
        }
        var px = new float[width * height * 4];
        for (int i = 0; i < width * height; i++)
        {
            int s = i * bpp;
            float r, g, b, a = 1f;
            if (colourType == 3)
            {
                int idx = Sample(img, s, bytesPerSample);
                r = palette[idx * 3] / 255f; g = palette[idx * 3 + 1] / 255f; b = palette[idx * 3 + 2] / 255f;
                if (idx < trns.Count) a = trns[idx] / 255f;
            }
            else if (colourType == 0)
            {
                r = g = b = Sample(img, s, bytesPerSample) / 255f;
            }
            else if (colourType == 4)
            {
                r = g = b = Sample(img, s, bytesPerSample) / 255f;
                a = Sample(img, s + bytesPerSample, bytesPerSample) / 255f;
            }
            else
            {
                r = Sample(img, s, bytesPerSample) / 255f;
                g = Sample(img, s + bytesPerSample, bytesPerSample) / 255f;
                b = Sample(img, s + 2 * bytesPerSample, bytesPerSample) / 255f;
                if (colourType == 6) a = Sample(img, s + 3 * bytesPerSample, bytesPerSample) / 255f;
            }
            px[i * 4] = r; px[i * 4 + 1] = g; px[i * 4 + 2] = b; px[i * 4 + 3] = a;
        }
        return new PngTexture(width, height, px);
    }

    private static int Sample(byte[] img, int off, int bytesPerSample) =>
        bytesPerSample == 2 ? img[off] : img[off]; // 16-bit: keep high byte

    private static int Paeth(int a, int b, int c)
    {
        int p = a + b - c, pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }

    private static int ReadBE32(byte[] d, int o) => (d[o] << 24) | (d[o + 1] << 16) | (d[o + 2] << 8) | d[o + 3];

    /// <summary>Bilinear sample; v follows the OBJ convention (0 at the bottom), so it is flipped here.</summary>
    public (double R, double G, double B, double A) SampleLinear(double u, double v)
    {
        double x = (u - Math.Floor(u)) * Width - 0.5;
        double y = (1.0 - (v - Math.Floor(v))) * Height - 0.5;
        int x0 = (int)Math.Floor(x), y0 = (int)Math.Floor(y);
        double fx = x - x0, fy = y - y0;
        double r = 0, g = 0, b = 0, a = 0;
        for (int dy = 0; dy <= 1; dy++)
        for (int dx = 0; dx <= 1; dx++)
        {
            int xx = Math.Clamp(x0 + dx, 0, Width - 1), yy = Math.Clamp(y0 + dy, 0, Height - 1);
            double w = (dx == 0 ? 1 - fx : fx) * (dy == 0 ? 1 - fy : fy);
            int i = (yy * Width + xx) * 4;
            r += SrgbToLinear(_px[i]) * w; g += SrgbToLinear(_px[i + 1]) * w;
            b += SrgbToLinear(_px[i + 2]) * w; a += _px[i + 3] * w;
        }
        return (r, g, b, a);
    }

    /// <summary>Bilinear sample WITHOUT the sRGB→linear conversion — for data
    /// textures (tangent-space normal maps, alpha masks) whose stored values
    /// are already the data. Same v-flip convention as SampleLinear.</summary>
    public (double R, double G, double B, double A) SampleRaw(double u, double v)
    {
        double x = (u - Math.Floor(u)) * Width - 0.5;
        double y = (1.0 - (v - Math.Floor(v))) * Height - 0.5;
        int x0 = (int)Math.Floor(x), y0 = (int)Math.Floor(y);
        double fx = x - x0, fy = y - y0;
        double r = 0, g = 0, b = 0, a = 0;
        for (int dy = 0; dy <= 1; dy++)
        for (int dx = 0; dx <= 1; dx++)
        {
            int xx = Math.Clamp(x0 + dx, 0, Width - 1), yy = Math.Clamp(y0 + dy, 0, Height - 1);
            double w = (dx == 0 ? 1 - fx : fx) * (dy == 0 ? 1 - fy : fy);
            int i = (yy * Width + xx) * 4;
            r += _px[i] * w; g += _px[i + 1] * w; b += _px[i + 2] * w; a += _px[i + 3] * w;
        }
        return (r, g, b, a);
    }

    public static double SrgbToLinear(double c) => c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
}
