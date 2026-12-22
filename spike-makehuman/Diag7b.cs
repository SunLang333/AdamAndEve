using AdamAndEve.Rendering;

namespace MhSpike;

/// <summary>
/// Round-7 diagnostic, second pass: identify the jaw-open "curtain" by
/// its posed position, not by neutral heuristics. Body faces whose
/// centroid lands inside the opening box at jaw-open 1.0 (in front of
/// the teeth front plane, inside the mouth's x/y span) ARE the curtain
/// by construction. Report their neutral candidate-vert composition
/// (from Diag7's occlusion set), render exactly those faces at neutral
/// and at jaw-open, and draw a mid-sagittal y/z slice so the pocket
/// cross-section can be read directly.
/// </summary>
public static class Diag7b
{
    private static (double X, double Y, double Z) V(float[] p, int i) => (p[i * 3], p[i * 3 + 1], p[i * 3 + 2]);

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

        var upper = EyeFit.GroupVerts(mesh, "helper-upper-teeth");
        double teethFront = upper.Max(v => pos[v * 3 + 2]);
        Console.WriteLine($"teeth front z rel mouth: {(teethFront - m.Z) * 100:F1} mm");

        var curtain = new List<int>();
        var byCandCount = new int[5];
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
            bool inBox = Math.Abs(cx - m.X) < 0.34 && cy > m.Y - 0.30 && cy < m.Y + 0.10
                         && cz > teethFront - 0.02 && cz < m.Z + 0.05;
            if (!inBox) continue;
            int c = 0;
            for (int k = 0; k < 4; k++) if (cand[mesh.QuadIndices[q * 4 + k]]) c++;
            byCandCount[c]++;
            curtain.Add(q);
        }
        Console.WriteLine($"curtain faces: {curtain.Count}; by candidate-vert count 0..4: {string.Join(",", byCandCount)}");
        var cset = new HashSet<int>(curtain);
        var cverts = new HashSet<int>();
        foreach (int q in curtain) for (int k = 0; k < 4; k++) cverts.Add(mesh.QuadIndices[q * 4 + k]);
        Console.WriteLine($"curtain verts: {cverts.Count}; neutral extents rel mouth (mm): " +
            $"x [{(cverts.Min(v => pos[v * 3]) - m.X) * 100:F1},{(cverts.Max(v => pos[v * 3]) - m.X) * 100:F1}] " +
            $"y [{(cverts.Min(v => pos[v * 3 + 1]) - m.Y) * 100:F1},{(cverts.Max(v => pos[v * 3 + 1]) - m.Y) * 100:F1}] " +
            $"z [{(cverts.Min(v => pos[v * 3 + 2]) - m.Z) * 100:F1},{(cverts.Max(v => pos[v * 3 + 2]) - m.Z) * 100:F1}]");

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
        void Shot(string tag, float[] p, double az)
        {
            FragMat6 Mat(string g) => g switch
            {
                "curtain" => new FragMat6(null, (1.0, 0.15, 0.15), Roughness: 0.6, DoubleSided: true),
                "teeth" => new FragMat6(null, (0.9, 0.87, 0.8), Roughness: 0.3),
                "tongue" => new FragMat6(null, (0.6, 0.25, 0.27), Roughness: 0.45),
                _ => new FragMat6(skinF, (0.5, 0.5, 0.55), Roughness: 0.7),
            };
            var layers = new List<(RenderMesh, Func<string, FragMat6>)>
            {
                (Subset(p, q => mesh.QuadGroups[q] == "body" && !cset.Contains(q), "body"), Mat),
                (Subset(p, q => mesh.QuadGroups[q] == "helper-upper-teeth" || mesh.QuadGroups[q] == "helper-lower-teeth", "teeth"), Mat),
                (Subset(p, q => mesh.QuadGroups[q] == "helper-tongue", "tongue"), Mat),
                (Subset(p, q => cset.Contains(q), "curtain"), Mat),
            };
            var target = (m.X, m.Y - 0.05, m.Z);
            var img = Renderer6.Render(layers, frame, eve.Detail, az, 560, 500, 1.05, target: target);
            img.SavePng(Path.Combine(outDir, tag));
            Console.WriteLine($"  wrote {tag}");
        }
        Shot("diag-curtain-neutral.png", pos, 15);
        Shot("diag-curtain-jawopen.png", posed, 15);
        Shot("diag-curtain-side.png", pos, 90);

        // mid-sagittal slice scatter: |x - Mx| < 0.05 dm, 3px dots
        {
            int W = 760, H = 620;
            var img = new RgbaImage(W, H);
            for (int i = 0; i < W * H; i++) img.SetPixel(i % W, i / W, 16, 16, 20);
            (int, int) Map(double y, double z) => (
                30 + (int)((z + 0.70) / 0.85 * (W - 60)),
                30 + (int)((0.35 - y) / 0.80 * (H - 60)));
            void Dot(double y, double z, byte r, byte g, byte b)
            {
                var (px, py) = Map(y, z);
                for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++)
                    if (px + dx >= 0 && px + dx < W && py + dy >= 0 && py + dy < H) img.SetPixel(px + dx, py + dy, r, g, b);
            }
            for (int v = 0; v < mesh.VertexCount; v++)
            {
                var p = V(pos, v);
                if (Math.Abs(p.X - m.X) > 0.05) continue;
                double ry = p.Y - m.Y, rz = p.Z - m.Z;
                if (ry < -0.45 || ry > 0.35 || rz < -0.70 || rz > 0.15) continue;
                string g = anchors.VertGroup[v];
                if (g == "body")
                {
                    if (cverts.Contains(v)) Dot(ry, rz, 255, 70, 70);
                    else if (cand[v]) Dot(ry, rz, 255, 170, 60);
                    else Dot(ry, rz, 120, 120, 135);
                }
                else if (g.StartsWith("helper-")) Dot(ry, rz, 80, 140, 255);
            }
            var (lx, _) = Map(0, 0);
            for (int y = 0; y < H; y++) img.SetPixel(lx, y, 55, 55, 65);
            img.SavePng(Path.Combine(outDir, "diag-slice-yz.png"));
            Console.WriteLine("  wrote diag-slice-yz.png (red=curtain verts, orange=occlusion candidates, grey=other body, blue=helpers; vertical line = lip plane)");
        }
        Console.WriteLine("diag7b done");
    }
}
