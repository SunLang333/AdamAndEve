namespace MhSpike;

/// <summary>
/// Round-7 diagnostic, tenth pass: colour the jaw-open mouth
/// close-up by each face's NEUTRAL y band (rel mouth centre), so
/// the pink sheet filling the opening can be traced to the exact
/// neutral strip it comes from. Bands (mm): &gt;+6 red, +3..+6
/// orange, 0..+3 yellow, -3..0 green, -6..-3 cyan, -12..-6 blue,
/// &lt;-12 magenta; helpers dark grey.
/// </summary>
public static class Diag7j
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

        string Band(int q)
        {
            int vi = mesh.QuadIndices[q * 4];
            if (anchors.VertGroup[vi] != "body") return "helper";
            double y = (pos0[vi * 3 + 1] - m.Y) * 100;
            return y > 6 ? "b1" : y > 3 ? "b2" : y > 0 ? "b3" : y > -3 ? "b4" : y > -6 ? "b5" : y > -12 ? "b6" : "b7";
        }
        RenderMesh BandMesh(string band)
        {
            var quads = new List<int>(); var groups = new List<string>();
            for (int q = 0; q < mesh.QuadCount; q++)
            {
                if (Band(q) != band) continue;
                for (int k = 0; k < 4; k++) quads.Add(mesh.QuadIndices[q * 4 + k]);
                groups.Add(band);
            }
            return new RenderMesh { Positions = posed, Uvs = mesh.Uvs, Quads = quads.ToArray(), Groups = groups.ToArray() };
        }
        FragMat6 Mat(string band) => band switch
        {
            "b1" => new FragMat6(null, (0.9, 0.1, 0.1), Roughness: 0.6, DoubleSided: true),
            "b2" => new FragMat6(null, (0.95, 0.5, 0.1), Roughness: 0.6, DoubleSided: true),
            "b3" => new FragMat6(null, (0.9, 0.85, 0.1), Roughness: 0.6, DoubleSided: true),
            "b4" => new FragMat6(null, (0.15, 0.8, 0.2), Roughness: 0.6, DoubleSided: true),
            "b5" => new FragMat6(null, (0.1, 0.75, 0.85), Roughness: 0.6, DoubleSided: true),
            "b6" => new FragMat6(null, (0.15, 0.25, 0.9), Roughness: 0.6, DoubleSided: true),
            "b7" => new FragMat6(null, (0.85, 0.1, 0.8), Roughness: 0.6, DoubleSided: true),
            _ => new FragMat6(null, (0.25, 0.25, 0.25), Roughness: 0.6, DoubleSided: true),
        };
        var layers = new List<(RenderMesh, Func<string, FragMat6>)>();
        foreach (string band in new[] { "b1", "b2", "b3", "b4", "b5", "b6", "b7", "helper" })
            layers.Add((BandMesh(band), _ => Mat(band)));
        var target = (X: m.X, Y: m.Y - 0.10, Z: m.Z);
        var img = Renderer6.Render(layers, frame, eve.Detail, 22, 640, 560, 1.05, target: target);
        img.SavePng(Path.Combine(root, "renders7", "diag-bands-jawopen.png"));
        Console.WriteLine("  wrote diag-bands-jawopen.png (>+6 red, +3..+6 orange, 0..+3 yellow, -3..0 green, -6..-3 cyan, -12..-6 blue, <-12 magenta, helper grey)");
        Console.WriteLine("diag7j done");
    }
}
