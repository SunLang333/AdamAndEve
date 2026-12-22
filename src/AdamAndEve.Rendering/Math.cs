namespace AdamAndEve.Rendering;

/// <summary>
/// Double-precision 3-vector for the renderer. The core hands over
/// float32 buffers, but camera and lighting maths run in double because
/// the camera sits about a metre from a head measured in millimetre
/// features, and float32 screen-space edge functions start to show
/// jitter on long thin triangles at supersampled resolutions.
/// </summary>
internal readonly record struct V3(double X, double Y, double Z)
{
    public static V3 Zero => new(0, 0, 0);
    public static V3 operator +(V3 a, V3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    public static V3 operator -(V3 a, V3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    public static V3 operator -(V3 a) => new(-a.X, -a.Y, -a.Z);
    public static V3 operator *(V3 a, double s) => new(a.X * s, a.Y * s, a.Z * s);
    public static V3 operator *(double s, V3 a) => a * s;
    public static V3 operator /(V3 a, double s) => new(a.X / s, a.Y / s, a.Z / s);

    public double Length => Math.Sqrt(X * X + Y * Y + Z * Z);
    public double LengthSquared => X * X + Y * Y + Z * Z;

    public V3 Normalised
    {
        get
        {
            var l = Length;
            return l < 1e-12 ? new V3(0, 0, 1) : this / l;
        }
    }

    public static double Dot(V3 a, V3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

    public static V3 Cross(V3 a, V3 b) => new(
        a.Y * b.Z - a.Z * b.Y,
        a.Z * b.X - a.X * b.Z,
        a.X * b.Y - a.Y * b.X);

    public static V3 Lerp(V3 a, V3 b, double t) => a + (b - a) * t;
}

/// <summary>Linear-light RGB. All shading happens in linear light; sRGB
/// only appears at the texture input and the PNG output.</summary>
internal readonly record struct Rgb(double R, double G, double B)
{
    public static Rgb Black => new(0, 0, 0);
    public static Rgb White => new(1, 1, 1);
    public static Rgb operator +(Rgb a, Rgb b) => new(a.R + b.R, a.G + b.G, a.B + b.B);
    public static Rgb operator *(Rgb a, Rgb b) => new(a.R * b.R, a.G * b.G, a.B * b.B);
    public static Rgb operator *(Rgb a, double s) => new(a.R * s, a.G * s, a.B * s);
    public static Rgb operator *(double s, Rgb a) => a * s;

    public static Rgb Lerp(Rgb a, Rgb b, double t) => new(
        a.R + (b.R - a.R) * t,
        a.G + (b.G - a.G) * t,
        a.B + (b.B - a.B) * t);

    public static Rgb FromSrgb(double r, double g, double b) => new(
        Colour.SrgbToLinear(r), Colour.SrgbToLinear(g), Colour.SrgbToLinear(b));
}

internal static class Colour
{
    public static double SrgbToLinear(double c)
    {
        c = Math.Clamp(c, 0.0, 1.0);
        return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
    }

    public static double LinearToSrgb(double c)
    {
        c = Math.Clamp(c, 0.0, 1.0);
        return c <= 0.0031308 ? c * 12.92 : 1.055 * Math.Pow(c, 1.0 / 2.4) - 0.055;
    }

    /// <summary>Byte to linear, through a table because texture
    /// preparation touches every texel.</summary>
    public static readonly float[] ByteToLinear = BuildByteTable();

    private static float[] BuildByteTable()
    {
        var table = new float[256];
        for (var i = 0; i < 256; i++) table[i] = (float)SrgbToLinear(i / 255.0);
        return table;
    }

    /// <summary>
    /// Highlight rolloff. Everything at or below the knee passes through
    /// untouched, so skin tones stay exactly the colour the generator
    /// chose; only specular highlights and the rim get compressed
    /// instead of clipping to flat white. A full filmic curve would
    /// look more "photographic" but it would also misreport the albedo,
    /// which is the opposite of what these renders are for.
    /// </summary>
    public static double SoftClip(double c)
    {
        const double knee = 0.82;
        if (c <= knee) return Math.Max(c, 0.0);
        return knee + (1.0 - knee) * Math.Tanh((c - knee) / (1.0 - knee));
    }

    public static byte ToByte(double linear)
    {
        var s = LinearToSrgb(SoftClip(linear));
        return (byte)Math.Clamp(Math.Round(s * 255.0), 0, 255);
    }
}
