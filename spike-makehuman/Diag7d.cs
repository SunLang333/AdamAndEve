namespace MhSpike;

/// <summary>
/// Round-7 diagnostic, fourth pass (small): render the surgery-target
/// sheet (curtain faces with >=2 occlusion-candidate verts) ALONE at
/// neutral — front and true side — and print its vert extents and rim
/// structure, so the retraction can be designed against its real shape.
/// </summary>
public static class Diag7d
{
    public static (List<int> Faces, HashSet<int> RimVerts, HashSet<int> FreeVerts) WallSet(
        MhMesh mesh, float[] pos, float[] posed, FacialExpr.Anchors a, bool[] cand)
    {
        var curtain = Diag7c.CurtainFaces(mesh, pos, posed, a);
        var wall = curtain.Where(q =>
        {
            int c = 0;
            for (int k = 0; k < 4; k++) if (cand[mesh.QuadIndices[q * 4 + k]]) c++;
            return c >= 2;
        }).ToList();
        var wallSet = new HashSet<int>(wall);
        var wallVerts = new HashSet<int>();
        foreach (int q in wall) for (int k = 0; k < 4; k++) wallVerts.Add(mesh.QuadIndices[q * 4 + k]);
        var rim = new HashSet<int>();
        for (int q = 0; q < mesh.QuadCount; q++)
        {
            if (mesh.QuadGroups[q] != "body" || wallSet.Contains(q)) continue;
            for (int k = 0; k < 4; k++)
                if (wallVerts.Contains(mesh.QuadIndices[q * 4 + k])) rim.Add(mesh.QuadIndices[q * 4 + k]);
        }
        var free = new HashSet<int>(wallVerts);
        free.ExceptWith(rim);
        return (wall, rim, free);
    }

    public static void Run(string root, string assets)
    {
        TargetLib.Root = assets;
        string outDir = Path.Combine(root, "renders7");
        Directory.CreateDirectory(outDir);
        var mesh = MhMesh.LoadObj(Path.Combine(assets, "mesh", "base.obj"));
        var eve = OurParams.Eve();
        var pos = OurParams.BuildPositions(mesh, eve);
        var frame = HeadFrame.Compute(mesh, pos);
        var anchors = FacialExpr.ComputeAnchors(mesh, pos, frame);
        var m = anchors.Mouth;
        var cand = Diag7.PocketCandidates(mesh, pos, anchors);
        var posed = FacialExpr.Pose(mesh, pos, anchors, ("jaw-open", 1.0));
        var (wall, rim, free) = WallSet(mesh, pos, posed, anchors, cand);
        Console.WriteLine($"wall faces: {wall.Count}, rim verts: {rim.Count}, free verts: {free.Count}");
        Console.WriteLine($"free extents rel mouth (mm): x [{(free.Min(v => pos[v * 3]) - m.X) * 100:F1},{(free.Max(v => pos[v * 3]) - m.X) * 100:F1}] " +
            $"y [{(free.Min(v => pos[v * 3 + 1]) - m.Y) * 100:F1},{(free.Max(v => pos[v * 3 + 1]) - m.Y) * 100:F1}] " +
            $"z [{(free.Min(v => pos[v * 3 + 2]) - m.Z) * 100:F1},{(free.Max(v => pos[v * 3 + 2]) - m.Z) * 100:F1}]");
        Console.WriteLine($"rim extents rel mouth (mm): x [{(rim.Min(v => pos[v * 3]) - m.X) * 100:F1},{(rim.Max(v => pos[v * 3]) - m.X) * 100:F1}] " +
            $"y [{(rim.Min(v => pos[v * 3 + 1]) - m.Y) * 100:F1},{(rim.Max(v => pos[v * 3 + 1]) - m.Y) * 100:F1}] " +
            $"z [{(rim.Min(v => pos[v * 3 + 2]) - m.Z) * 100:F1},{(rim.Max(v => pos[v * 3 + 2]) - m.Z) * 100:F1}]");

        RenderMesh Subset(float[] p, Func<int, bool> keepFace, string gname)
        {
            var quads = new List<int>(); var groups = new List<string>();
            for (int q = 0; q < mesh.QuadCount; q++)
            {
                if (!keepFace(q)) continue;
                for (int k = 0; k < 4; k++) quads.Add(mesh.QuadIndices[q * 4 + k]);
                groups.Add(gname);
            }
            return new RenderMesh { Positions = p, Uvs = mesh.Uvs, Quads = quads.ToArray(), Groups = groups.ToArray() };
        }
        var wallSet = new HashSet<int>(wall);
        foreach (var (tag, az) in new[] { ("diag-wall-front.png", 0.0), ("diag-wall-side.png", 90.0), ("diag-wall-tq.png", 35.0) })
        {
            FragMat6 Mat(string g) => new FragMat6(null, (1.0, 0.3, 0.25), Roughness: 0.55, DoubleSided: true);
            var layers = new List<(RenderMesh, Func<string, FragMat6>)> { (Subset(pos, q => wallSet.Contains(q), "wall"), Mat) };
            var target = (m.X, m.Y - 0.02, m.Z - 0.05);
            var img = Renderer6.Render(layers, frame, eve.Detail, az, 560, 500, 1.3, target: target);
            img.SavePng(Path.Combine(outDir, tag));
            Console.WriteLine($"  wrote {tag}");
        }
        Console.WriteLine("diag7d done");
    }
}
