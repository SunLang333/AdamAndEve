using System.IO.Compression;
using AdamAndEve.Rendering;

namespace AdamAndEve.Tests;

/// <summary>
/// Enough of a PNG reader to hold the encoder honest: it walks the
/// chunks, verifies every CRC, inflates the IDAT and undoes all five
/// row filters. Checking only the signature and dimensions would miss
/// exactly the bugs a hand-written encoder is likely to have, such as a
/// Paeth predictor that's subtly wrong on the first row.
/// </summary>
internal static class PngDecoder
{
    public static RgbaImage Decode(byte[] bytes)
    {
        var signature = new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 };
        if (!bytes.Take(8).SequenceEqual(signature))
            throw new InvalidDataException("bad PNG signature");

        int width = 0, height = 0, bitDepth = 0, colourType = 0;
        var compressed = new MemoryStream();
        var offset = 8;
        var sawEnd = false;

        while (offset + 12 <= bytes.Length)
        {
            var length = (int)BigEndian(bytes, offset);
            var type = System.Text.Encoding.ASCII.GetString(bytes, offset + 4, 4);
            var data = bytes.AsSpan(offset + 8, length).ToArray();
            var expectedCrc = BigEndian(bytes, offset + 8 + length);
            var actualCrc = Crc32(bytes.AsSpan(offset + 4, 4 + length).ToArray());
            if (expectedCrc != actualCrc)
                throw new InvalidDataException($"CRC mismatch in {type}");

            switch (type)
            {
                case "IHDR":
                    width = (int)BigEndian(data, 0);
                    height = (int)BigEndian(data, 4);
                    bitDepth = data[8];
                    colourType = data[9];
                    if (data[12] != 0) throw new InvalidDataException("interlaced PNG");
                    break;
                case "IDAT":
                    compressed.Write(data, 0, data.Length);
                    break;
                case "IEND":
                    sawEnd = true;
                    break;
            }
            offset += 12 + length;
        }

        if (!sawEnd) throw new InvalidDataException("no IEND chunk");
        if (bitDepth != 8 || colourType != 6)
            throw new InvalidDataException($"expected 8-bit RGBA, got depth {bitDepth} type {colourType}");

        compressed.Position = 0;
        using var zlib = new ZLibStream(compressed, CompressionMode.Decompress);
        using var raw = new MemoryStream();
        zlib.CopyTo(raw);
        var filtered = raw.ToArray();

        var stride = width * 4;
        if (filtered.Length != (stride + 1) * height)
            throw new InvalidDataException(
                $"inflated {filtered.Length} bytes, expected {(stride + 1) * height}");

        var pixels = new byte[stride * height];
        for (var y = 0; y < height; y++)
        {
            var filter = filtered[y * (stride + 1)];
            var source = y * (stride + 1) + 1;
            var target = y * stride;
            for (var i = 0; i < stride; i++)
            {
                var left = i >= 4 ? pixels[target + i - 4] : 0;
                var up = y > 0 ? pixels[target - stride + i] : 0;
                var upLeft = y > 0 && i >= 4 ? pixels[target - stride + i - 4] : 0;
                var predictor = filter switch
                {
                    0 => 0,
                    1 => left,
                    2 => up,
                    3 => (left + up) / 2,
                    4 => Paeth(left, up, upLeft),
                    _ => throw new InvalidDataException($"unknown filter {filter}"),
                };
                pixels[target + i] = (byte)(filtered[source + i] + predictor);
            }
        }
        return new RgbaImage(width, height, pixels);
    }

    private static int Paeth(int a, int b, int c)
    {
        var p = a + b - c;
        var pa = Math.Abs(p - a);
        var pb = Math.Abs(p - b);
        var pc = Math.Abs(p - c);
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }

    private static uint BigEndian(byte[] bytes, int offset) =>
        ((uint)bytes[offset] << 24) | ((uint)bytes[offset + 1] << 16) |
        ((uint)bytes[offset + 2] << 8) | bytes[offset + 3];

    private static uint Crc32(byte[] data)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var b in data)
        {
            crc ^= b;
            for (var k = 0; k < 8; k++)
                crc = (crc & 1) != 0 ? 0xEDB88320u ^ (crc >> 1) : crc >> 1;
        }
        return crc ^ 0xFFFFFFFFu;
    }
}
