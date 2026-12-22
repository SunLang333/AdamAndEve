namespace MhSpike;

/// <summary>Round-8 diagnostic: why is the settled skirt inside the
/// body while MinSdf reports positive? Prints (1) SDF sign map over
/// the thigh cross-section at y = −2.0, (2) probe samples at known
/// inside/outside points, (3) per-ring cloth stats after settle.</summary>
public static class Diag8d
{
    public static void Run(string root, string assets)
    {
        TargetLib.Root = assets;
        var mesh = MhMesh.LoadObj(Path.Combine(assets, "mesh", "base.obj"));
        var pos = OurParams.BuildPositions(mesh, OurParams.Eve());
        var sdf = BodySdf.Build(mesh, pos, (-3.0, -3.8, -2.2), (3.0, 1.3, 2.6), 0.08, 0.45, (0, -0.3, 0.35), "hips-legs");

        Console.WriteLine("--- SDF at y=-2.0 (x across -3..3, z rows +2.4 top .. -1.8 bottom; '-' inside, '+' outside, '0' near surface) ---");
        for (int iz = 0; iz < 22; iz++)
        {
            double z = 2.4 - iz * 0.2;
            var line = new char[61];
            for (int ix = 0; ix < 61; ix++)
            {
                double x = -3.0 + ix * 0.1;
                double d = sdf.Sample(x, -2.0, z);
                line[ix] = d < -0.06 ? '-' : d > 0.06 ? '+' : '0';
            }
            Console.WriteLine(new string(line));
        }
        foreach (var (px, py, pz, what) in new[]
        {
            (0.95, -2.0, 0.3, "inside right thigh"),
            (-0.95, -2.0, 0.3, "inside left thigh"),
            (0.0, -2.0, 0.3, "between legs"),
            (2.5, -2.0, 0.3, "outside silhouette"),
            (0.0, -0.3, 0.35, "pelvis centre (build probe)"),
            (0.0, 0.62, 1.4, "just in front of waistband"),
            (0.0, 0.62, 0.3, "inside pelvis at waistband height"),
        })
            Console.WriteLine($"  sdf({px:F2},{py:F2},{pz:F2}) [{what}] = {sdf.Sample(px, py, pz):F3}");

        var torso = BodySdf.Build(mesh, pos, (-2.7, 0.1, -2.0), (2.7, 4.5, 2.5), 0.07, 0.42, (0, 2.0, 0.35), "torso");
        foreach (var (px, py, pz, what) in new[]
        {
            (0.0, 2.0, 0.35, "inside waist (torso probe)"),
            (0.0, 1.45, 0.40, "inside belly"),
            (0.0, 3.35, 1.00, "inside chest"),
            (0.0, 2.0, 2.20, "in front of torso"),
            (0.0, 2.0, -1.20, "behind torso"),
            (1.8, 1.45, 0.40, "beside belly"),
        })
            Console.WriteLine($"  torso sdf({px:F2},{py:F2},{pz:F2}) [{what}] = {torso.Sample(px, py, pz):F3}");

        var cloth = ClothSim.Build(mesh, pos, sdf);
        Console.WriteLine("  " + cloth.Report);
        for (int s = 0; s < 120; s++) cloth.Step(1.0 / 120, 10);
        Console.WriteLine("--- cloth rings after 1.0 s settle (local frame, theta=0) ---");
        for (int j = 0; j < ClothSim.Rings; j++)
        {
            double rMin = double.MaxValue, rMax = 0, yMin = double.MaxValue, yMax = double.MinValue;
            for (int s2 = 0; s2 < ClothSim.Segs; s2++)
            {
                int i = j * ClothSim.Segs + s2;
                double x = cloth.Pos[i * 3], y = cloth.Pos[i * 3 + 1], z = cloth.Pos[i * 3 + 2];
                double r = Math.Sqrt(x * x + (z - ClothSim.AxisZ) * (z - ClothSim.AxisZ));
                rMin = Math.Min(rMin, r); rMax = Math.Max(rMax, r);
                yMin = Math.Min(yMin, y); yMax = Math.Max(yMax, y);
            }
            Console.WriteLine($"  ring {j}: radius [{rMin:F2}..{rMax:F2}]  y [{yMin:F2}..{yMax:F2}]");
        }
        Console.WriteLine($"  minSdf {cloth.MinSdf():F3}");
        Console.WriteLine("--- rings 0-2: per-segment sdf (local frame) ---");
        for (int j = 0; j < 3; j++)
        {
            var parts = new List<string>();
            for (int s2 = 0; s2 < ClothSim.Segs; s2 += 4)
            {
                int i = j * ClothSim.Segs + s2;
                double x = cloth.Pos[i * 3], y = cloth.Pos[i * 3 + 1], z = cloth.Pos[i * 3 + 2];
                double ang = Math.Atan2(x, z - ClothSim.AxisZ) * 180 / Math.PI;
                parts.Add($"{ang:F0}°:{sdf.Sample(x, y, z):F2}");
            }
            Console.WriteLine($"  ring {j}: " + string.Join(" ", parts));
        }
        Console.WriteLine("--- body true radial extent at y=0.62 vs ring-0 radius, per angle (from (0, AxisZ)) ---");
        for (int s2 = 0; s2 < ClothSim.Segs; s2 += 4)
        {
            int i = s2;
            double cx = cloth.Pos[i * 3], cz = cloth.Pos[i * 3 + 2];
            double ringR = Math.Sqrt(cx * cx + (cz - ClothSim.AxisZ) * (cz - ClothSim.AxisZ));
            double dx = cx / ringR, dz = (cz - ClothSim.AxisZ) / ringR;
            double bodyR = 0;
            for (int v = 0; v < mesh.VertexCount; v++)
            {
                double vx = pos[v * 3], vy = pos[v * 3 + 1], vz = pos[v * 3 + 2];
                if (Math.Abs(vy - 0.62) > 0.07) continue;
                double rx = vx, rz = vz - ClothSim.AxisZ;
                double rl = Math.Sqrt(rx * rx + rz * rz);
                if (rl < 1e-6) continue;
                double cos = (rx * dx + rz * dz) / rl;
                if (cos > 0.995) bodyR = Math.Max(bodyR, rl);
            }
            double ang = Math.Atan2(cx, cz - ClothSim.AxisZ) * 180 / Math.PI;
            Console.WriteLine($"  ang {ang:F0}°: ringR {ringR:F2}  bodyR {bodyR:F2}  margin {ringR - bodyR:F2}");
        }
    }
}
