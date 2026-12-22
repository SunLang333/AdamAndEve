namespace MhSpike;

/// <summary>
/// Round-7 diagnostic, eleventh pass: dump every face whose POSED
/// centroid lands in the visible "curtain" slab (y in [-40, +4]
/// mm, z > 0, |x - Mx| &lt; 0.30 dm rel mouth), sorted by posed
/// area, with all four verts' neutral (y, z) and jaw weight. No
/// normal test — the renderer is double-sided, earlier censuses
/// that filtered on winding missed the bulk of the sheet.
/// </summary>
public static class Diag7k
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
        var m = anchors.Mouth;
        var ds = FacialExpr.PrepareDeltas(mesh, pos0, anchors);
        Console.WriteLine(ds.Report);
        var posed = FacialExpr.Pose(mesh, pos0, anchors, ds, ("jaw-open", 1.0));

        var rows = new List<(double Area, int Q)>();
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
            if (rz < -10 || ry < -24 || ry > -2 || Math.Abs(cx - m.X) > 0.045) continue;
            var a = V(posed, mesh.QuadIndices[q * 4]);
            var b = V(posed, mesh.QuadIndices[q * 4 + 1]);
            var c = V(posed, mesh.QuadIndices[q * 4 + 2]);
            double area = 0.5 * Math.Abs((b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X)) * 10000; // mm^2, xy projection
            rows.Add((area, q));
        }
        rows.Sort((x, y) => y.Area.CompareTo(x.Area));
        Console.WriteLine($"slab faces (no normal test): {rows.Count}");
        foreach (var (area, q) in rows.Take(15))
        {
            Console.WriteLine($" face {q} posedAreaXY {area:F0} mm^2:");
            for (int k = 0; k < 4; k++)
            {
                int vi = mesh.QuadIndices[q * 4 + k];
                var pn = V(pos0, vi);
                var pp = V(posed, vi);
                Console.WriteLine($"    vert {vi} grp {anchors.VertGroup[vi]} neutral (y {(pn.Y - m.Y) * 100:F1}, z {(pn.Z - m.Z) * 100:F1}) posed (y {(pp.Y - m.Y) * 100:F1}, z {(pp.Z - m.Z) * 100:F1}) jawW {ds.JawW[vi]:F2}");
            }
        }
        Console.WriteLine("diag7k done");
    }
}
