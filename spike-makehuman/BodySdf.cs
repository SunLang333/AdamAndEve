namespace MhSpike;

/// <summary>
/// Round 8: signed distance field over an arbitrary region of the body
/// mesh — HeadSdf's construction (narrow band of exact point–triangle
/// distances signed by the closest triangle's normal, ray-parity
/// signs for the far field, probe-based normal-orientation fix) with the
/// head-specific bounds replaced by caller-supplied bounds and probe
/// points. Used twice: a torso field as the soft tissue's depth floor,
/// and a hips/legs field as the skirt's collision body.
///
/// Sampling is in the mesh's neutral (body-local) frame; callers whose
/// body moves rigidly transform world points into the local frame
/// before sampling (Round8 does this for the turntable / drop moves).
/// All units dm.
/// </summary>
public sealed class BodySdf
{
    public int Nx, Ny, Nz;
    public double Ox, Oy, Oz;
    public double Cell;
    public double Band;
    private float[] _d = Array.Empty<float>();

    private int Idx(int x, int y, int z) => (z * Ny + y) * Nx + x;

    public static BodySdf Build(MhMesh mesh, float[] pos,
        (double X, double Y, double Z) min, (double X, double Y, double Z) max,
        double cell, double band, (double X, double Y, double Z) insideProbe, string tag)
    {
        var sdf = new BodySdf { Cell = cell, Band = band, Ox = min.X, Oy = min.Y, Oz = min.Z };
        sdf.Nx = (int)Math.Ceiling((max.X - min.X) / cell);
        sdf.Ny = (int)Math.Ceiling((max.Y - min.Y) / cell);
        sdf.Nz = (int)Math.Ceiling((max.Z - min.Z) / cell);
        int nx = sdf.Nx, ny = sdf.Ny, nz = sdf.Nz;
        var dist = new float[nx * ny * nz];
        Array.Fill(dist, float.PositiveInfinity);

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
            if (mx < min.X - 0.2 || mx > max.X + 0.2 || my < min.Y - 0.2 || my > max.Y + 0.2 ||
                mz < min.Z - 0.2 || mz > max.Z + 0.2) return;
            double ux = bx - ax, uy = by - ay, uz = bz - az;
            double vx = cx2 - ax, vy = cy2 - ay, vz = cz2 - az;
            tris.Add((ax, ay, az, bx, by, bz, cx2, cy2, cz2,
                      uy * vz - uz * vy, uz * vx - ux * vz, ux * vy - uy * vx));
        }

        var closest = new float[dist.Length * 3];
        var bandSign = new float[dist.Length];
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

        // Sign, part 1 — normal orientation. MH winding makes face
        // normals point inward, which inverts the raw band signs.
        // Detect it from the probe and the closest surface point: if
        // that triangle's normal points TOWARD the known-inside probe,
        // the normals are inward and the band signs flip. Only the
        // band signs — round 8's first cut flipped the whole field on
        // the probe sample (the probe lives in the band), inverting a
        // far field that was already correct, and a border flood fill
        // additionally leaked into the torso through the openings
        // where the surface exits the grid. Both are gone now.
        double probeD = double.MaxValue, pqx = 0, pqy = 0, pqz = 0, pnx = 0, pny = 0, pnz = 0;
        foreach (var t in tris)
        {
            var (d, qx, qy, qz) = PointTriClosest(insideProbe.X, insideProbe.Y, insideProbe.Z, t);
            if (d < probeD) { probeD = d; pqx = qx; pqy = qy; pqz = qz; pnx = t.Nx; pny = t.Ny; pnz = t.Nz; }
        }
        double bandFlip = (insideProbe.X - pqx) * pnx + (insideProbe.Y - pqy) * pny + (insideProbe.Z - pqz) * pnz > 0 ? -1 : 1;

        // Sign, part 2 — far field by ray parity, majority vote over
        // the three axis directions: a node is inside along an axis
        // iff the ray crosses the surface an odd number of times.
        // Independent of normals, and a ray cannot leak through
        // grid-boundary openings the way a flood fill can. A single
        // axis still fails where the region cut opens the surface
        // (an upward ray from inside the pelvis exits through the
        // waist cut and counts zero crossings) — the sideways rays
        // cross closed side walls there, so the majority is right.
        // Near the surface (|d| <= band) the band sign rules.
        var parity = new sbyte[3][];
        for (int axis = 0; axis < 3; axis++) parity[axis] = AxisParity(axis);
        sbyte[] AxisParity(int axis)
        {
            // (A,U,V) as xyz component indices per ray axis:
            // axis 0: A=x,U=y,V=z · axis 1: A=y,U=x,V=z · axis 2: A=z,U=y,V=x
            int cA = axis, cU = axis == 1 ? 0 : 1, cV = axis == 2 ? 0 : 2;
            int nA = cA == 0 ? nx : cA == 1 ? ny : nz;
            int nU = cU == 0 ? nx : cU == 1 ? ny : nz;
            int nV = cV == 0 ? nx : cV == 1 ? ny : nz;
            double oA = cA == 0 ? sdf.Ox : cA == 1 ? sdf.Oy : sdf.Oz;
            double oU = cU == 0 ? sdf.Ox : cU == 1 ? sdf.Oy : sdf.Oz;
            double oV = cV == 0 ? sdf.Ox : cV == 1 ? sdf.Oy : sdf.Oz;
            double Get(int t, int k, int comp)
            {
                var tr = tris[t];
                return k == 0 ? (comp == 0 ? tr.Ax : comp == 1 ? tr.Ay : tr.Az)
                     : k == 1 ? (comp == 0 ? tr.Bx : comp == 1 ? tr.By : tr.Bz)
                     : (comp == 0 ? tr.Cx : comp == 1 ? tr.Cy : tr.Cz);
            }
            var cols = new List<int>[nU * nV];
            for (int i = 0; i < cols.Length; i++) cols[i] = new List<int>();
            for (int t = 0; t < tris.Count; t++)
            {
                double au = Get(t, 0, cU), av = Get(t, 0, cV);
                double bu = Get(t, 1, cU), bv = Get(t, 1, cV);
                double cu = Get(t, 2, cU), cv = Get(t, 2, cV);
                int iu0 = Math.Clamp((int)Math.Floor((Math.Min(au, Math.Min(bu, cu)) - oU) / cell), 0, nU - 1);
                int iu1 = Math.Clamp((int)Math.Floor((Math.Max(au, Math.Max(bu, cu)) - oU) / cell), 0, nU - 1);
                int iv0 = Math.Clamp((int)Math.Floor((Math.Min(av, Math.Min(bv, cv)) - oV) / cell), 0, nV - 1);
                int iv1 = Math.Clamp((int)Math.Floor((Math.Max(av, Math.Max(bv, cv)) - oV) / cell), 0, nV - 1);
                for (int iv = iv0; iv <= iv1; iv++)
                for (int iu = iu0; iu <= iu1; iu++)
                    cols[iu + iv * nU].Add(t);
            }
            var result = new sbyte[dist.Length];
            var cross = new List<double>();
            for (int iv = 0; iv < nV; iv++)
            for (int iu = 0; iu < nU; iu++)
            {
                double pu = oU + iu * cell, pv = oV + iv * cell;
                cross.Clear();
                foreach (int ti in cols[iu + iv * nU])
                {
                    double au = Get(ti, 0, cU), av = Get(ti, 0, cV), aa = Get(ti, 0, cA);
                    double e0u = Get(ti, 1, cU) - au, e0v = Get(ti, 1, cV) - av;
                    double e1u = Get(ti, 2, cU) - au, e1v = Get(ti, 2, cV) - av;
                    double qu = pu - au, qv = pv - av;
                    double den = e0u * e1v - e1u * e0v;
                    if (Math.Abs(den) < 1e-12) continue;
                    double u = (qu * e1v - e1u * qv) / den;
                    double w = (e0u * qv - qu * e0v) / den;
                    if (u < 0 || w < 0 || u + w > 1) continue;
                    cross.Add(aa + u * (Get(ti, 1, cA) - aa) + w * (Get(ti, 2, cA) - aa));
                }
                for (int ia = 0; ia < nA; ia++)
                {
                    double a = oA + ia * cell;
                    int above = 0;
                    foreach (double ca in cross) if (ca > a) above++;
                    int ix = cA == 0 ? ia : cU == 0 ? iu : iv;
                    int iy = cA == 1 ? ia : cU == 1 ? iu : iv;
                    int iz = cA == 2 ? ia : cU == 2 ? iu : iv;
                    result[sdf.Idx(ix, iy, iz)] = (sbyte)(above % 2 == 1 ? -1 : 1);
                }
            }
            return result;
        }
        var signed = new float[dist.Length];
        for (int i = 0; i < dist.Length; i++)
        {
            double d = Math.Min(dist[i], band);
            if (dist[i] <= band) signed[i] = (float)(bandFlip * bandSign[i] * d);
            else
            {
                int vote = parity[0][i] + parity[1][i] + parity[2][i];
                signed[i] = (float)((vote < 0 ? -1 : 1) * d);
            }
        }
        sdf._d = signed;

        // Verification only (no blind flip): the probe must now
        // sample negative; the band orientation is reported.
        double probeIn = sdf.Sample(insideProbe.X, insideProbe.Y, insideProbe.Z);
        if (probeIn > 0) Console.WriteLine($"  sdf[{tag}]: WARNING probe samples positive ({probeIn:F3}) after orientation fix");
        if (bandFlip < 0) Console.WriteLine($"  sdf[{tag}]: inward normals detected — band signs flipped (far field is ray parity, unaffected)");
        Console.WriteLine($"  sdf[{tag}]: grid {nx}x{ny}x{nz} cell {cell:F3} band {band:F2}, {tris.Count} region tris, probeIn {probeIn:F3}");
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

    /// <summary>Ericson closest point on triangle (same routine as HeadSdf).</summary>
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
