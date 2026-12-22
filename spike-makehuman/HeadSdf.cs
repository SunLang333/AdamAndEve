namespace MhSpike;

/// <summary>
/// Round 3: signed distance field over the morphed body mesh, restricted to
/// the head / neck / shoulder region the hair can reach. This is what the
/// strand simulator collides against — the "volume collision" the round-2
/// cap never had.
///
/// Construction (all our own code):
///   * narrow band: for every body triangle whose centroid falls inside the
///     grid bounds, rasterise exact point–triangle distances (Ericson's
///     closest-point) into every grid node within `Band` of the triangle's
///     bounding box, keeping the minimum;
///   * sign: band nodes are signed by the closest triangle's face normal
///     (sign of (node − closestPoint) · n); far nodes (|d| beyond the
///     band, where only the clamped ±Band matters) are signed by a flood
///     fill from the grid border. A probe test (head centre must sample
///     negative, above-crown positive) auto-flips the field if the mesh's
///     winding makes the normals point inward. Iteration 1 used flood
///     fill for ALL signs; the fill leaked through the open region bottom
///     where the torso exits the grid and marked the head interior as
///     outside — see the probe comment in Build.
/// Sampling is trilinear; the gradient is central differences of the grid,
/// which is all the collision projection needs (push out along ∇d until
/// d = the strand's layer offset).
/// </summary>
public sealed class HeadSdf
{
    public int Nx, Ny, Nz;
    public double Ox, Oy, Oz;      // grid origin (min corner)
    public double Cell;
    public double Band;
    private float[] _d = Array.Empty<float>();

    private int Idx(int x, int y, int z) => (z * Ny + y) * Nx + x;

    public static HeadSdf Build(MhMesh mesh, float[] pos, HeadFrame frame)
    {
        var sdf = new HeadSdf { Cell = 0.065, Band = 0.38 };
        double cx = frame.Centre.X, cy = frame.Centre.Y, cz = frame.Centre.Z;
        sdf.Ox = cx - 1.82; sdf.Oy = cy - 2.44; sdf.Oz = cz - 1.82;
        sdf.Nx = (int)Math.Ceiling(3.64 / sdf.Cell);
        sdf.Ny = (int)Math.Ceiling(4.36 / sdf.Cell);
        sdf.Nz = (int)Math.Ceiling(3.64 / sdf.Cell);
        int nx = sdf.Nx, ny = sdf.Ny, nz = sdf.Nz;
        var dist = new float[nx * ny * nz];
        Array.Fill(dist, float.PositiveInfinity);

        // Region triangles: body quads (both triangles) with centroid in bounds.
        // Each tri also carries its (unnormalised) face normal for band signs.
        var tris = new List<(double Ax, double Ay, double Az, double Bx, double By, double Bz, double Cx, double Cy, double Cz, double Nx, double Ny, double Nz)>();
        for (int q = 0; q < mesh.QuadCount; q++)
        {
            if (mesh.QuadGroups[q] != "body") continue;
            int a = mesh.QuadIndices[q * 4], b = mesh.QuadIndices[q * 4 + 1],
                c = mesh.QuadIndices[q * 4 + 2], d = mesh.QuadIndices[q * 4 + 3];
            AddTri(a, b, c); AddTri(a, c, d);
        }
        void AddTri(int a, int b, int c)
        {
            double ax = pos[a * 3], ay = pos[a * 3 + 1], az = pos[a * 3 + 2];
            double bx = pos[b * 3], by = pos[b * 3 + 1], bz = pos[b * 3 + 2];
            double cx2 = pos[c * 3], cy2 = pos[c * 3 + 1], cz2 = pos[c * 3 + 2];
            double mx = (ax + bx + cx2) / 3, my = (ay + by + cy2) / 3, mz = (az + bz + cz2) / 3;
            if (mx < sdf.Ox - 0.2 || mx > sdf.Ox + nx * sdf.Cell + 0.2 ||
                my < sdf.Oy - 0.2 || my > sdf.Oy + ny * sdf.Cell + 0.2 ||
                mz < sdf.Oz - 0.2 || mz > sdf.Oz + nz * sdf.Cell + 0.2) return;
            double ux = bx - ax, uy = by - ay, uz = bz - az;
            double vx = cx2 - ax, vy = cy2 - ay, vz = cz2 - az;
            tris.Add((ax, ay, az, bx, by, bz, cx2, cy2, cz2,
                      uy * vz - uz * vy, uz * vx - ux * vz, ux * vy - uy * vx));
        }

        // Narrow band: exact distances + closest points. The closest point
        // lets us sign band nodes from the closest triangle's normal:
        // sign = sign((node − closest) · faceNormal). Winding consistency
        // of the MH body mesh makes this coherent across the band; the
        // probe test below auto-flips the whole field if the convention
        // turns out inward.
        var closest = new float[dist.Length * 3];
        var bandSign = new float[dist.Length];
        double band = sdf.Band, cell = sdf.Cell;
        foreach (var t in tris)
        {
            double minx = Math.Min(t.Ax, Math.Min(t.Bx, t.Cx)) - band, maxx = Math.Max(t.Ax, Math.Max(t.Bx, t.Cx)) + band;
            double miny = Math.Min(t.Ay, Math.Min(t.By, t.Cy)) - band, maxy = Math.Max(t.Ay, Math.Max(t.By, t.Cy)) + band;
            double minz = Math.Min(t.Az, Math.Min(t.Bz, t.Cz)) - band, maxz = Math.Max(t.Az, Math.Max(t.Bz, t.Cz)) + band;
            int x0 = Math.Max(0, (int)Math.Floor((minx - sdf.Ox) / cell)), x1 = Math.Min(nx - 1, (int)Math.Ceiling((maxx - sdf.Ox) / cell));
            int y0 = Math.Max(0, (int)Math.Floor((miny - sdf.Oy) / cell)), y1 = Math.Min(ny - 1, (int)Math.Ceiling((maxy - sdf.Oy) / cell));
            int z0 = Math.Max(0, (int)Math.Floor((minz - sdf.Oz) / cell)), z1 = Math.Min(nz - 1, (int)Math.Ceiling((maxz - sdf.Oz) / cell));
            for (int z = z0; z <= z1; z++)
            for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                double px = sdf.Ox + x * cell, py = sdf.Oy + y * cell, pz = sdf.Oz + z * cell;
                var (d, qx, qy, qz) = PointTriClosest(px, py, pz, t);
                int i = sdf.Idx(x, y, z);
                if (d < dist[i])
                {
                    dist[i] = (float)d;
                    closest[i * 3] = (float)qx; closest[i * 3 + 1] = (float)qy; closest[i * 3 + 2] = (float)qz;
                    double s = (px - qx) * t.Nx + (py - qy) * t.Ny + (pz - qz) * t.Nz;
                    bandSign[i] = s >= 0 ? 1f : -1f;
                }
            }
        }

        // Sign by flood fill: BFS from all border nodes through nodes whose
        // distance is still > band*0.92 (definitely not near the surface).
        var outside = new bool[dist.Length];
        var queue = new Queue<int>();
        void Seed(int x, int y, int z)
        {
            int i = sdf.Idx(x, y, z);
            if (!outside[i] && dist[i] > band * 0.92) { outside[i] = true; queue.Enqueue(i); }
        }
        for (int x = 0; x < nx; x++) for (int y = 0; y < ny; y++) { Seed(x, y, 0); Seed(x, y, nz - 1); }
        for (int x = 0; x < nx; x++) for (int z = 0; z < nz; z++) { Seed(x, 0, z); Seed(x, ny - 1, z); }
        for (int y = 0; y < ny; y++) for (int z = 0; z < nz; z++) { Seed(0, y, z); Seed(nx - 1, y, z); }
        while (queue.Count > 0)
        {
            int i = queue.Dequeue();
            int z = i / (Ny0(nx, ny)); int rem = i % (Ny0(nx, ny)); int y = rem / nx; int x = rem % nx;
            void Visit(int xx, int yy, int zz)
            {
                if (xx < 0 || yy < 0 || zz < 0 || xx >= nx || yy >= ny || zz >= nz) return;
                int j = sdf.Idx(xx, yy, zz);
                if (!outside[j] && dist[j] > band * 0.92) { outside[j] = true; queue.Enqueue(j); }
            }
            Visit(x + 1, y, z); Visit(x - 1, y, z); Visit(x, y + 1, z); Visit(x, y - 1, z); Visit(x, y, z + 1); Visit(x, y, z - 1);
        }
        static int Ny0(int nx, int ny) => nx * ny;

        var signed = new float[dist.Length];
        for (int i = 0; i < dist.Length; i++)
        {
            double d = Math.Min(dist[i], band);
            // Band nodes take the closest-triangle-normal sign; far nodes
            // take the flood fill (only their clamped ±band matters).
            signed[i] = dist[i] <= band
                ? (float)(bandSign[i] * d)
                : (float)(outside[i] ? d : -d);
        }
        sdf._d = signed;

        // Probe test: the head centre must be inside (−), a point above the
        // crown must be outside (+). If both come out flipped, the mesh's
        // winding convention made the band normals point inward — flip the
        // whole field. (Round-3 iteration 1 used flood-fill-only signs and
        // the fill leaked in through the open bottom of the region where
        // the torso exits the grid, marking the head's interior "outside";
        // the collision then pushed strands INTO the skull and the sim
        // exploded. The probes exist so a sign error can never again pass
        // silently.)
        double probeIn = sdf.Sample(frame.Centre.X, frame.Centre.Y, frame.Centre.Z);
        double probeOut = sdf.Sample(frame.Centre.X, frame.Centre.Y + frame.Radius + 0.6, frame.Centre.Z);
        double probeSurf = sdf.Sample(frame.Centre.X, frame.Centre.Y + frame.Radius, frame.Centre.Z);
        if (probeIn > 0 && probeOut < 0)
        {
            for (int i = 0; i < signed.Length; i++) signed[i] = -signed[i];
            probeIn = -probeIn; probeOut = -probeOut; probeSurf = -probeSurf;
            Console.WriteLine("  sdf: probe detected inward normals — field flipped");
        }
        Console.WriteLine($"  sdf: grid {nx}x{ny}x{nz} cell {cell:F3} band {band:F2}, {tris.Count} region tris, probes in {probeIn:F3} / surf {probeSurf:F3} / out {probeOut:F3}");
        return sdf;
    }

    /// <summary>Trilinear signed distance. Outside the grid: +Band (free space).</summary>
    public double Sample(double x, double y, double z)
    {
        double gx = (x - Ox) / Cell, gy = (y - Oy) / Cell, gz = (z - Oz) / Cell;
        if (gx < 0 || gy < 0 || gz < 0 || gx > Nx - 1 || gy > Ny - 1 || gz > Nz - 1) return Band;
        int x0 = Math.Min((int)gx, Nx - 2), y0 = Math.Min((int)gy, Ny - 2), z0 = Math.Min((int)gz, Nz - 2);
        double fx = gx - x0, fy = gy - y0, fz = gz - z0;
        double v = 0;
        for (int dz = 0; dz <= 1; dz++)
        for (int dy = 0; dy <= 1; dy++)
        for (int dx = 0; dx <= 1; dx++)
        {
            double w = (dx == 0 ? 1 - fx : fx) * (dy == 0 ? 1 - fy : fy) * (dz == 0 ? 1 - fz : fz);
            v += _d[Idx(x0 + dx, y0 + dy, z0 + dz)] * w;
        }
        return v;
    }

    /// <summary>Normalised gradient (points away from the surface).</summary>
    public (double X, double Y, double Z) Gradient(double x, double y, double z)
    {
        double e = Cell;
        double gx = Sample(x + e, y, z) - Sample(x - e, y, z);
        double gy = Sample(x, y + e, z) - Sample(x, y - e, z);
        double gz = Sample(x, y, z + e) - Sample(x, y, z - e);
        double l = Math.Sqrt(gx * gx + gy * gy + gz * gz);
        return l < 1e-9 ? (0, 1, 0) : (gx / l, gy / l, gz / l);
    }

    /// <summary>Ericson closest point on triangle: returns distance and the closest point.</summary>
    private static (double D, double Qx, double Qy, double Qz) PointTriClosest(double px, double py, double pz,
        (double Ax, double Ay, double Az, double Bx, double By, double Bz, double Cx, double Cy, double Cz, double Nx, double Ny, double Nz) t)
    {
        double abx = t.Bx - t.Ax, aby = t.By - t.Ay, abz = t.Bz - t.Az;
        double acx = t.Cx - t.Ax, acy = t.Cy - t.Ay, acz = t.Cz - t.Az;
        double apx = px - t.Ax, apy = py - t.Ay, apz = pz - t.Az;
        double d1 = abx * apx + aby * apy + abz * apz;
        double d2 = acx * apx + acy * apy + acz * apz;
        double cx, cy, cz;
        if (d1 <= 0 && d2 <= 0) { cx = t.Ax; cy = t.Ay; cz = t.Az; }
        else
        {
            double bpx = px - t.Bx, bpy = py - t.By, bpz = pz - t.Bz;
            double d3 = abx * bpx + aby * bpy + abz * bpz;
            double d4 = acx * bpx + acy * bpy + acz * bpz;
            if (d3 >= 0 && d4 <= d3) { cx = t.Bx; cy = t.By; cz = t.Bz; }
            else
            {
                double vc = d1 * d4 - d3 * d2;
                if (vc <= 0 && d1 >= 0 && d3 <= 0)
                {
                    double v = d1 / (d1 - d3);
                    cx = t.Ax + v * abx; cy = t.Ay + v * aby; cz = t.Az + v * abz;
                }
                else
                {
                    double cpx = px - t.Cx, cpy = py - t.Cy, cpz = pz - t.Cz;
                    double d5 = abx * cpx + aby * cpy + abz * cpz;
                    double d6 = acx * cpx + acy * cpy + acz * cpz;
                    if (d6 >= 0 && d5 <= d6) { cx = t.Cx; cy = t.Cy; cz = t.Cz; }
                    else
                    {
                        double vb = d5 * d2 - d1 * d6;
                        if (vb <= 0 && d2 >= 0 && d6 <= 0)
                        {
                            double w = d2 / (d2 - d6);
                            cx = t.Ax + w * acx; cy = t.Ay + w * acy; cz = t.Az + w * acz;
                        }
                        else
                        {
                            double va = d3 * d6 - d5 * d4;
                            if (va <= 0 && (d4 - d3) >= 0 && (d5 - d6) >= 0)
                            {
                                double w = (d4 - d3) / ((d4 - d3) + (d5 - d6));
                                cx = t.Bx + w * (t.Cx - t.Bx); cy = t.By + w * (t.Cy - t.By); cz = t.Bz + w * (t.Cz - t.Bz);
                            }
                            else
                            {
                                double denom = 1.0 / (va + vb + vc);
                                double v = vb * denom, w = vc * denom;
                                cx = t.Ax + abx * v + acx * w; cy = t.Ay + aby * v + acy * w; cz = t.Az + abz * v + acz * w;
                            }
                        }
                    }
                }
            }
        }
        double dx = px - cx, dy = py - cy, dz = pz - cz;
        return (Math.Sqrt(dx * dx + dy * dy + dz * dz), cx, cy, cz);
    }
}
