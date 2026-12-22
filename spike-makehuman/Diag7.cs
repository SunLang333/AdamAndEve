using AdamAndEve.Rendering;

namespace MhSpike;

/// <summary>
/// Round-7 diagnostic (not a deliverable): locate the MakeHuman mouth
/// pocket wall precisely before surgery. Round 6 established the
/// symptom (a skin-pink curtain fills the opening when the jaw rotates)
/// and the suspect (the body mesh's own mouth-pocket inner wall), but
/// never isolated the vertex set. This diagnostic:
///   1. takes body verts in a box around the mouth,
///   2. flags "interior" verts by a front-occlusion test (another body
///      vert sits in front of them, within a 3 mm xy window, >2 mm
///      ahead in +z) — outer skin has nothing in front of it, pocket
///      walls have the lips / pocket front in front of them,
///   3. renders the flagged faces alone (red, double-sided) at neutral
///      and at jaw-open 1.0, plus a y/z scatter of the box.
/// </summary>
public static class Diag7
{
    private static (double X, double Y, double Z) V(float[] p, int i) => (p[i * 3], p[i * 3 + 1], p[i * 3 + 2]);

    public static bool[] PocketCandidates(MhMesh mesh, float[] pos, FacialExpr.Anchors a)
        => MouthSurgery.PocketCandidates(mesh, pos, a);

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
        var cand = PocketCandidates(mesh, pos, anchors);
        var set = Enumerable.Range(0, mesh.VertexCount).Where(v => cand[v]).ToList();
        Console.WriteLine($"pocket candidates: {set.Count} verts");
        if (set.Count > 0)
        {
            Console.WriteLine($"  x [{(set.Min(v => pos[v * 3]) - m.X) * 100:F1},{(set.Max(v => pos[v * 3]) - m.X) * 100:F1}] mm rel mouth");
            Console.WriteLine($"  y [{(set.Min(v => pos[v * 3 + 1]) - m.Y) * 100:F1},{(set.Max(v => pos[v * 3 + 1]) - m.Y) * 100:F1}] mm");
            Console.WriteLine($"  z [{(set.Min(v => pos[v * 3 + 2]) - m.Z) * 100:F1},{(set.Max(v => pos[v * 3 + 2]) - m.Z) * 100:F1}] mm");
        }
        // face composition + connectivity of the candidate face set
        var faceAll = new List<int>(); var faceAny = new List<int>();
        for (int q = 0; q < mesh.QuadCount; q++)
        {
            if (mesh.QuadGroups[q] != "body") continue;
            int c = 0;
            for (int k = 0; k < 4; k++) if (cand[mesh.QuadIndices[q * 4 + k]]) c++;
            if (c == 4) faceAll.Add(q);
            if (c >= 1) faceAny.Add(q);
        }
        Console.WriteLine($"  faces all-candidate: {faceAll.Count}, faces touching candidate: {faceAny.Count}");
        // connected components over all-candidate faces (shared verts)
        var vertToFaces = new Dictionary<int, List<int>>();
        for (int i = 0; i < faceAll.Count; i++)
            for (int k = 0; k < 4; k++)
            {
                int v = mesh.QuadIndices[faceAll[i] * 4 + k];
                if (!vertToFaces.TryGetValue(v, out var l)) vertToFaces[v] = l = new List<int>();
                l.Add(i);
            }
        var seen = new bool[faceAll.Count]; int comps = 0; var compSizes = new List<int>();
        for (int i = 0; i < faceAll.Count; i++)
        {
            if (seen[i]) continue;
            comps++; int size = 0; var stack = new Stack<int>(); stack.Push(i); seen[i] = true;
            while (stack.Count > 0)
            {
                int f = stack.Pop(); size++;
                for (int k = 0; k < 4; k++)
                    foreach (int g in vertToFaces[mesh.QuadIndices[faceAll[f] * 4 + k]])
                        if (!seen[g]) { seen[g] = true; stack.Push(g); }
            }
            compSizes.Add(size);
        }
        Console.WriteLine($"  components: {comps} (sizes: {string.Join(",", compSizes.OrderByDescending(s => s).Take(6))})");

        RenderMesh Subset(float[] p, Func<int, bool> keepFace)
        {
            var quads = new List<int>(); var groups = new List<string>();
            for (int q = 0; q < mesh.QuadCount; q++)
            {
                if (!keepFace(q)) continue;
                for (int k = 0; k < 4; k++) quads.Add(mesh.QuadIndices[q * 4 + k]);
                groups.Add(mesh.QuadGroups[q]);
            }
            return new RenderMesh { Positions = p, Uvs = mesh.Uvs, Quads = quads.ToArray(), Groups = groups.ToArray() };
        }
        var skinF = PngTexture.Load(Path.Combine(assets, "skins", "textures", "young_lightskinned_female_diffuse.png"));
        void Shot(string tag, float[] p, bool context)
        {
            FragMat6 Mat(string g) => g == "pocket"
                ? new FragMat6(null, (1.0, 0.12, 0.12), Roughness: 0.6, DoubleSided: true)
                : new FragMat6(skinF, (0.55, 0.55, 0.58), Roughness: 0.7);
            var pocket = Subset(p, q => faceAll.Contains(q));
            pocket.Groups = pocket.Groups.Select(_ => "pocket").ToArray();
            var layers = new List<(RenderMesh, Func<string, FragMat6>)>();
            if (context) layers.Add((Subset(p, q => mesh.QuadGroups[q] == "body"), Mat));
            layers.Add((pocket, Mat));
            var target = (m.X, m.Y - 0.04, m.Z);
            var img = Renderer6.Render(layers, frame, eve.Detail, 15, 560, 500, 1.05, target: target);
            img.SavePng(Path.Combine(outDir, tag));
            Console.WriteLine($"  wrote {tag}");
        }
        var faceAllSet = new HashSet<int>(faceAll);
        Shot("diag-pocket-neutral.png", pos, false);
        Shot("diag-pocket-context.png", pos, true);
        var posed = FacialExpr.Pose(mesh, pos, anchors, ("jaw-open", 1.0));
        // rebuild subset on posed positions: faceAll indices refer to the same quads
        {
            var pocket = Subset(posed, q => faceAllSet.Contains(q));
            pocket.Groups = pocket.Groups.Select(_ => "pocket").ToArray();
            FragMat6 Mat(string g) => g == "pocket"
                ? new FragMat6(null, (1.0, 0.12, 0.12), Roughness: 0.6, DoubleSided: true)
                : new FragMat6(skinF, (0.55, 0.55, 0.58), Roughness: 0.7);
            var layers = new List<(RenderMesh, Func<string, FragMat6>)>
            {
                (Subset(posed, q => mesh.QuadGroups[q] == "body"), Mat),
                (pocket, Mat),
            };
            var target = (m.X, m.Y - 0.04, m.Z);
            var img = Renderer6.Render(layers, frame, eve.Detail, 15, 560, 500, 1.05, target: target);
            img.SavePng(Path.Combine(outDir, "diag-pocket-jawopen.png"));
            Console.WriteLine("  wrote diag-pocket-jawopen.png");
        }
        // y/z scatter of mouth-box body verts (candidate red, other grey, helpers blue-ish)
        {
            int W = 700, H = 560;
            var img = new RgbaImage(W, H);
            for (int i = 0; i < W * H; i++) img.SetPixel(i % W, i / W, 18, 18, 22);
            // axes: x_pixel = (z rel mouth in [-0.65, 0.10]) -> [20, W-20]; y_pixel = (y rel in [+0.30,-0.38]) -> [20, H-20]
            (int, int) Map(double y, double z) => (
                20 + (int)((z + 0.65) / 0.75 * (W - 40)),
                20 + (int)((0.30 - y) / 0.68 * (H - 40)));
            for (int v = 0; v < mesh.VertexCount; v++)
            {
                var p = V(pos, v);
                double ry = p.Y - m.Y, rz = p.Z - m.Z;
                if (Math.Abs(p.X - m.X) > 0.50 || ry < -0.38 || ry > 0.30 || rz < -0.65 || rz > 0.10) continue;
                string g = anchors.VertGroup[v];
                var (px, py) = Map(ry, rz);
                if (px < 0 || px >= W || py < 0 || py >= H) continue;
                if (g == "body")
                {
                    if (cand[v]) img.SetPixel(px, py, 255, 60, 60);
                    else img.SetPixel(px, py, 110, 110, 120);
                }
                else if (g.StartsWith("helper-"))
                {
                    img.SetPixel(px, py, 70, 130, 255);
                }
            }
            // lip plane marker z=0
            var (lx, _) = Map(0, 0);
            for (int y = 0; y < H; y++) img.SetPixel(lx, y, 60, 60, 70);
            img.SavePng(Path.Combine(outDir, "diag-scatter-yz.png"));
            Console.WriteLine("  wrote diag-scatter-yz.png");
        }
        Console.WriteLine("diag7 done");
    }
}
