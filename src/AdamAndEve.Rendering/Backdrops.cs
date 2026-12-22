namespace AdamAndEve.Rendering;

/// <summary>
/// The studio paper behind the head.
///
/// A flat fill would be easier and would look like a CAD viewport. What
/// sells a portrait backdrop is a pool of light behind the subject that
/// falls away toward the edges, plus a gentle vertical gradient where
/// the paper curves from wall to floor. The glow sits a little above
/// centre, behind the head rather than behind the neck, so dark hair
/// always has something lighter to silhouette against and the rim
/// light is not doing that job alone.
/// </summary>
internal static class Backdrops
{
    private readonly record struct Paper(Rgb Top, Rgb Bottom, Rgb Glow, double Vignette);

    private static Paper For(Backdrop backdrop) => backdrop switch
    {
        // Mid grey with a cool cast. Skin is warm, so a cool ground
        // separates it without any saturation trickery.
        Backdrop.Studio => new Paper(
            Rgb.FromSrgb(0.145, 0.155, 0.180),
            Rgb.FromSrgb(0.300, 0.310, 0.340),
            Rgb.FromSrgb(0.460, 0.480, 0.520),
            Vignette: 0.42),
        Backdrop.Light => new Paper(
            Rgb.FromSrgb(0.760, 0.770, 0.790),
            Rgb.FromSrgb(0.860, 0.865, 0.880),
            Rgb.FromSrgb(0.940, 0.945, 0.955),
            Vignette: 0.16),
        Backdrop.Dark => new Paper(
            Rgb.FromSrgb(0.045, 0.048, 0.058),
            Rgb.FromSrgb(0.090, 0.095, 0.110),
            Rgb.FromSrgb(0.190, 0.205, 0.235),
            Vignette: 0.55),
        _ => new Paper(Rgb.Black, Rgb.Black, Rgb.Black, 0),
    };

    public static void Paint(HeadRenderer.Frame frame, Backdrop backdrop)
    {
        var paper = For(backdrop);
        var width = frame.Width;
        var height = frame.Height;
        var aspect = (double)width / height;

        Parallel.For(0, height, y =>
        {
            var v = (y + 0.5) / height;
            // The curve of seamless paper: most of the change happens in
            // the lower half, where the wall becomes the floor.
            var gradient = Math.Pow(v, 1.6);
            var baseColour = Rgb.Lerp(paper.Top, paper.Bottom, gradient);
            for (var x = 0; x < width; x++)
            {
                var u = (x + 0.5) / width;
                var dx = (u - 0.5) * aspect;
                var dy = v - 0.40;
                var distance = Math.Sqrt(dx * dx + dy * dy);

                // A broad, soft pool of light. The exponent keeps its
                // centre flat enough that it never reads as a halo drawn
                // around the skull.
                var glow = Math.Exp(-distance * distance / (2 * 0.42 * 0.42));
                var colour = Rgb.Lerp(baseColour, paper.Glow, glow * 0.92);

                var corner = Math.Sqrt(Math.Pow((u - 0.5) * 2, 2) + Math.Pow((v - 0.5) * 2, 2)) / Math.Sqrt(2);
                colour *= 1.0 - paper.Vignette * Math.Pow(corner, 2.6);

                frame.Set(y * width + x, colour, 1.0);
            }
        });
    }
}
