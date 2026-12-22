namespace MhSpike;

/// <summary>
/// Round-7 diagnostic, seventh pass: category render. Three surgery
/// iterations have not removed the jaw-open slab, so stop guessing:
/// render the posed mouth with every body face coloured by its
/// surgery category (wall-free red, wall-rim orange, mucosa-tinted
/// purple, everything else grey, teeth white, tongue blue) and read
/// off which category the slab actually is. Also print the slab
/// region's category census.
/// </summary>
public static class Diag7g
{
    public static void Run(string root, string assets)
    {
        TargetLib.Root = assets;
        string outDir = Path.Combine(root, "renders7");
        var mesh = MhMesh.LoadObj(Path.Combine(assets, "mesh", "base.obj"));
        var eve = OurParams.Eve();
        var rawPos = OurParams.BuildPositions(mesh, eve);
        var rawFrame = HeadFrame.Compute(mesh, rawPos);
        var proxy = MhMesh.LoadObj(Path.Combine(assets, "eyes", "low-poly", "low-poly.obj"));
        var fit = EyeFit.Fit(mesh, rawPos, rawFrame, proxy, Path.Combine(assets, "eyes", "materials", "green_eye.png"));
        var pos0 = fit.Pos;
        var frame0 = HeadFrame.Compute(mesh, pos0);
        var anchorsPre = FacialExpr.ComputeAnchors(mesh, pos0, frame0);

        // Recompute the surgery categories (mirrors MouthSurgery.Apply).
        var a6 = FacialExpr6.ComputeAnchors(mesh, pos0, HeadFrame.Compute(mesh, pos0));
        var posed6 = FacialExpr6.Pose(mesh, pos0, a6, ("jaw-open", 1.0));
        var upper = EyeFit.GroupVerts(mesh, "helper-upper-teeth");
        double teethFront = upper.Max(v => pos0[v * 3 + 2]);
        var cand = MouthSurgery.PocketCandidates(mesh, pos0, anchorsPre);
        var wallFaces = new HashSet<int>();
        for (int q = 0; q < mesh.QuadCount; q++)
        {
            if (mesh.QuadGroups[q] != "body") continue;
            double cx = 0, cy = 0, cz = 0;
            for (int k = 0; k < 4; k++)
            {
                int vi = mesh.QuadIndices[q * 4 + k];
                cx += posed6[vi * 3]; cy += posed6[vi * 3 + 1]; cz += posed6[vi * 3 + 2];
            }
            cx /= 4; cy /= 4; cz /= 4;
            if (!(Math.Abs(cx - a6.Mouth.X) < 0.34 && cy > a6.Mouth.Y - 0.30 && cy < a6.Mouth.Y + 0.10
                && cz > teethFront - 0.02 && cz < a6.Mouth.Z + 0.05)) continue;
            int c = 0;
            for (int k = 0; k < 4; k++) if (cand[mesh.QuadIndices[q * 4 + k]]) c++;
            if (c >= 2) wallFaces.Add(q);
        }
        var surgery = MouthSurgery.Apply(mesh, pos0, anchorsPre);
        var pos = surgery.Pos;
        var frame = HeadFrame.Compute(mesh, pos);
        var anchors = FacialExpr.ComputeAnchors(mesh, pos, frame);
        var m = anchors.Mouth;
        var ds = FacialExpr.PrepareDeltas(mesh, pos, anchors);
        var posed = FacialExpr.Pose(mesh, pos, anchors, ds, ("jaw-open", 1.0));

        // face category: by majority of its verts
        var wallVerts = new HashSet<int>();
        foreach (int q in wallFaces) for (int k = 0; k < 4; k++) wallVerts.Add(mesh.QuadIndices[q * 4 + k]);
        var rimVerts = new HashSet<int>();
        for (int q = 0; q < mesh.QuadCount; q++)
        {
            if (mesh.QuadGroups[q] != "body" || wallFaces.Contains(q)) continue;
            for (int k = 0; k < 4; k++)
                if (wallVerts.Contains(mesh.QuadIndices[q * 4 + k])) rimVerts.Add(mesh.QuadIndices[q * 4 + k]);
        }
        string FaceCat(int q)
        {
            if (wallFaces.Contains(q)) return "wall";
            int rim = 0, tint = 0;
            for (int k = 0; k < 4; k++)
            {
                int v = mesh.QuadIndices[q * 4 + k];
                if (rimVerts.Contains(v)) rim++;
                if (surgery.Tint[v * 3] < 0.99f) tint++;
            }
            if (rim >= 2) return "rim";
            if (tint >= 2) return "tinted";
            return "other";
        }
        // census of faces in the slab box at pose
        var census = new Dictionary<string, int>();
        for (int q = 0; q < mesh.QuadCount; q++)
        {
            if (mesh.QuadGroups[q] != "body") continue;
            double cx = 0, cy = 0, cz = 0;
            for (int k = 0; k < 4; k++)
            {
                int vi = mesh.QuadIndices[q * 4 + k];
                cx += posed[vi * 3]; cy += posed[vi * 3 + 1]; cz += posed[vi * 3 + 2];
            }
            cx /= 4; cy /= 4; cz /= 4;
            if (Math.Abs(cx - m.X) < 0.30 && cy > m.Y - 0.40 && cy < m.Y + 0.02 && cz > m.Z - 0.14)
            {
                string cat = FaceCat(q);
                census[cat] = census.TryGetValue(cat, out int n) ? n + 1 : 1;
            }
        }
        Console.WriteLine("slab-box face census: " + string.Join(", ", census.Select(kv => $"{kv.Key}={kv.Value}")));
        Console.WriteLine($"total candidates in mouth box: {cand.Count(c => c)}");
        // why are the 'other' slab faces not wall? dump their verts
        int dumped = 0;
        for (int q = 0; q < mesh.QuadCount && dumped < 5; q++)
        {
            if (mesh.QuadGroups[q] != "body" || FaceCat(q) != "other") continue;
            double cx = 0, cy = 0, cz = 0;
            for (int k = 0; k < 4; k++)
            {
                int vi = mesh.QuadIndices[q * 4 + k];
                cx += posed[vi * 3]; cy += posed[vi * 3 + 1]; cz += posed[vi * 3 + 2];
            }
            cx /= 4; cy /= 4; cz /= 4;
            if (!(Math.Abs(cx - m.X) < 0.30 && cy > m.Y - 0.40 && cy < m.Y - 0.05 && cz > m.Z - 0.14)) continue;
            dumped++;
            Console.WriteLine($"other face {q}: posed centroid rel mouth y {(cy - m.Y) * 100:F1} z {(cz - m.Z) * 100:F1} mm");
            for (int k = 0; k < 4; k++)
            {
                int vi = mesh.QuadIndices[q * 4 + k];
                Console.WriteLine($"   vert {vi}: cand={cand[vi]} neutral y {(pos0[vi * 3 + 1] - m.Y) * 100:F1} z {(pos0[vi * 3 + 2] - m.Z) * 100:F1} | posed y {(posed[vi * 3 + 1] - m.Y) * 100:F1} z {(posed[vi * 3 + 2] - m.Z) * 100:F1} | jawdelta ({(posed[vi * 3] - pos[vi * 3]) * 100:F1},{(posed[vi * 3 + 1] - pos[vi * 3 + 1]) * 100:F1},{(posed[vi * 3 + 2] - pos[vi * 3 + 2]) * 100:F1}) mm, jawW {ds.JawW[vi]:F2}");
            }
        }

        // build a categorized render mesh: one RenderMesh per category
        RenderMesh CatMesh(string cat)
        {
            var quads = new List<int>(); var groups = new List<string>();
            for (int q = 0; q < mesh.QuadCount; q++)
            {
                string g = mesh.QuadGroups[q];
                string c = g == "body" ? FaceCat(q) : g;
                if (c != cat) continue;
                for (int k = 0; k < 4; k++) quads.Add(mesh.QuadIndices[q * 4 + k]);
                groups.Add(c);
            }
            return new RenderMesh { Positions = posed, Uvs = mesh.Uvs, Quads = quads.ToArray(), Groups = groups.ToArray() };
        }
        FragMat6 Mat(string g) => g switch
        {
            "wall" => new FragMat6(null, (1.0, 0.1, 0.1), Roughness: 0.6, DoubleSided: true),
            "rim" => new FragMat6(null, (1.0, 0.55, 0.1), Roughness: 0.6, DoubleSided: true),
            "tinted" => new FragMat6(null, (0.55, 0.2, 0.8), Roughness: 0.6, DoubleSided: true),
            "helper-tongue" => new FragMat6(null, (0.15, 0.35, 1.0), Roughness: 0.5),
            "helper-upper-teeth" or "helper-lower-teeth" => new FragMat6(null, (0.92, 0.9, 0.85), Roughness: 0.3),
            "mouth-cavity" => new FragMat6(null, (0.1, 0.1, 0.1), Roughness: 0.9, DoubleSided: true),
            _ => new FragMat6(null, (0.45, 0.45, 0.5), Roughness: 0.7, DoubleSided: true),
        };
        var layers = new List<(RenderMesh, Func<string, FragMat6>)>();
        foreach (string cat in new[] { "wall", "rim", "tinted", "other", "helper-upper-teeth", "helper-lower-teeth", "helper-tongue" })
            layers.Add((CatMesh(cat), Mat));
        layers.Add((FacialExpr.MouthCavity(anchors, 1.0), Mat));
        var target = (m.X, m.Y - 0.06, m.Z);
        var img = Renderer6.Render(layers, frame, eve.Detail, 15, 640, 560, 1.05, target: target);
        img.SavePng(Path.Combine(outDir, "diag-category-jawopen.png"));
        Console.WriteLine("  wrote diag-category-jawopen.png (wall=red, rim=orange, tinted=purple, other=grey, tongue=blue)");
        Console.WriteLine("diag7g done");
    }
}
