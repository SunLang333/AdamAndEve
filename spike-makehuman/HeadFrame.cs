namespace MhSpike;

/// <summary>
/// Head-local anchor frame derived from a morphed position array: head centre,
/// eye centres, nose tip, mouth centre, chin. Everything downstream that needs
/// to know "where the beard grows" or "where the cheeks are" works in this
/// frame instead of raw world coordinates, so it survives macro targets.
/// Units are MakeHuman decimetres throughout.
/// </summary>
public sealed class HeadFrame
{
    public required (double X, double Y, double Z) Centre;
    public required (double X, double Y, double Z) EyeL;
    public required (double X, double Y, double Z) EyeR;
    public required (double X, double Y, double Z) NoseTip;
    public required (double X, double Y, double Z) Mouth;
    public required (double X, double Y, double Z) Chin;
    public double EyeY => (EyeL.Y + EyeR.Y) / 2;
    public double Radius;

    public static HeadFrame Compute(MhMesh mesh, float[] pos)
    {
        // Body vertices by group.
        var body = new List<int>();
        var eyeL = new List<int>(); var eyeR = new List<int>();
        for (int q = 0; q < mesh.QuadCount; q++)
        {
            string g = mesh.QuadGroups[q];
            List<int>? bucket = g == "body" ? body : g == "helper-l-eye" ? eyeL : g == "helper-r-eye" ? eyeR : null;
            if (bucket is null) continue;
            for (int k = 0; k < 4; k++) bucket.Add(mesh.QuadIndices[q * 4 + k]);
        }
        (double, double, double) Centroid(List<int> vs)
        {
            double sx = 0, sy = 0, sz = 0; var seen = new HashSet<int>();
            foreach (int v in vs) if (seen.Add(v)) { sx += pos[v * 3]; sy += pos[v * 3 + 1]; sz += pos[v * 3 + 2]; }
            int n = seen.Count; return (sx / n, sy / n, sz / n);
        }
        var el = Centroid(eyeL); var er = Centroid(eyeR);
        double eyeY = (el.Item2 + er.Item2) / 2;

        // Head centre: centroid of body vertices above the neck line (as round 1).
        double sx = 0, sy = 0, sz = 0; int n = 0; var seenBody = new HashSet<int>();
        foreach (int v in body)
        {
            if (!seenBody.Add(v)) continue;
            if (pos[v * 3 + 1] > 6.55) { sx += pos[v * 3]; sy += pos[v * 3 + 1]; sz += pos[v * 3 + 2]; n++; }
        }
        var centre = (sx / n, sy / n, sz / n);

        // Nose tip: foremost body vertex in the band just below the eye line, near the midline.
        int noseV = -1; double bestZ = double.NegativeInfinity;
        var mouthCand = new List<int>();
        foreach (int v in seenBody)
        {
            double x = pos[v * 3], y = pos[v * 3 + 1], z = pos[v * 3 + 2];
            if (Math.Abs(x - centre.Item1) < 0.16 && y < eyeY - 0.05 && y > eyeY - 0.55 && z > bestZ) { bestZ = z; noseV = v; }
            if (Math.Abs(x - centre.Item1) < 0.30 && y < eyeY - 0.55 && y > eyeY - 1.05) mouthCand.Add(v);
        }
        // Mouth centre = centroid of the foremost third of mouth candidates.
        mouthCand.Sort((a, b) => pos[b * 3 + 2].CompareTo(pos[a * 3 + 2]));
        var mouth = Centroid(mouthCand.Take(Math.Max(8, mouthCand.Count / 3)).ToList());
        // Chin: lowest front vertex *inside the head band* below the mouth.
        // (Round-2 first run picked a toe: the search must stay below the mouth
        // and above eyeY-1.7, or the whole lower body qualifies.)
        int chinV = -1; double bestChin = double.PositiveInfinity;
        foreach (int v in seenBody)
        {
            double x = pos[v * 3], y = pos[v * 3 + 1], z = pos[v * 3 + 2];
            if (Math.Abs(x - centre.Item1) < 0.14 && z > centre.Item3 + 0.20 &&
                y < mouth.Item2 + 0.02 && y > eyeY - 1.7 && y < bestChin) { bestChin = y; chinV = v; }
        }
        var nose = (pos[noseV * 3], pos[noseV * 3 + 1], pos[noseV * 3 + 2]);
        var chin = (pos[chinV * 3], pos[chinV * 3 + 1], pos[chinV * 3 + 2]);

        // Radius: mean distance of head verts from centre (scale reference).
        double rd = 0; int rn = 0;
        foreach (int v in seenBody)
        {
            double y = pos[v * 3 + 1]; if (y <= 6.55) continue;
            double dx = pos[v * 3] - centre.Item1, dy = y - centre.Item2, dz = pos[v * 3 + 2] - centre.Item3;
            rd += Math.Sqrt(dx * dx + dy * dy + dz * dz); rn++;
        }
        return new HeadFrame
        {
            Centre = centre, EyeL = el, EyeR = er, NoseTip = nose, Mouth = mouth, Chin = chin,
            Radius = rd / rn,
        };
    }

    /// <summary>Area-weighted per-vertex normals for an arbitrary position array (body group only when bodyOnly).</summary>
    public static double[] VertexNormals(MhMesh mesh, float[] pos, bool bodyOnly)
    {
        var normals = new double[mesh.VertexCount * 3];
        for (int q = 0; q < mesh.QuadCount; q++)
        {
            if (bodyOnly && mesh.QuadGroups[q] != "body") continue;
            int a = mesh.QuadIndices[q * 4], b = mesh.QuadIndices[q * 4 + 1],
                c = mesh.QuadIndices[q * 4 + 2], d = mesh.QuadIndices[q * 4 + 3];
            AddTri(pos, normals, a, b, c); AddTri(pos, normals, a, c, d);
        }
        for (int v = 0; v < mesh.VertexCount; v++)
        {
            double len = Math.Sqrt(normals[v * 3] * normals[v * 3] + normals[v * 3 + 1] * normals[v * 3 + 1] + normals[v * 3 + 2] * normals[v * 3 + 2]);
            if (len > 1e-12) { normals[v * 3] /= len; normals[v * 3 + 1] /= len; normals[v * 3 + 2] /= len; }
        }
        return normals;
    }

    private static void AddTri(float[] pos, double[] normals, int a, int b, int c)
    {
        double ax = pos[a * 3], ay = pos[a * 3 + 1], az = pos[a * 3 + 2];
        double ux = pos[b * 3] - ax, uy = pos[b * 3 + 1] - ay, uz = pos[b * 3 + 2] - az;
        double vx = pos[c * 3] - ax, vy = pos[c * 3 + 1] - ay, vz = pos[c * 3 + 2] - az;
        double nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx;
        foreach (int v in new[] { a, b, c }) { normals[v * 3] += nx; normals[v * 3 + 1] += ny; normals[v * 3 + 2] += nz; }
    }
}
