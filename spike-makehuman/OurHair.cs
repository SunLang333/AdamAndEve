namespace MhSpike;

/// <summary>
/// OUR parametric hair, generated from the morphed MH head at runtime — no
/// MakeHuman hair asset is used or needed. Structure follows the production
/// order the research note recorded (scalp cap first so skin never shows
/// through, then locks to break the silhouette), but the geometry is ours:
///   * cap  — the scalp region of the body mesh, offset along its normals;
///   * curtain — ribbons dropped from the cap's side/back boundary, length /
///     inward pull / per-lock tint all parameterised;
///   * bangs — a short drop from the front hairline when asked for.
/// The cap region thresholds live in one place (ScalpTest) because they were
/// tuned by looking at renders, like everything else in this project.
/// </summary>
public sealed record HairParams(double Length, double Thickness, (double R, double G, double B) Colour, double Bangs, int Seed)
{
    public static HairParams ShortDark(int seed) => new(0.22, 0.035, (0.030, 0.020, 0.012), 0.0, seed);
    public static HairParams LongDark(int seed) => new(2.05, 0.045, (0.035, 0.022, 0.013), 0.0, seed);
}

public static class OurHair
{
    public static RenderMesh Generate(MhMesh mesh, float[] pos, HeadFrame frame, HairParams hp)
    {
        var normals = HeadFrame.VertexNormals(mesh, pos, bodyOnly: true);
        int nv = mesh.VertexCount;

        // Which body vertices belong to each body quad (for region tests).
        var bodyQuads = new List<int>();
        for (int q = 0; q < mesh.QuadCount; q++)
            if (mesh.QuadGroups[q] == "body") bodyQuads.Add(q);

        bool Scalp(int v)
        {
            double x = pos[v * 3], y = pos[v * 3 + 1], z = pos[v * 3 + 2];
            double relY = y - frame.Centre.Y, relZ = z - frame.Centre.Z;
            if (y < frame.EyeY + 0.16) return false;                    // below the hairline band entirely
            if (relZ > 0.52 * frame.Radius && y < frame.EyeY + 0.52) return false; // face front below hairline
            if (relY < -0.30 * frame.Radius) return false;              // too low at the back (neck)
            return true;
        }

        var isScalp = new bool[nv];
        var scalpVerts = new HashSet<int>();
        foreach (int q in bodyQuads)
            for (int k = 0; k < 4; k++)
            {
                int v = mesh.QuadIndices[q * 4 + k];
                if (!isScalp[v] && Scalp(v)) { isScalp[v] = true; scalpVerts.Add(v); }
            }
        // Dilate the region by one quad ring (a quad with >=3 scalp vertices
        // becomes fully scalp). Without this the cap edge follows the raw
        // threshold staircase — visibly stepped at the temples in profile.
        for (int pass = 0; pass < 2; pass++)
            foreach (int q in bodyQuads)
            {
                var vs = new[] { mesh.QuadIndices[q * 4], mesh.QuadIndices[q * 4 + 1], mesh.QuadIndices[q * 4 + 2], mesh.QuadIndices[q * 4 + 3] };
                if (vs.Count(v => isScalp[v]) >= 3)
                    foreach (int v in vs) { isScalp[v] = true; scalpVerts.Add(v); }
            }

        // Boundary: scalp vertex sharing a body quad with a non-scalp vertex.
        var boundary = new HashSet<int>();
        foreach (int q in bodyQuads)
        {
            var vs = new[] { mesh.QuadIndices[q * 4], mesh.QuadIndices[q * 4 + 1], mesh.QuadIndices[q * 4 + 2], mesh.QuadIndices[q * 4 + 3] };
            if (vs.Any(v => isScalp[v]) && vs.Any(v => !isScalp[v]))
                foreach (int v in vs) if (isScalp[v]) boundary.Add(v);
        }

        var outPos = new List<float>();
        var outTint = new List<float>();
        var outQuads = new List<int>();
        var outGroups = new List<string>();
        var capIndex = new Dictionary<int, int>();

        int Emit(double x, double y, double z, double tint)
        {
            // VertexTint is a multiplier on the material colour in the renderer;
            // Emit stores the scalar per-lock tint, the colour itself is hp.Colour
            // applied as the material in Round2.
            outPos.Add((float)x); outPos.Add((float)y); outPos.Add((float)z);
            outTint.Add((float)tint); outTint.Add((float)tint); outTint.Add((float)tint);
            return outPos.Count / 3 - 1;
        }

        // --- Cap: body quads fully inside the scalp region, offset along normals.
        foreach (int q in bodyQuads)
        {
            var vs = new[] { mesh.QuadIndices[q * 4], mesh.QuadIndices[q * 4 + 1], mesh.QuadIndices[q * 4 + 2], mesh.QuadIndices[q * 4 + 3] };
            if (!vs.All(v => isScalp[v])) continue;
            var idx = new int[4];
            for (int k = 0; k < 4; k++)
            {
                int v = vs[k];
                if (!capIndex.TryGetValue(v, out int ei))
                {
                    double relY = pos[v * 3 + 1] - frame.Centre.Y;
                    double t = hp.Thickness * (0.75 + 0.55 * Math.Max(0, relY / frame.Radius));
                    ei = Emit(pos[v * 3] + normals[v * 3] * t,
                              pos[v * 3 + 1] + normals[v * 3 + 1] * t,
                              pos[v * 3 + 2] + normals[v * 3 + 2] * t, 1.0);
                    capIndex[v] = ei;
                }
                idx[k] = ei;
            }
            outQuads.AddRange(idx); outGroups.Add("our-hair");
        }

        // --- Curtain + bangs: ribbons from boundary columns.
        var cols = boundary
            .Select(v => (V: v, Ang: Math.Atan2(pos[v * 3] - frame.Centre.X, pos[v * 3 + 2] - frame.Centre.Z)))
            .OrderBy(c => c.Ang)
            .ToList();
        int segs = 5;
        var colPoints = new List<List<int>?>();
        for (int ci = 0; ci < cols.Count; ci++)
        {
            int v = cols[ci].V;
            double x = pos[v * 3], y = pos[v * 3 + 1], z = pos[v * 3 + 2];
            double relZ = z - frame.Centre.Z;
            bool front = relZ > 0.30 * frame.Radius;
            double len = front ? hp.Bangs * 0.38 : hp.Length;
            if (len <= 0.01) { colPoints.Add(null); continue; }
            double tintBase = 0.84 + 0.26 * ((Noise.Hash(ci, 7, 3, hp.Seed) & 0xFFFF) / 65535.0);
            var pts = new List<int>();
            int nseg = front ? 2 : segs;
            for (int k = 0; k <= nseg; k++)
            {
                double t = k / (double)nseg;
                double px = x + normals[v * 3] * 0.03;
                double py = y - len * t;
                double pz = z + normals[v * 3 + 2] * 0.03;
                if (!front)
                {
                    // Pull inward toward the head axis as it falls, so locks hug the neck/shoulders.
                    px = frame.Centre.X + (px - frame.Centre.X) * (1 - 0.10 * t);
                    pz = frame.Centre.Z + (pz - frame.Centre.Z) * (1 - 0.06 * t);
                }
                else pz += 0.05 * Math.Sin(t * Math.PI * 0.5); // bangs curve out over the forehead
                double tint = tintBase * (0.78 + 0.30 * t);   // roots darker, tips lighter
                pts.Add(Emit(px, py, pz, tint));
            }
            colPoints.Add(pts);
        }
        for (int ci = 0; ci + 1 < cols.Count; ci++)
        {
            var A = colPoints[ci]; var B = colPoints[ci + 1];
            if (A is null || B is null) continue;
            if (Math.Abs(cols[ci + 1].Ang - cols[ci].Ang) > 0.38) continue; // gap in the boundary loop
            int nseg = Math.Min(A.Count, B.Count) - 1;
            for (int k = 0; k < nseg; k++)
            {
                outQuads.AddRange(new[] { A[k], B[k], B[k + 1], A[k + 1] });
                outGroups.Add("our-hair");
            }
        }

        int nVerts = outPos.Count / 3;
        return new RenderMesh
        {
            Positions = outPos.ToArray(),
            Uvs = new float[nVerts * 2],
            Quads = outQuads.ToArray(),
            Groups = outGroups.ToArray(),
            VertexTint = outTint.ToArray(),
        };
    }
}
