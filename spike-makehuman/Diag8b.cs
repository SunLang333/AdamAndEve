namespace MhSpike;

/// <summary>Round-8 probe 2: ASCII XZ scatter for selected height rows,
/// to identify what the wide rows near y 0..2 actually are.</summary>
public static class Diag8b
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

        foreach (double yc in new[] { -4.0, 0.5, 1.5, 3.0, 4.5 })
        {
            Console.WriteLine($"--- row y {yc:F1} (+-0.3), x right, z down-screen (front = +z = bottom) ---");
            int W = 61, H = 25;
            var grid = new int[W * H];
            for (int v = 0; v < mesh.VertexCount; v++)
            {
                if (!body[v] || Math.Abs(pos[v * 3 + 1] - yc) > 0.3) continue;
                int gx = (int)((pos[v * 3] + 6.0) / 12.0 * (W - 1));
                int gz = (int)((pos[v * 3 + 2] + 3.0) / 6.0 * (H - 1));
                if (gx >= 0 && gx < W && gz >= 0 && gz < H) grid[gz * W + gx]++;
            }
            for (int gz = 0; gz < H; gz++)
            {
                var line = new char[W];
                for (int gx = 0; gx < W; gx++)
                {
                    int n = grid[gz * W + gx];
                    line[gx] = n == 0 ? '.' : n < 3 ? ':' : n < 8 ? 'o' : '#';
                }
                Console.WriteLine(new string(line));
            }
        }
    }
}
