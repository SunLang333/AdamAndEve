using System.IO.Compression;

namespace AdamAndEve.Rendering;

/// <summary>
/// A PNG encoder written against the BCL alone, because the project
/// takes no external packages. It writes 8-bit RGBA (colour type 6),
/// picks a filter per row by the usual minimum-sum-of-absolute-
/// differences heuristic, and compresses with
/// <see cref="ZLibStream"/>, which already frames the zlib header and
/// Adler-32 trailer that PNG's IDAT expects.
/// </summary>
public static class PngEncoder
{
    private static readonly byte[] Signature = { 137, 80, 78, 71, 13, 10, 26, 10 };

    public static void Save(RgbaImage image, string path)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (directory is not null) Directory.CreateDirectory(directory);
        File.WriteAllBytes(path, Encode(image));
    }

    public static byte[] Encode(RgbaImage image)
    {
        using var output = new MemoryStream();
        output.Write(Signature, 0, Signature.Length);

        var ihdr = new byte[13];
        WriteBigEndian(ihdr, 0, (uint)image.Width);
        WriteBigEndian(ihdr, 4, (uint)image.Height);
        ihdr[8] = 8;   // bit depth
        ihdr[9] = 6;   // colour type: truecolour with alpha
        ihdr[10] = 0;  // compression: deflate
        ihdr[11] = 0;  // filter method: adaptive
        ihdr[12] = 0;  // no interlace
        WriteChunk(output, "IHDR", ihdr);

        // Declare sRGB rendering intent (perceptual) so viewers do not
        // guess. The renderer encodes genuine sRGB, so this is a fact
        // about the pixels rather than a hint.
        WriteChunk(output, "sRGB", new byte[] { 0 });
        WriteChunk(output, "gAMA", BigEndian(45455));

        WriteChunk(output, "IDAT", Compress(Filter(image)));
        WriteChunk(output, "IEND", Array.Empty<byte>());
        return output.ToArray();
    }

    private static byte[] Compress(byte[] raw)
    {
        using var sink = new MemoryStream();
        using (var zlib = new ZLibStream(sink, CompressionLevel.Optimal, leaveOpen: true))
            zlib.Write(raw, 0, raw.Length);
        return sink.ToArray();
    }

    /// <summary>
    /// Filter each row with whichever of the five PNG filters leaves the
    /// smallest residuals. Portraits are mostly smooth gradients, where
    /// Paeth and Up win by a lot; the heuristic costs one pass and
    /// roughly halves the file.
    /// </summary>
    private static byte[] Filter(RgbaImage image)
    {
        var stride = image.Width * 4;
        var raw = new byte[(stride + 1) * image.Height];
        var candidate = new byte[stride];

        for (var y = 0; y < image.Height; y++)
        {
            var rowStart = y * stride;
            var priorStart = rowStart - stride;
            var bestType = 0;
            var bestScore = long.MaxValue;
            byte[]? best = null;

            for (var type = 0; type < 5; type++)
            {
                // The first row has no row above it, so Up, Average and
                // Paeth degenerate; Sub is the only useful alternative.
                if (y == 0 && type > 1) break;
                long score = 0;
                for (var i = 0; i < stride; i++)
                {
                    var value = image.Pixels[rowStart + i];
                    var left = i >= 4 ? image.Pixels[rowStart + i - 4] : 0;
                    var up = y > 0 ? image.Pixels[priorStart + i] : 0;
                    var upLeft = y > 0 && i >= 4 ? image.Pixels[priorStart + i - 4] : 0;
                    var predictor = type switch
                    {
                        0 => 0,
                        1 => left,
                        2 => up,
                        3 => (left + up) / 2,
                        _ => Paeth(left, up, upLeft),
                    };
                    var filtered = (byte)(value - predictor);
                    candidate[i] = filtered;
                    // Treat the byte as signed: residuals near 256 are
                    // really small negative numbers, and deflate sees
                    // them that way too.
                    score += Math.Abs((int)(sbyte)filtered);
                }
                if (score < bestScore)
                {
                    bestScore = score;
                    bestType = type;
                    best = (byte[])candidate.Clone();
                }
            }

            var target = y * (stride + 1);
            raw[target] = (byte)bestType;
            Buffer.BlockCopy(best!, 0, raw, target + 1, stride);
        }
        return raw;
    }

    private static int Paeth(int a, int b, int c)
    {
        var p = a + b - c;
        var pa = Math.Abs(p - a);
        var pb = Math.Abs(p - b);
        var pc = Math.Abs(p - c);
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }

    private static void WriteChunk(Stream output, string type, byte[] data)
    {
        var typeBytes = System.Text.Encoding.ASCII.GetBytes(type);
        output.Write(BigEndian((uint)data.Length), 0, 4);
        output.Write(typeBytes, 0, 4);
        output.Write(data, 0, data.Length);
        var crc = Crc32(typeBytes, data);
        output.Write(BigEndian(crc), 0, 4);
    }

    private static byte[] BigEndian(uint value)
    {
        var bytes = new byte[4];
        WriteBigEndian(bytes, 0, value);
        return bytes;
    }

    private static void WriteBigEndian(byte[] buffer, int offset, uint value)
    {
        buffer[offset] = (byte)(value >> 24);
        buffer[offset + 1] = (byte)(value >> 16);
        buffer[offset + 2] = (byte)(value >> 8);
        buffer[offset + 3] = (byte)value;
    }

    private static readonly uint[] CrcTable = BuildCrcTable();

    private static uint[] BuildCrcTable()
    {
        var table = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            var c = n;
            for (var k = 0; k < 8; k++)
                c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            table[n] = c;
        }
        return table;
    }

    private static uint Crc32(params byte[][] parts)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var part in parts)
        foreach (var b in part)
            crc = CrcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);
        return crc ^ 0xFFFFFFFFu;
    }
}
