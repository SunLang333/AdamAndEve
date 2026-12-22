namespace MhSpike;

/// <summary>
/// Round-7 diagnostic, thirteenth pass: list body faces whose
/// POSED centroid is in the central opening box (|x - Mx| &lt;
/// 0.15 dm, y in [-26, -4] mm, z &gt; -6 mm rel mouth), sorted by
/// centroid z descending — the frontmost faces are the sheet
/// covering the opening. Print each vert's neutral (y, z) and
/// jaw weight.
/// </summary>
public static class Diag7m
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
        var posed = FacialExpr.Pose(mesh, pos0, anchors, ds, ("jaw-open", 1.0));

        // blotch hunt: verts with non-unity tint in the cheek blotch zone
        Console.WriteLine("tinted verts in blotch zone (x 0.10..0.34, y -30..-4 mm):");
        int nb = 0;
        for (int v = 0; v < mesh.VertexCount && nb < 12; v++)
        {
            if (surgery.Tint[v * 3] > 0.99f) continue;
            var p = V(pos0, v);
            double rx = p.X - m.X, ry = (p.Y - m.Y) * 100, rz = (p.Z - m.Z) * 100;
            if (Math.Abs(rx) < 0.10 || Math.Abs(rx) > 0.34 || ry < -30 || ry > -4) continue;
            Console.WriteLine($"    vert {v} tint {surgery.Tint[v * 3]:F2} at (x {rx * 100:F0}, y {ry:F1}, z {rz:F1}) mm");
            nb++;
        }
        Console.WriteLine($"    total shown {nb}");
        var rows = new List<(double Z, int Q)>();
        for (int q = 0; q < mesh.QuadCount; q++)
        {
            if (anchors.VertGroup[mesh.QuadIndices[q * 4]] != "body") continue;
            double cx = 0, cy = 0, cz = 0;
            for (int k = 0; k < 4; k++)
            {
                var p = V(posed, mesh.QuadIndices[q * 4 + k]);
                cx += p.X; cy += p.Y; cz += p.Z;
            }
            cx /= 4; cy /= 4; cz /= 4;
            double ry = (cy - m.Y) * 100, rz = (cz - m.Z) * 100;
            if (rz < -6 || ry < -26 || ry > -4 || Math.Abs(cx - m.X) > 0.15) continue;
            rows.Add((rz, q));
        }
        rows.Sort((x, y) => y.Z.CompareTo(x.Z));
        Console.WriteLine($"central opening body faces: {rows.Count}");
        foreach (var (rz, q) in rows.Take(12))
        {
            Console.WriteLine($" face {q} posed centroid z {rz:F1} mm:");
            for (int k = 0; k < 4; k++)
            {
                int vi = mesh.QuadIndices[q * 4 + k];
                var pn = V(pos0, vi);
                var pp = V(posed, vi);
                Console.WriteLine($"    vert {vi} neutral (y {(pn.Y - m.Y) * 100:F1}, z {(pn.Z - m.Z) * 100:F1}) posed (y {(pp.Y - m.Y) * 100:F1}, z {(pp.Z - m.Z) * 100:F1}) jawW {ds.JawW[vi]:F2}");
            }
        }
        Console.WriteLine("diag7m done");
    }
}
