namespace MhSpike;

/// <summary>
/// Round-9 diagnostic 5: which CullStrays rule eats Adam9's fringe
/// in the iteration-2 spec but not in iteration-1's? Replicates
/// BuildChar's hair pipeline (EyeFit -> MouthSurgery -> frame ->
/// SDF -> HairSim) and counts culls per rule for both specs.
/// Run with argument "diag9e".
/// </summary>
public static class Diag9e
{
    public static void Run(string root, string assets)
    {
        TargetLib.Root = assets;
        var mesh = MhMesh.LoadObj(Path.Combine(assets, "mesh", "base.obj"));
        var eyeProxyMesh = MhMesh.LoadObj(Path.Combine(assets, "eyes", "low-poly", "low-poly.obj"));

        void Probe(string tag, CharSpec spec)
        {
            var rawPos = OurParams.BuildPositions(mesh, spec);
            var rawFrame = HeadFrame.Compute(mesh, rawPos);
            string eyePath = Path.Combine(assets, "eyes", "materials", "brown_eye.png");
            var fit = EyeFit.Fit(mesh, rawPos, rawFrame, eyeProxyMesh, eyePath);
            var frame0 = HeadFrame.Compute(mesh, fit.Pos);
            var anchorsPre = FacialExpr.ComputeAnchors(mesh, fit.Pos, frame0);
            var surgery = MouthSurgery.Apply(mesh, fit.Pos, anchorsPre);
            var pos = surgery.Pos;
            var frame = HeadFrame.Compute(mesh, pos);
            var hp = spec.Hair!;
            var sdf = HeadSdf.Build(mesh, pos, frame);
            var sim = HairSim.Simulate(mesh, pos, frame, sdf, hp, 1700, true, GroomSpec.AdamCrop());

            // CullStrays replica with per-rule counters.
            double maxRootDist = 0;
            foreach (var st in sim.Strands)
            {
                double dx = st.Pts[0] - frame.Centre.X, dy = st.Pts[1] - frame.Centre.Y, dz = st.Pts[2] - frame.Centre.Z;
                maxRootDist = Math.Max(maxRootDist, Math.Sqrt(dx * dx + dy * dy + dz * dz));
            }
            int r1 = 0, r2 = 0, r3 = 0, r4 = 0;
            sim.Strands.RemoveAll(st =>
            {
                int cnt = st.Pts.Length / 3;
                for (int k = 1; k < cnt; k++)
                {
                    double x = st.Pts[k * 3], y = st.Pts[k * 3 + 1], z = st.Pts[k * 3 + 2];
                    if (Math.Abs(y - frame.EyeY) < 0.35 && z > frame.Centre.Z + 0.25 && Math.Abs(x - frame.Centre.X) < 0.52) { r1++; return true; }
                    if (Math.Abs(y - frame.EyeY) < 0.55 && z > frame.Centre.Z + 0.30 && Math.Abs(x - frame.Centre.X) < 0.80 && sdf.Sample(x, y, z) < 0.35) { r4++; return true; }
                    if (y > frame.Centre.Y + 0.10 * frame.Radius && sdf.Sample(x, y, z) > 0.50) { r2++; return true; }
                    if (y > frame.Centre.Y)
                    {
                        double dx = x - frame.Centre.X, dy = y - frame.Centre.Y, dz = z - frame.Centre.Z;
                        if (Math.Sqrt(dx * dx + dy * dy + dz * dz) > maxRootDist + 0.32) { r3++; return true; }
                    }
                }
                return false;
            });
            Console.WriteLine($"  {tag}: strands left {sim.Strands.Count}; culls face-zone {r1}, widened-cheek {r4}, crown-floater {r2}, crown-loop {r3}");
        }

        var iter1 = OurParams.Adam9();
        iter1.Named["BrowRidgeOwn"] = 0.85; iter1.Named["BrowShift"] = -0.25;
        iter1.Named["EyeBag"] = 0.15; iter1.Named["EyeHeight"] = 0.0;
        Probe("Adam9 iteration-1 spec", iter1);
        Probe("Adam9 iteration-2 spec", OurParams.Adam9());
        Console.WriteLine("diag9e done");
    }
}
