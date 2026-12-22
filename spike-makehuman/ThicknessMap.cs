namespace MhSpike;

/// <summary>
/// Round 3: per-vertex local thickness of the head, for the SSS
/// transmission term. Method: from each body vertex in the head band, cast
/// a ray along −normal and take the nearest intersection with the head's
/// own triangles (Möller–Trumbore, triangles sharing the vertex excluded,
/// hits closer than 0.03 dm ignored as self-contact). Thin parts — ear
/// shells, nostril wings, lip edges — come out thin because the ray exits
/// the far side of the part quickly; cheeks and skull come out thick
/// because the ray crosses the whole head. Normalised by MaxT and clamped;
/// vertices outside the head band get 0 (no transmission on the torso).
/// This replaces round 2's situation where "thickness" did not exist at
/// all and the wrap term had to fake everything.
/// </summary>
public static class ThicknessMap
{
    public const double MaxT = 1.7;

    public static float[] Compute(MhMesh mesh, float[] pos, HeadFrame frame)
    {
        var normals = HeadFrame.VertexNormals(mesh, pos, bodyOnly: true);
        var thick = new float[mesh.VertexCount];

        // Region triangles: body quads near the head.
        double yMin = frame.Chin.Y - 0.35;
        var tris = new List<(int A, int B, int C)>();
        for (int q = 0; q < mesh.QuadCount; q++)
        {
            if (mesh.QuadGroups[q] != "body") continue;
            int a = mesh.QuadIndices[q * 4], b = mesh.QuadIndices[q * 4 + 1],
                c = mesh.QuadIndices[q * 4 + 2], d = mesh.QuadIndices[q * 4 + 3];
            double cy = (pos[a * 3 + 1] + pos[b * 3 + 1] + pos[c * 3 + 1] + pos[d * 3 + 1]) / 4;
            if (cy < yMin) continue;
            tris.Add((a, b, c)); tris.Add((a, c, d));
        }

        var bodyVerts = new HashSet<int>();
        foreach (var (a, b, c) in tris) { bodyVerts.Add(a); bodyVerts.Add(b); bodyVerts.Add(c); }

        int done = 0;
        foreach (int v in bodyVerts)
        {
            double ox = pos[v * 3], oy = pos[v * 3 + 1], oz = pos[v * 3 + 2];
            double dx = -normals[v * 3], dy = -normals[v * 3 + 1], dz = -normals[v * 3 + 2];
            double dl = Math.Sqrt(dx * dx + dy * dy + dz * dz);
            if (dl < 1e-9) continue;
            dx /= dl; dy /= dl; dz /= dl;
            double best = MaxT;
            foreach (var (a, b, c) in tris)
            {
                if (a == v || b == v || c == v) continue;
                double t = RayTri(ox, oy, oz, dx, dy, dz,
                    pos[a * 3], pos[a * 3 + 1], pos[a * 3 + 2],
                    pos[b * 3], pos[b * 3 + 1], pos[b * 3 + 2],
                    pos[c * 3], pos[c * 3 + 1], pos[c * 3 + 2]);
                if (t > 0.03 && t < best) best = t;
            }
            thick[v] = (float)Math.Clamp(best / MaxT, 0.04, 1.0);
            done++;
        }
        Console.WriteLine($"  thickness: {done} verts raycast against {tris.Count} tris");
        return thick;
    }

    private static double RayTri(double ox, double oy, double oz, double dx, double dy, double dz,
        double ax, double ay, double az, double bx, double by, double bz, double cx, double cy, double cz)
    {
        double e1x = bx - ax, e1y = by - ay, e1z = bz - az;
        double e2x = cx - ax, e2y = cy - ay, e2z = cz - az;
        double pvx = dy * e2z - dz * e2y, pvy = dz * e2x - dx * e2z, pvz = dx * e2y - dy * e2x;
        double det = e1x * pvx + e1y * pvy + e1z * pvz;
        if (Math.Abs(det) < 1e-12) return -1;
        double inv = 1.0 / det;
        double tvx = ox - ax, tvy = oy - ay, tvz = oz - az;
        double u = (tvx * pvx + tvy * pvy + tvz * pvz) * inv;
        if (u < -1e-9 || u > 1 + 1e-9) return -1;
        double qvx = tvy * e1z - tvz * e1y, qvy = tvz * e1x - tvx * e1z, qvz = tvx * e1y - tvy * e1x;
        double v = (dx * qvx + dy * qvy + dz * qvz) * inv;
        if (v < -1e-9 || u + v > 1 + 1e-9) return -1;
        return (e2x * qvx + e2y * qvy + e2z * qvz) * inv;
    }
}
