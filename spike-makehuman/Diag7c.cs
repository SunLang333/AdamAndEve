namespace MhSpike;

/// <summary>
/// Round-7 diagnostic, third pass (small): split the 208 curtain faces
/// by how many of their verts are in Diag7's occlusion set, and render
/// each band at neutral. The band that is invisible at neutral is the
/// true interior sheet (surgery target); the band visible on the lips /
/// cheeks is exterior surface that only fell into the posed opening
/// box (must NOT be touched).
/// </summary>
public static class Diag7c
{
    private static (double X, double Y, double Z) V(float[] p, int i) => (p[i * 3], p[i * 3 + 1], p[i * 3 + 2]);

    public static List<int> CurtainFaces(MhMesh mesh, float[] pos, float[] posed, FacialExpr.Anchors a)
    {
        var m = a.Mouth;
        var upper = EyeFit.GroupVerts(mesh, "helper-upper-teeth");
        double teethFront = upper.Max(v => pos[v * 3 + 2]);
        var curtain = new List<int>();
        for (int q = 0; q < mesh.QuadCount; q++)
        {
            if (mesh.QuadGroups[q] != "body") continue;
            double cx = 0, cy = 0, cz = 0;
            for (int k = 0; k < 4; k++)
            {
                var p = V(posed, mesh.QuadIndices[q * 4 + k]);
                cx += p.X; cy += p.Y; cz += p.Z;
            }
            cx /= 4; cy /= 4; cz /= 4;
            if (Math.Abs(cx - m.X) < 0.34 && cy > m.Y - 0.30 && cy < m.Y + 0.10
                && cz > teethFront - 0.02 && cz < m.Z + 0.05)
                curtain.Add(q);
        }
        return curtain;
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
        var curtain = CurtainFaces(mesh, pos, posed, anchors);
        int CandCount(int q)
        {
            int c = 0;
            for (int k = 0; k < 4; k++) if (cand[mesh.QuadIndices[q * 4 + k]]) c++;
            return c;
        }
        var bands = new Dictionary<string, List<int>>
        {
            ["c4"] = curtain.Where(q => CandCount(q) == 4).ToList(),
            ["c23"] = curtain.Where(q => CandCount(q) is 2 or 3).ToList(),
            ["c01"] = curtain.Where(q => CandCount(q) <= 1).ToList(),
        };
        foreach (var (k, v) in bands) Console.WriteLine($"band {k}: {v.Count} faces");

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
        var skinF = PngTexture.Load(Path.Combine(assets, "skins", "textures", "young_lightskinned_female_diffuse.png"));
        foreach (var (name, faces) in bands)
        {
            var set = new HashSet<int>(faces);
            FragMat6 Mat(string g) => g == "band"
                ? new FragMat6(null, (1.0, 0.15, 0.15), Roughness: 0.6, DoubleSided: true)
                : new FragMat6(skinF, (0.5, 0.5, 0.55), Roughness: 0.7);
            var layers = new List<(RenderMesh, Func<string, FragMat6>)>
            {
                (Subset(pos, q => mesh.QuadGroups[q] == "body" && !set.Contains(q), "body"), Mat),
                (Subset(pos, q => set.Contains(q), "band"), Mat),
            };
            var target = (m.X, m.Y - 0.05, m.Z);
            var img = Renderer6.Render(layers, frame, eve.Detail, 15, 560, 500, 1.05, target: target);
            img.SavePng(Path.Combine(outDir, $"diag-band-{name}.png"));
            Console.WriteLine($"  wrote diag-band-{name}.png");
        }
        Console.WriteLine("diag7c done");
    }
}
