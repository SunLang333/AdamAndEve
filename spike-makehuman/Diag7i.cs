namespace MhSpike;

/// <summary>
/// Round-7 diagnostic, ninth pass: the pink sheet that fills the
/// open mouth in renders7/mouth-open-*.png is NOT the tongue
/// (Diag7e's no-tongue render shows it unchanged) and sits IN
/// FRONT of the mouth plane, outside every census box used so
/// far. Find the posed faces in that slab (centroid z > +2 mm rel
/// mouth, y in [-35, +2], |x| &lt; 0.28 dm, front-facing) and
/// report where their verts live in the NEUTRAL mesh, their
/// surgery candidate status, and their jaw weights.
/// </summary>
public static class Diag7i
{
    private static (double X, double Y, double Z) V(float[] p, int i) => (p[i * 3], p[i * 3 + 1], p[i * 3 + 2]);

    public static void Run(string root, string assets)
    {
        TargetLib.Root = assets;
        var mesh = MhMesh.LoadObj(Path.Combine(assets, "mesh", "base.obj"));
        var eve = OurParams.Eve();
        var rawPos = OurParams.BuildPositions(mesh, eve);
        var framePre = HeadFrame.Compute(mesh, rawPos);
        var anchorsPre = FacialExpr.ComputeAnchors(mesh, rawPos, framePre);
        var surgery = MouthSurgery.Apply(mesh, rawPos, anchorsPre);
        var pos0 = surgery.Pos;
        var frame = HeadFrame.Compute(mesh, pos0);
        var anchors = FacialExpr.ComputeAnchors(mesh, pos0, frame);
        var cand = MouthSurgery.PocketCandidates(mesh, pos0, anchors);
        var m = anchors.Mouth;
        var ds = FacialExpr.PrepareDeltas(mesh, pos0, anchors);
        var posed = FacialExpr.Pose(mesh, pos0, anchors, ds, ("jaw-open", 1.0));

        var hits = new List<int>();
        var neutralYs = new List<double>(); var neutralZs = new List<double>();
        int candVerts = 0, totalVerts = 0;
        var vertSet = new HashSet<int>();
        for (int q = 0; q < mesh.QuadCount; q++)
        {
            double cx = 0, cy = 0, cz = 0;
            for (int k = 0; k < 4; k++)
            {
                var p = V(posed, mesh.QuadIndices[q * 4 + k]);
                cx += p.X; cy += p.Y; cz += p.Z;
            }
            cx /= 4; cy /= 4; cz /= 4;
            double ry = (cy - m.Y) * 100, rz = (cz - m.Z) * 100;
            if (rz < 2 || ry < -35 || ry > 2 || Math.Abs(cx - m.X) > 0.28) continue;
            // front-facing?
            var p0 = V(posed, mesh.QuadIndices[q * 4]);
            var p1 = V(posed, mesh.QuadIndices[q * 4 + 1]);
            var p2 = V(posed, mesh.QuadIndices[q * 4 + 2]);
            double nz = (p1.X - p0.X) * (p2.Y - p0.Y) - (p1.Y - p0.Y) * (p2.X - p0.X);
            if (nz <= 0) continue;
            hits.Add(q);
            for (int k = 0; k < 4; k++)
            {
                int vi = mesh.QuadIndices[q * 4 + k];
                if (!vertSet.Add(vi)) continue;
                totalVerts++;
                if (cand[vi]) candVerts++;
                var pn = V(pos0, vi);
                neutralYs.Add((pn.Y - m.Y) * 100); neutralZs.Add((pn.Z - m.Z) * 100);
            }
        }
        Console.WriteLine($"front slab faces: {hits.Count}, verts {totalVerts}, of which pocket candidates {candVerts}");
        if (neutralYs.Count > 0)
        {
            Console.WriteLine($"  neutral y range [{neutralYs.Min():F1},{neutralYs.Max():F1}] mm, z range [{neutralZs.Min():F1},{neutralZs.Max():F1}] mm rel mouth");
            var ws = vertSet.Select(v => (double)ds.JawW[v]).ToList();
            Console.WriteLine($"  jawW range [{ws.Min():F2},{ws.Max():F2}], mean {ws.Average():F2}");
            // histogram of neutral y in 3 mm bins
            for (double b = -36; b < 6; b += 3)
            {
                int c = neutralYs.Count(y => y >= b && y < b + 3);
                if (c > 0) Console.WriteLine($"    neutral y [{b:F0},{b + 3:F0}): {c}");
            }
        }
        Console.WriteLine("diag7i done");
    }
}
