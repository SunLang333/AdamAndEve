namespace MhSpike;

/// <summary>
/// Round-9 diagnostic 4: does Adam9's EyeHeight raise frame.EyeY
/// enough to push the ScalpMask thresholds off the hairline?
/// Prints frame numbers for Adam9 variants. Run with "diag9d".
/// </summary>
public static class Diag9d
{
    public static void Run(string root, string assets)
    {
        TargetLib.Root = assets;
        var mesh = MhMesh.LoadObj(Path.Combine(assets, "mesh", "base.obj"));
        void Probe(string tag, CharSpec spec)
        {
            var pos = OurParams.BuildPositions(mesh, spec);
            var f = HeadFrame.Compute(mesh, pos);
            Console.WriteLine($"  {tag}: EyeY {f.EyeY:F3}  CentreY {f.Centre.Y:F3}  Radius {f.Radius:F3}  scalp floor (EyeY+0.16) {f.EyeY + 0.16:F3}  face cutoff (EyeY+0.52) {f.EyeY + 0.52:F3}");
        }
        Probe("Adam (old)", OurParams.Adam());
        Probe("Eve9", OurParams.Eve9());
        var a9 = OurParams.Adam9();
        Probe("Adam9 current (EyeHeight 0.30)", a9);
        var noH = OurParams.Adam9(); noH.Named["EyeHeight"] = 0.0;
        Probe("Adam9 EyeHeight 0", noH);
        var h15 = OurParams.Adam9(); h15.Named["EyeHeight"] = 0.15;
        Probe("Adam9 EyeHeight 0.15", h15);
        Console.WriteLine("diag9d done");
    }
}
