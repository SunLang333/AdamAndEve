namespace MhSpike;

/// <summary>
/// Round-7 diagnostic, eighth pass (tiny): print the body vert rows
/// around the mouth contact line at the centre (|x - Mx| &lt; 0.06,
/// front region), sorted by y, so the jaw boost's top fade can be
/// placed between the upper- and lower-lip margin rows from data.
/// Also print the corner heights for comparison.
/// </summary>
public static class Diag7h
{
    private static (double X, double Y, double Z) V(float[] p, int i) => (p[i * 3], p[i * 3 + 1], p[i * 3 + 2]);

    public static void Run(string root, string assets)
    {
        TargetLib.Root = assets;
        var mesh = MhMesh.LoadObj(Path.Combine(assets, "mesh", "base.obj"));
        var eve = OurParams.Eve();
        var pos = OurParams.BuildPositions(mesh, eve);
        var frame = HeadFrame.Compute(mesh, pos);
        var anchors = FacialExpr.ComputeAnchors(mesh, pos, frame);
        var m = anchors.Mouth;
        Console.WriteLine($"mouth centre y {m.Y:F3}; corner L y {(anchors.CornerL.Y - m.Y) * 100:F1} mm, R y {(anchors.CornerR.Y - m.Y) * 100:F1} mm rel centre");
        var rows = new SortedDictionary<int, List<(double Z, int V)>>();
        for (int v = 0; v < mesh.VertexCount; v++)
        {
            if (anchors.VertGroup[v] != "body") continue;
            var p = V(pos, v);
            if (Math.Abs(p.X - m.X) > 0.06 || p.Z < m.Z - 0.06 || p.Y < m.Y - 0.10 || p.Y > m.Y + 0.10) continue;
            int key = (int)Math.Round((p.Y - m.Y) * 1000);
            if (!rows.TryGetValue(key, out var l)) rows[key] = l = new List<(double, int)>();
            l.Add((p.Z - m.Z, v));
        }
        foreach (var (yMm, l) in rows)
            Console.WriteLine($"  y {yMm / 10.0:F1} mm: {l.Count} verts, z rel mouth [{l.Min(t => t.Z) * 100:F1},{l.Max(t => t.Z) * 100:F1}] mm, ids {string.Join(",", l.Select(t => t.V).Take(8))}");
        // neighbour identity check for the two margin candidates
        var adj = new Dictionary<int, List<int>>();
        for (int q = 0; q < mesh.QuadCount; q++)
        {
            int[] idx = { mesh.QuadIndices[q * 4], mesh.QuadIndices[q * 4 + 1], mesh.QuadIndices[q * 4 + 2], mesh.QuadIndices[q * 4 + 3] };
            for (int k = 0; k < 4; k++)
            {
                int u = idx[k], w = idx[(k + 1) % 4];
                if (!adj.TryGetValue(u, out var l2)) adj[u] = l2 = new List<int>();
                if (!l2.Contains(w)) l2.Add(w);
                if (!adj.TryGetValue(w, out var l3)) adj[w] = l3 = new List<int>();
                if (!l3.Contains(u)) l3.Add(u);
            }
        }
        foreach (int probe in new[] { 494, 513, 512 })
        {
            var p0 = V(pos, probe);
            Console.WriteLine($"vert {probe} (y {(p0.Y - m.Y) * 100:F1}, z {(p0.Z - m.Z) * 100:F1}) neighbours:");
            foreach (int u in adj[probe])
            {
                var pu = V(pos, u);
                Console.WriteLine($"    {u}: y {(pu.Y - m.Y) * 100:F1} z {(pu.Z - m.Z) * 100:F1} x {(pu.X - m.X) * 100:F1} group {anchors.VertGroup[u]}");
            }
        }
        Console.WriteLine("diag7h done");
    }
}
