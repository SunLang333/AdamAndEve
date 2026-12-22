namespace MhSpike;

/// <summary>
/// Round-7 diagnostic, twelfth pass: group-colour render of the
/// jaw-open mouth, front view. Body = pale clay, upper teeth =
/// white, lower teeth = cyan, tongue = red, cavity shell = green,
/// everything else dark grey. Settles which group the pink mass
/// filling the opening actually is.
/// </summary>
public static class Diag7l
{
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

        RenderMesh GroupMesh(string grp)
        {
            var quads = new List<int>(); var groups = new List<string>();
            for (int q = 0; q < mesh.QuadCount; q++)
            {
                if (anchors.VertGroup[mesh.QuadIndices[q * 4]] != grp) continue;
                for (int k = 0; k < 4; k++) quads.Add(mesh.QuadIndices[q * 4 + k]);
                groups.Add(grp);
            }
            return new RenderMesh { Positions = posed, Uvs = mesh.Uvs, Quads = quads.ToArray(), Groups = groups.ToArray() };
        }
        var cavity = FacialExpr.MouthCavity(anchors, 1.0);
        var layers = new List<(RenderMesh, Func<string, FragMat6>)>
        {
            (GroupMesh("body"), _ => new FragMat6(null, (0.92, 0.80, 0.72), Roughness: 0.55, DoubleSided: true)),
            (GroupMesh("helper-upper-teeth"), _ => new FragMat6(null, (0.98, 0.98, 0.98), Roughness: 0.35, DoubleSided: true)),
            (GroupMesh("helper-lower-teeth"), _ => new FragMat6(null, (0.1, 0.85, 0.9), Roughness: 0.35, DoubleSided: true)),
            (GroupMesh("helper-tongue"), _ => new FragMat6(null, (0.9, 0.15, 0.15), Roughness: 0.5, DoubleSided: true)),
            (cavity, _ => new FragMat6(null, (0.1, 0.75, 0.2), Roughness: 0.7, DoubleSided: true)),
        };
        foreach (int probe in new[] { 512, 513, 494, 493, 489 })
        {
            var pn = (X: pos0[probe * 3], Y: pos0[probe * 3 + 1], Z: pos0[probe * 3 + 2]);
            var pp = (X: posed[probe * 3], Y: posed[probe * 3 + 1], Z: posed[probe * 3 + 2]);
            Console.WriteLine($"  probe {probe}: neutral (y {(pn.Y - m.Y) * 100:F1}, z {(pn.Z - m.Z) * 100:F1}) posed (y {(pp.Y - m.Y) * 100:F1}, z {(pp.Z - m.Z) * 100:F1}) jawW {ds.JawW[probe]:F2}");
        }
        // chin: lowest front body vert in neutral
        int chin = -1; double chinY = double.MaxValue;
        for (int v = 0; v < mesh.VertexCount; v++)
        {
            if (anchors.VertGroup[v] != "body") continue;
            if (Math.Abs(pos0[v * 3] - m.X) > 0.05 || pos0[v * 3 + 2] < m.Z) continue;
            if (pos0[v * 3 + 1] < chinY) { chinY = pos0[v * 3 + 1]; chin = v; }
        }
        Console.WriteLine($"  chin vert {chin}: neutral y {(chinY - m.Y) * 100:F1} posed y {(posed[chin * 3 + 1] - m.Y) * 100:F1} jawW {ds.JawW[chin]:F2}");
        var target = (X: m.X, Y: m.Y - 0.10, Z: m.Z);
        var img = Renderer6.Render(layers, frame, eve.Detail, 0, 640, 560, 1.05, target: target);
        img.SavePng(Path.Combine(root, "renders7", "diag-groups-jawopen.png"));
        var imgSide = Renderer6.Render(layers, frame, eve.Detail, 90, 640, 560, 1.05, target: target);
        imgSide.SavePng(Path.Combine(root, "renders7", "diag-groups-side.png"));
        Console.WriteLine("  wrote diag-groups-side.png (profile view)");
        Console.WriteLine("  wrote diag-groups-jawopen.png (body=clay, upper teeth=white, lower teeth=cyan, tongue=red, cavity=green)");
        Console.WriteLine("diag7l done");
    }
}
