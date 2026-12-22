namespace MhSpike;

/// <summary>
/// Round-7 diagnostic, fifth pass: the jaw-open close-up shows a big
/// pink mass hanging out of the mouth. Tongue or funnel floor?
/// Print posed extents of tongue / wall / lower teeth under the new
/// delta pipeline, and render the jaw-open mouth three ways
/// (tongue only in red / no tongue / wall only in red).
/// </summary>
public static class Diag7e
{
    private static (double X, double Y, double Z) V(float[] p, int i) => (p[i * 3], p[i * 3 + 1], p[i * 3 + 2]);

    public static void Run(string root, string assets)
    {
        TargetLib.Root = assets;
        string outDir = Path.Combine(root, "renders7");
        var mesh = MhMesh.LoadObj(Path.Combine(assets, "mesh", "base.obj"));
        var skinF = PngTexture.Load(Path.Combine(assets, "skins", "textures", "young_lightskinned_female_diffuse.png"));
        var eve = OurParams.Eve();
        var rawPos = OurParams.BuildPositions(mesh, eve);
        var rawFrame = HeadFrame.Compute(mesh, rawPos);
        var proxy = MhMesh.LoadObj(Path.Combine(assets, "eyes", "low-poly", "low-poly.obj"));
        var fit = EyeFit.Fit(mesh, rawPos, rawFrame, proxy, Path.Combine(assets, "eyes", "materials", "green_eye.png"));
        var pos0 = fit.Pos;
        var frame0 = HeadFrame.Compute(mesh, pos0);
        var anchorsPre = FacialExpr.ComputeAnchors(mesh, pos0, frame0);
        var surgery = MouthSurgery.Apply(mesh, pos0, anchorsPre);
        Console.WriteLine("surgery: " + surgery.Report);
        var pos = surgery.Pos;
        var frame = HeadFrame.Compute(mesh, pos);
        var anchors = FacialExpr.ComputeAnchors(mesh, pos, frame);
        var m = anchors.Mouth;
        var ds = FacialExpr.PrepareDeltas(mesh, pos, anchors);
        var posed = FacialExpr.Pose(mesh, pos, anchors, ds, ("jaw-open", 1.0));

        void Extents(string label, float[] p, Func<int, bool> sel)
        {
            var vs = Enumerable.Range(0, mesh.VertexCount).Where(sel).ToList();
            if (vs.Count == 0) { Console.WriteLine($"{label}: none"); return; }
            Console.WriteLine($"{label}: x [{(vs.Min(v => p[v * 3]) - m.X) * 100:F1},{(vs.Max(v => p[v * 3]) - m.X) * 100:F1}] " +
                $"y [{(vs.Min(v => p[v * 3 + 1]) - m.Y) * 100:F1},{(vs.Max(v => p[v * 3 + 1]) - m.Y) * 100:F1}] " +
                $"z [{(vs.Min(v => p[v * 3 + 2]) - m.Z) * 100:F1},{(vs.Max(v => p[v * 3 + 2]) - m.Z) * 100:F1}] mm rel mouth");
        }
        var vg = anchors.VertGroup;
        Console.WriteLine("== posed (jaw 1.0, new pipeline) extents ==");
        Extents("tongue", posed, v => vg[v] == "helper-tongue");
        Extents("upper-teeth", posed, v => vg[v] == "helper-upper-teeth");
        Extents("lower-teeth", posed, v => vg[v] == "helper-lower-teeth");
        Console.WriteLine("== neutral tongue ==");
        Extents("tongue", pos, v => vg[v] == "helper-tongue");

        RenderMesh Subset(float[] p, Func<string, bool> keep)
        {
            var rm = RenderMesh.FromMh(mesh, keep);
            return rm.WithPositions(p);
        }
        void Shot(string tag, Func<string, bool> keepBody, bool tongueRed)
        {
            FragMat6 Mat(string g) => g switch
            {
                "helper-tongue" => tongueRed
                    ? new FragMat6(null, (1.0, 0.1, 0.1), Roughness: 0.5)
                    : new FragMat6(null, (0.55, 0.22, 0.24), Roughness: 0.42),
                "helper-upper-teeth" or "helper-lower-teeth" => new FragMat6(null, (0.84, 0.80, 0.73), Roughness: 0.3),
                "mouth-cavity" => new FragMat6(null, (0.135, 0.045, 0.05), Roughness: 0.85, DoubleSided: true),
                _ => new FragMat6(skinF, (1, 1, 1), Roughness: 0.45),
            };
            var body = Subset(posed, keepBody);
            body.VertexTint = surgery.Tint;
            var layers = new List<(RenderMesh, Func<string, FragMat6>)>
            {
                (body, Mat),
                (FacialExpr.MouthCavity(anchors, 1.0), Mat),
            };
            var target = (m.X, m.Y - 0.06, m.Z);
            var img = Renderer6.Render(layers, frame, eve.Detail, 22, 560, 500, 1.05, target: target);
            img.SavePng(Path.Combine(outDir, tag));
            Console.WriteLine($"  wrote {tag}");
        }
        Shot("diag-mass-notongue.png", g => g == "body" || g == "helper-upper-teeth" || g == "helper-lower-teeth", false);
        // balloon attribution: body verts in the balloon box at pose —
        // how many are tinted (wall free verts) vs untouched?
        int inBox = 0, tinted = 0;
        for (int v = 0; v < mesh.VertexCount; v++)
        {
            if (vg[v] != "body") continue;
            double px = posed[v * 3] - m.X, py = posed[v * 3 + 1] - m.Y, pz = posed[v * 3 + 2] - m.Z;
            if (Math.Abs(px) < 0.30 && py > -0.42 && py < -0.05 && pz > -0.16 && pz < 0.10)
            {
                inBox++;
                if (surgery.Tint[v * 3] < 0.99f) tinted++;
            }
        }
        Console.WriteLine($"balloon box body verts: {inBox}, of which tinted by surgery: {tinted}");
        // same box under the round-6 driver on the surgeried neutral
        var posed6 = FacialExpr6.Pose(mesh, pos, FacialExpr6.ComputeAnchors(mesh, pos, frame), ("jaw-open", 1.0));
        int inBox6 = 0;
        for (int v = 0; v < mesh.VertexCount; v++)
        {
            if (vg[v] != "body") continue;
            double px = posed6[v * 3] - m.X, py = posed6[v * 3 + 1] - m.Y, pz = posed6[v * 3 + 2] - m.Z;
            if (Math.Abs(px) < 0.30 && py > -0.42 && py < -0.05 && pz > -0.16 && pz < 0.10) inBox6++;
        }
        Console.WriteLine($"balloon box body verts under round-6 driver: {inBox6}");
        Extents("balloon-box region (new)", posed, v => vg[v] == "body"
            && Math.Abs(posed[v * 3] - m.X) < 0.30 && posed[v * 3 + 1] - m.Y > -0.42 && posed[v * 3 + 1] - m.Y < -0.05
            && posed[v * 3 + 2] - m.Z > -0.16 && posed[v * 3 + 2] - m.Z < 0.10);
        Console.WriteLine("diag7e done");
    }
}
