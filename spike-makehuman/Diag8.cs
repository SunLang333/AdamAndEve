namespace MhSpike;

/// <summary>Round-8 probe: Eve torso cross-sections (all units dm).
/// Prints, per 0.25 dm height row: body-vert count, centroid (x,z),
/// mean/max radial distance from the row centroid axis, front-most z.
/// Used to place the chest / waist / hip landmarks from measurement,
/// not from eyeballing — the round-7 factor-10 lesson.</summary>
public static class Diag8
{
    public static void Run(string root, string assets)
    {
        TargetLib.Root = assets;
        var mesh = MhMesh.LoadObj(Path.Combine(assets, "mesh", "base.obj"));
        var pos = OurParams.BuildPositions(mesh, OurParams.Eve());

        var body = new bool[mesh.VertexCount];
        for (int q = 0; q < mesh.QuadCount; q++)
            if (mesh.QuadGroups[q] == "body")
                for (int k = 0; k < 4; k++) body[mesh.QuadIndices[q * 4 + k]] = true;

        double yMin = double.MaxValue, yMax = double.MinValue;
        for (int v = 0; v < mesh.VertexCount; v++)
            if (body[v]) { yMin = Math.Min(yMin, pos[v * 3 + 1]); yMax = Math.Max(yMax, pos[v * 3 + 1]); }
        Console.WriteLine($"body y range {yMin:F2} .. {yMax:F2} dm");

        int bodyCount = 0; for (int v = 0; v < mesh.VertexCount; v++) if (body[v]) bodyCount++;
        Console.WriteLine($"body verts {bodyCount} / {mesh.VertexCount}");
        for (double y0 = -8.25; y0 < 4.25; y0 += 0.25)
        {
            var rows = new List<int>();
            for (int v = 0; v < mesh.VertexCount; v++)
                if (body[v] && pos[v * 3 + 1] >= y0 && pos[v * 3 + 1] < y0 + 0.25) rows.Add(v);
            if (rows.Count < 8) continue;
            double xMin = rows.Min(v => (double)pos[v * 3]), xMax = rows.Max(v => (double)pos[v * 3]);
            var core = rows.Where(v => Math.Abs(pos[v * 3]) < 2.0).ToList();
            double coreR = core.Count > 4 ? core.Average(v => Math.Sqrt(Sq(pos[v * 3]) + Sq(pos[v * 3 + 2] - 0.1))) : 0;
            Console.WriteLine($"  [diag] y {y0:F2}: x [{xMin:F2}..{xMax:F2}] core|x|<2 n {core.Count} r~ {coreR:F3}");
            double cx = rows.Average(v => (double)pos[v * 3]);
            double cz = rows.Average(v => (double)pos[v * 3 + 2]);
            double rMean = rows.Average(v => Math.Sqrt(Sq(pos[v * 3] - cx) + Sq(pos[v * 3 + 2] - cz)));
            double rMax = rows.Max(v => Math.Sqrt(Sq(pos[v * 3] - cx) + Sq(pos[v * 3 + 2] - cz)));
            double zFront = rows.Max(v => (double)pos[v * 3 + 2]);
            double zBack = rows.Min(v => (double)pos[v * 3 + 2]);
            // front-only radius: verts with z > cz (front hemisphere)
            var front = rows.Where(v => pos[v * 3 + 2] > cz).ToList();
            double frMean = front.Count > 0 ? front.Average(v => Math.Sqrt(Sq(pos[v * 3] - cx) + Sq(pos[v * 3 + 2] - cz))) : 0;
            Console.WriteLine($"y {y0:F2}: n {rows.Count,4} c ({cx:F2},{cz:F2}) rMean {rMean:F3} rMax {rMax:F3} front {frMean:F3} z [{zBack:F2}..{zFront:F2}]");
        }
        static double Sq(double x) => x * x;
    }
}
