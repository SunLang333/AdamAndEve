namespace MhSpike;

/// <summary>Round-8 probe 3: torso-only rows (|x| &lt; 2.0 dm excludes the
/// arms, whose cross-sections sit at |x| &gt; 3 in this height range).
/// Landmarks for the soft-tissue bands and the skirt waistline.</summary>
public static class Diag8c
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

        for (double y0 = -1.0; y0 < 4.75; y0 += 0.25)
        {
            var rows = new List<int>();
            for (int v = 0; v < mesh.VertexCount; v++)
                if (body[v] && Math.Abs(pos[v * 3]) < 2.0 && pos[v * 3 + 1] >= y0 && pos[v * 3 + 1] < y0 + 0.25) rows.Add(v);
            if (rows.Count < 8) continue;
            double cz = rows.Average(v => (double)pos[v * 3 + 2]);
            double rMean = rows.Average(v => Math.Sqrt(Sq(pos[v * 3]) + Sq(pos[v * 3 + 2] - cz)));
            double rMax = rows.Max(v => Math.Sqrt(Sq(pos[v * 3]) + Sq(pos[v * 3 + 2] - cz)));
            double zFront = rows.Max(v => (double)pos[v * 3 + 2]);
            double zBack = rows.Min(v => (double)pos[v * 3 + 2]);
            double xHalf = rows.Max(v => Math.Abs((double)pos[v * 3]));
            Console.WriteLine($"y {y0:F2}: n {rows.Count,4} cz {cz:F2} rMean {rMean:F3} rMax {rMax:F3} xHalf {xHalf:F2} z [{zBack:F2}..{zFront:F2}]");
        }
        static double Sq(double x) => x * x;
    }
}
