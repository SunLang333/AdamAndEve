namespace MhSpike;

/// <summary>
/// Round-7 diagnostic, sixth pass: choose the delta-diffusion
/// parameters from data, not by feel. Round 7's first run used
/// 24 iterations at lambda 0.5 with uncapped peak re-scaling: the
/// jaw delta's peak (chin) was dragged down by diffusion and the
/// re-scale then amplified EVERY body vert's jaw delta — the mouth
/// floor swung ~2x too far (156 body verts in the balloon box vs 85
/// under the round-6 driver). For jaw-open and blink, print per
/// (iterations, lambda): body-peak drop, and the max / mean per-edge
/// delta gradient over body edges (the crease metric diffusion is
/// supposed to cut).
/// </summary>
public static class Diag7f
{
    public static void Run(string root, string assets)
    {
        TargetLib.Root = assets;
        var mesh = MhMesh.LoadObj(Path.Combine(assets, "mesh", "base.obj"));
        var eve = OurParams.Eve();
        var rawPos = OurParams.BuildPositions(mesh, eve);
        var rawFrame = HeadFrame.Compute(mesh, rawPos);
        var proxy = MhMesh.LoadObj(Path.Combine(assets, "eyes", "low-poly", "low-poly.obj"));
        var fit = EyeFit.Fit(mesh, rawPos, rawFrame, proxy, Path.Combine(assets, "eyes", "materials", "green_eye.png"));
        var pos0 = fit.Pos;
        var frame0 = HeadFrame.Compute(mesh, pos0);
        var anchorsPre = FacialExpr.ComputeAnchors(mesh, pos0, frame0);
        var surgery = MouthSurgery.Apply(mesh, pos0, anchorsPre);
        var pos = surgery.Pos;
        var frame = HeadFrame.Compute(mesh, pos);
        var anchors = FacialExpr.ComputeAnchors(mesh, pos, frame);

        // body edges from the delta set's adjacency
        var probe = FacialExpr.PrepareDeltas(mesh, pos, anchors, 0, 0.5, double.MaxValue);
        var adj = probe.Adj; var isBody = probe.IsBody;
        var edges = new List<(int, int)>();
        for (int v = 0; v < adj.Length; v++)
        {
            if (!isBody[v]) continue;
            foreach (int u in adj[v]) if (u > v && isBody[u]) edges.Add((v, u));
        }
        (double Max, double Mean) Grad(float[] d)
        {
            double max = 0, sum = 0;
            foreach (var (u, v) in edges)
            {
                double dx = d[u * 3] - d[v * 3], dy = d[u * 3 + 1] - d[v * 3 + 1], dz = d[u * 3 + 2] - d[v * 3 + 2];
                double g = Math.Sqrt(dx * dx + dy * dy + dz * dz);
                if (g > max) max = g;
                sum += g;
            }
            return (max * 100, sum / edges.Count * 100);
        }
        // jaw-open / blink moved to diffused PARAMETER fields (see
        // FacialExpr's section comment); only translation drivers
        // still take the delta route probed here.
        foreach (string driver in new[] { "smile" })
        {
            var raw = FacialExpr.RawDelta(mesh, pos, anchors, driver);
            var (gMax, gMean) = Grad(raw);
            Console.WriteLine($"{driver}: RAW max edge gradient {gMax:F2} mm, mean {gMean:F3} mm");
            foreach (var (iters, lam) in new[] { (4, 0.5), (8, 0.5), (10, 0.5), (16, 0.5), (24, 0.5), (10, 0.35), (16, 0.35) })
            {
                var ds = FacialExpr.PrepareDeltas(mesh, pos, anchors, iters, lam, double.MaxValue);
                var line = ds.Report.Split('\n').FirstOrDefault(l => l.Contains(driver));
                var (sMax, sMean) = Grad(ds.Deltas[driver]);
                Console.WriteLine($"  iters {iters,2} lambda {lam:F2}: {line?.Trim()} | grad max {sMax:F2} mm, mean {sMean:F3} mm");
            }
        }
        Console.WriteLine("diag7f done");
    }
}
