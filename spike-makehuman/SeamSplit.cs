namespace MhSpike;

/// <summary>
/// Round 9 — UV seam repair (the actual ankle-band fix).
///
/// Root cause, found by the Diag9/Diag9b experiment chain (region
/// paints + vertex-tint classification; see NOTES round 9):
/// MhMesh.LoadObj collapses UVs to one per position vertex ("first
/// vt wins"), but base.obj declares 2,262 vertices with more than
/// one vt — the UV seams. A collapsed seam vertex forces the quads
/// on one side of the seam to interpolate UVs across the atlas to
/// the other island. At the ankles the two islands (foot at
/// u ≈ 0.03–0.18 / 0.22–0.36, leg at u ≈ 0.50–0.64) are separated by
/// unpainted background and a flat pale strip, so the seam ring
/// renders as a pale strap with a stepped outline — the "ankle
/// band" that three texture-side fixes (coverage padding,
/// colour-mask padding, erosion padding) could not touch, because
/// the sampled texels were never the problem.
///
/// This rebuilds a RenderMesh over (vertex, corner-UV) pairs: every
/// quad corner gets the UV the OBJ actually declares for it
/// (MhMesh.QuadCornerUvs), vertices are split where their corners
/// disagree, and per-vertex attribute arrays already attached to
/// the mesh (tint / thickness / curvature / alpha) are expanded
/// through the split. Positions are shared by construction, so
/// geometry, morphs and world-space masks are unaffected; only UV
/// interpolation changes. The seam itself becomes a coincident
/// edge where each side samples its own island — the standard
/// hard-UV-seam behaviour.
/// </summary>
public static class SeamSplit
{
    public static RenderMesh Apply(RenderMesh rm, MhMesh mesh, Func<string, bool> keep)
    {
        // The RenderMesh's quads must be exactly the kept mesh quads,
        // in order (RenderMesh.FromMh preserves order).
        var kept = new List<int>();
        for (int q = 0; q < mesh.QuadCount; q++)
            if (keep(mesh.QuadGroups[q])) kept.Add(q);
        if (kept.Count != rm.QuadCount)
            throw new InvalidOperationException(
                $"SeamSplit: kept mesh quads {kept.Count} != render quads {rm.QuadCount}");

        var keyToIdx = new Dictionary<(int Vert, float U, float V), int>();
        var newPos = new List<float>();
        var newUv = new List<float>();
        var srcMap = new List<int>();
        var newQuads = new int[rm.QuadCount * 4];
        for (int i = 0; i < rm.QuadCount; i++)
        {
            int mq = kept[i];
            for (int k = 0; k < 4; k++)
            {
                int v = rm.Quads[i * 4 + k];
                float cu = mesh.QuadCornerUvs[(mq * 4 + k) * 2];
                float cv = mesh.QuadCornerUvs[(mq * 4 + k) * 2 + 1];
                var key = (v, cu, cv);
                if (!keyToIdx.TryGetValue(key, out int ni))
                {
                    ni = newPos.Count / 3;
                    keyToIdx[key] = ni;
                    newPos.Add(rm.Positions[v * 3]);
                    newPos.Add(rm.Positions[v * 3 + 1]);
                    newPos.Add(rm.Positions[v * 3 + 2]);
                    newUv.Add(cu); newUv.Add(cv);
                    srcMap.Add(v);
                }
                newQuads[i * 4 + k] = ni;
            }
        }

        // Smooth normals computed on the UNSPLIT topology (same
        // accumulation the renderer performs), carried across the
        // split: without this, duplicated seam verts average only
        // their own side's faces and every UV seam becomes a
        // shading seam (visible as stepped facets on the forehead,
        // whose island boundary crosses it).
        var srcNormals = new double[rm.VertexCount * 3];
        var rp = rm.Positions;
        (double X, double Y, double Z) P(int v) => (rp[v * 3], rp[v * 3 + 1], rp[v * 3 + 2]);
        for (int q = 0; q < rm.QuadCount; q++)
        {
            int a = rm.Quads[q * 4], b = rm.Quads[q * 4 + 1], c = rm.Quads[q * 4 + 2], d = rm.Quads[q * 4 + 3];
            foreach (var (t0, t1, t2) in new[] { (a, b, c), (a, c, d) })
            {
                var p0 = P(t0); var p1 = P(t1); var p2 = P(t2);
                double ux = p1.X - p0.X, uy = p1.Y - p0.Y, uz = p1.Z - p0.Z;
                double vx = p2.X - p0.X, vy = p2.Y - p0.Y, vz = p2.Z - p0.Z;
                double nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx;
                foreach (int v in new[] { t0, t1, t2 })
                {
                    srcNormals[v * 3] += nx; srcNormals[v * 3 + 1] += ny; srcNormals[v * 3 + 2] += nz;
                }
            }
        }
        for (int v = 0; v < rm.VertexCount; v++)
        {
            double len = Math.Sqrt(srcNormals[v * 3] * srcNormals[v * 3] + srcNormals[v * 3 + 1] * srcNormals[v * 3 + 1] + srcNormals[v * 3 + 2] * srcNormals[v * 3 + 2]);
            if (len > 1e-12) { srcNormals[v * 3] /= len; srcNormals[v * 3 + 1] /= len; srcNormals[v * 3 + 2] /= len; }
        }
        var newNormals = new float[srcMap.Count * 3];
        for (int i = 0; i < srcMap.Count; i++)
            for (int k = 0; k < 3; k++)
                newNormals[i * 3 + k] = (float)srcNormals[srcMap[i] * 3 + k];

        float[]? Expand(float[]? src, int stride) => src is null ? null : ExpandArr(src, srcMap, stride);
        var outMesh = new RenderMesh
        {
            Positions = newPos.ToArray(),
            Uvs = newUv.ToArray(),
            Quads = newQuads,
            Groups = rm.Groups,
            VertexTint = Expand(rm.VertexTint, 3),
            VertexScalar = Expand(rm.VertexScalar, 1),
            VertexScalar2 = Expand(rm.VertexScalar2, 1),
            VertexAlpha = Expand(rm.VertexAlpha, 1),
            VertexDir = rm.VertexDir,
            Normals = newNormals,
        };
        int splitSources = srcMap.GroupBy(x => x).Count(g => g.Count() > 1);
        Console.WriteLine($"  seam split: {srcMap.Count} render verts, {splitSources} source verts split at UV seams");
        return outMesh;
    }

    private static float[] ExpandArr(float[] src, List<int> srcMap, int stride)
    {
        var outArr = new float[srcMap.Count * stride];
        for (int i = 0; i < srcMap.Count; i++)
            for (int k = 0; k < stride; k++)
                outArr[i * stride + k] = src[srcMap[i] * stride + k];
        return outArr;
    }
}
