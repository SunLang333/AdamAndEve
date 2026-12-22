namespace MhSpike;

/// <summary>
/// Round 7, target 2 — mouth-pocket surgery on the neutral mesh.
///
/// Diagnosis (Diag7/7b/7c/7d, see the round-7 NOTES chapter): the
/// pink curtain in the jaw-open close-up is NOT the deep pocket back
/// wall (that wall sits behind the teeth and is the natural cavity
/// lining — left alone). It is the shallow membrane that spans the
/// mouth slit just behind the lip plane (neutral z −10…0 mm rel
/// mouth), plus the shelf behind the upper lip. At neutral it is
/// hidden behind the closed lips; when the jaw field rotates the
/// lower face, the membrane's lower rows are dragged down while its
/// upper rows stay, and it stretches across the opening in front of
/// the teeth (teeth front −5.9 mm rel mouth).
///
/// Identification, two tests combined:
///   (a) posed-box test — body faces whose centroid lands inside the
///       opening box at jaw-open 1.0 under the round-6 driver
///       (FacialExpr6, frozen) — the faces that actually block the
///       sightline;
///   (b) interior test — of those faces, the wall is the ones with
///       >= 2 occlusion-candidate verts (PocketCandidates: another
///       body vert in front within lip-thickness range). The posed
///       box alone also catches cheek and lower-lip exterior faces
///       (75 of 208 carry <= 1 candidate vert), which must not be
///       touched; Diag7c rendered the bands separately to validate
///       the split. A raycast exterior test was tried first and
///       abandoned — the mesh's lip slit is a real few-mm gap, so
///       rays "see" the membrane through it and mark the wall as
///       exterior (first run: 116 of 208 misclassified, only 41
///       verts retracted, membrane survived).
///
/// Surgery (applied to the neutral positions, before anchors/drivers
/// are computed): wall verts shared with non-wall faces are the rim
/// and stay fixed. Free wall verts are retracted by a weight t from
/// their graph distance to the rim (0 at rim → 1 at ≥3 rings, C2
/// falloff): pushed back (−z) and split at the mouth line — rows
/// above it drift up-back (palate side), rows below drift down-back
/// (mouth-floor side) — so the membrane becomes a funnel bridging
/// the lip interior to the oral cavity instead of a drumhead across
/// the slit. Wall verts are tinted toward a dark mucosa colour with
/// the same weight t, so the funnel reads as mouth interior, not
/// skin. Teeth and tongue are not touched, and the closed-mouth
/// exterior is unchanged (the wall is invisible at neutral — verified
/// by render).
/// </summary>
public static class MouthSurgery
{
    private static (double X, double Y, double Z) V(float[] p, int i) => (p[i * 3], p[i * 3 + 1], p[i * 3 + 2]);
    private static double Quintic(double t) { t = Math.Clamp(t, 0, 1); return t * t * t * (t * (t * 6 - 15) + 10); }

    public sealed class Result
    {
        public required float[] Pos;          // surgeried neutral positions
        public required float[] Tint;         // per-vertex rgb multiplier (full mesh array)
        public required int WallFaces, RimVerts, FreeVerts;
        public required string Report;
    }

    /// <summary>Interior-vertex test (surgery machinery): a body vert
    /// in the mouth box is interior if it sits more than 2 mm behind
    /// the LOCAL FRONT HULL — the maximum z of any body vert within
    /// a 5 mm xy radius. Exterior verts are their own column's hull
    /// (difference ~0); the pocket membrane is behind the hull the
    /// neighbouring lip columns define.
    ///
    /// Two earlier tests failed on exactly the membrane's middle
    /// rows, and the failure is structural, not parametric: those
    /// rows face the mouth slit, so in their own (x, y) column they
    /// ARE the front surface — any same-column occlusion test
    /// (3 mm or 8 mm window) calls them exterior, and a raycast
    /// "sees" them through the slit gap and also calls them
    /// exterior. The category render (Diag7g) proved it: after two
    /// surgery iterations the slab's centre panel was still
    /// unclassified "other", flanked by correctly identified wall
    /// strips near the corners, where other surface does sit in
    /// front. Comparing against the hull of NEIGHBOURING columns
    /// is what separates the membrane from the lip front.</summary>
    public static bool[] PocketCandidates(MhMesh mesh, float[] pos, FacialExpr.Anchors a)
    {
        var m = a.Mouth;
        int n = mesh.VertexCount;
        var cells = new Dictionary<(int, int), double>();
        for (int v = 0; v < n; v++)
        {
            if (a.VertGroup[v] != "body") continue;
            var p = V(pos, v);
            var key = ((int)Math.Floor(p.X / 0.05), (int)Math.Floor(p.Y / 0.05));
            if (!cells.TryGetValue(key, out double z) || p.Z > z) cells[key] = p.Z;
        }
        double HullZ(double x, double y)
        {
            int cx = (int)Math.Floor(x / 0.05), cy = (int)Math.Floor(y / 0.05);
            double best = double.MinValue;
            for (int gx = cx - 1; gx <= cx + 1; gx++)
                for (int gy = cy - 1; gy <= cy + 1; gy++)
                    if (cells.TryGetValue((gx, gy), out double z) && z > best) best = z;
            return best;
        }
        var cand = new bool[n];
        for (int v = 0; v < n; v++)
        {
            if (a.VertGroup[v] != "body") continue;
            var p = V(pos, v);
            // x box tightened to 0.36 (from 0.50): the hull test
            // false-positives on the curved cheek surface lateral
            // to the mouth corners (the corner point is >2 mm ahead
            // of it), and those patches must stay exterior. The
            // membrane spans |x| < ~0.31, so nothing is lost.
            if (Math.Abs(p.X - m.X) > 0.36 || p.Y < m.Y - 0.38 || p.Y > m.Y + 0.30 || p.Z < m.Z - 0.65 || p.Z > m.Z - 0.008) continue;
            cand[v] = p.Z < HullZ(p.X, p.Y) - 0.02;
        }
        return cand;
    }


    public static Result Apply(MhMesh mesh, float[] neutral, FacialExpr.Anchors anchors6)
    {
        var m = anchors6.Mouth;
        // (a) posed-box test under the frozen round-6 driver
        var posed6 = FacialExpr6.Pose(mesh, neutral, FacialExpr6.ComputeAnchors(mesh, neutral,
            HeadFrame.Compute(mesh, neutral)), ("jaw-open", 1.0));
        var a6 = FacialExpr6.ComputeAnchors(mesh, neutral, HeadFrame.Compute(mesh, neutral));
        var upper = EyeFit.GroupVerts(mesh, "helper-upper-teeth");
        double teethFront = upper.Max(v => neutral[v * 3 + 2]);
        var blockers = new List<int>();
        for (int q = 0; q < mesh.QuadCount; q++)
        {
            if (mesh.QuadGroups[q] != "body") continue;
            double cx = 0, cy = 0, cz = 0;
            for (int k = 0; k < 4; k++)
            {
                var p = V(posed6, mesh.QuadIndices[q * 4 + k]);
                cx += p.X; cy += p.Y; cz += p.Z;
            }
            cx /= 4; cy /= 4; cz /= 4;
            if (Math.Abs(cx - a6.Mouth.X) < 0.34 && cy > a6.Mouth.Y - 0.30 && cy < a6.Mouth.Y + 0.10
                && cz > teethFront - 0.02 && cz < a6.Mouth.Z + 0.05)
                blockers.Add(q);
        }
        // (b) interior test; wall = blockers whose verts are mostly
        // interior (occluded) verts. This is the definition Diag7c
        // validated by rendering the bands separately: faces with
        // >= 2 candidate verts are the hidden wall/shelf/membrane;
        // faces with <= 1 are cheek and lip-front exterior that only
        // fall into the posed box. (A raycast exterior test was tried
        // and abandoned: the mesh's lip slit is a real few-mm gap, so
        // rays "see" the membrane through it and classify the wall
        // as exterior.)
        var candPre = PocketCandidates(mesh, neutral, anchors6);
        var wall = blockers.Where(q =>
        {
            int c = 0;
            for (int k = 0; k < 4; k++) if (candPre[mesh.QuadIndices[q * 4 + k]]) c++;
            return c >= 2;
        }).ToList();
        var wallSet = new HashSet<int>(wall);
        var wallVerts = new HashSet<int>();
        foreach (int q in wall) for (int k = 0; k < 4; k++) wallVerts.Add(mesh.QuadIndices[q * 4 + k]);
        var rim = new HashSet<int>();
        for (int q = 0; q < mesh.QuadCount; q++)
        {
            if (mesh.QuadGroups[q] != "body" || wallSet.Contains(q)) continue;
            for (int k = 0; k < 4; k++)
                if (wallVerts.Contains(mesh.QuadIndices[q * 4 + k])) rim.Add(mesh.QuadIndices[q * 4 + k]);
        }
        // free = wall verts not shared with any non-wall face (the
        // rim definition already protects every shared vert,
        // including the mouth-corner points).
        var free = new HashSet<int>(wallVerts);
        free.ExceptWith(rim);

        // graph distance from the rim, over wall-face edges
        var adj = new Dictionary<int, List<int>>();
        void AddEdge(int u, int v)
        {
            if (!adj.TryGetValue(u, out var l)) adj[u] = l = new List<int>();
            l.Add(v);
        }
        foreach (int q in wall)
        {
            int i0 = mesh.QuadIndices[q * 4], i1 = mesh.QuadIndices[q * 4 + 1],
                i2 = mesh.QuadIndices[q * 4 + 2], i3 = mesh.QuadIndices[q * 4 + 3];
            AddEdge(i0, i1); AddEdge(i1, i0); AddEdge(i1, i2); AddEdge(i2, i1);
            AddEdge(i2, i3); AddEdge(i3, i2); AddEdge(i3, i0); AddEdge(i0, i3);
        }
        var dist = new Dictionary<int, int>();
        var queue = new Queue<int>();
        foreach (int v in wallVerts)
            if (!free.Contains(v)) { dist[v] = 0; queue.Enqueue(v); }
        while (queue.Count > 0)
        {
            int u = queue.Dequeue();
            if (!adj.TryGetValue(u, out var l)) continue;
            foreach (int w in l)
                if (!dist.ContainsKey(w)) { dist[w] = dist[u] + 1; queue.Enqueue(w); }
        }

        // retraction: back + split at the mouth line, weighted by t
        var pos = (float[])neutral.Clone();
        var tint = new float[mesh.VertexCount * 3];
        for (int i = 0; i < mesh.VertexCount; i++) { tint[i * 3] = 1; tint[i * 3 + 1] = 1; tint[i * 3 + 2] = 1; }
        const double PushBack = 0.105;   // dm, for a full-weight vert in front of the target depth
        const double TargetZ = -0.125;   // dm rel mouth: deepest rows end ~12.5 mm behind the lip plane
        const double UpDrift = 0.038, DownDrift = 0.05, SplitBand = 0.028;
        foreach (int v in free)
        {
            double t = Quintic((dist.TryGetValue(v, out int d) ? d : 3) / 3.0);
            if (t <= 0) continue;
            var p = V(neutral, v);
            double rz = p.Z - m.Z, ry = p.Y - m.Y;
            double zNew = rz + t * Math.Min(0, TargetZ - rz) - (1 - t) * 0.0;
            // rows in front of the target also get the flat push so the funnel has depth even where rz > TargetZ is false
            zNew = Math.Min(zNew, rz - t * PushBack * 0.35);
            double s = Math.Clamp(ry / SplitBand, -1, 1);
            double dy = t * (s > 0 ? UpDrift * Quintic(s) : -DownDrift * Quintic(-s));
            pos[v * 3 + 1] = (float)(p.Y + dy);
            pos[v * 3 + 2] = (float)(m.Z + zNew);
            double dark = 0.88 * t;
            tint[v * 3] = (float)(1 - dark * (1 - 0.40));
            tint[v * 3 + 1] = (float)(1 - dark * (1 - 0.15));
            tint[v * 3 + 2] = (float)(1 - dark * (1 - 0.14));
        }
        // Mucosa tint for the whole pocket interior, not just the
        // retracted wall: the pocket's inner surface (floor, side
        // walls, back wall) samples the skin atlas, so untextured by
        // tint it reads as pink skin wherever the jaw exposes it —
        // the first round-7 run's "balloon" was exactly this surface
        // swinging down, lit like skin. The interior IS mucosa:
        // take the connected component of all-occlusion-candidate
        // faces that contains the wall, and tint its verts (below
        // the nose line) toward the same dark red, boundary verts at
        // half strength so the transition hides inside the mouth.
        var cand = candPre;
        var candFaces = new List<int>();
        for (int q = 0; q < mesh.QuadCount; q++)
        {
            if (mesh.QuadGroups[q] != "body") continue;
            bool all = true;
            for (int k = 0; k < 4; k++) if (!cand[mesh.QuadIndices[q * 4 + k]]) all = false;
            if (all) candFaces.Add(q);
        }
        var candFaceSet = new HashSet<int>(candFaces);
        var vertToCandFaces = new Dictionary<int, List<int>>();
        foreach (int q in candFaces)
            for (int k = 0; k < 4; k++)
            {
                int v = mesh.QuadIndices[q * 4 + k];
                if (!vertToCandFaces.TryGetValue(v, out var l)) vertToCandFaces[v] = l = new List<int>();
                l.Add(q);
            }
        var component = new HashSet<int>();
        var fq = new Queue<(int Face, int Level)>();
        foreach (int q in wall)
            if (candFaceSet.Contains(q) && component.Add(q)) fq.Enqueue((q, 0));
        // Ring limit: the pocket interior is 2-3 face-rings
        // around the wall. The exterior blotches the tinted
        // neutral renders showed (submandibular surface, visible
        // under the jaw corners) are geometrically INSIDE every
        // box guard tried (z, y, x) — they are only separable by
        // surface distance: the flood reaches them by exiting
        // through the mouth corner and travelling down the
        // outside, >= 5 rings. (Verified by A/B renders: wall
        // tint off = blotches stay; component tint off = clean.)
        while (fq.Count > 0)
        {
            var (f, level) = fq.Dequeue();
            if (level >= 3) continue;
            for (int k = 0; k < 4; k++)
                if (vertToCandFaces.TryGetValue(mesh.QuadIndices[f * 4 + k], out var l))
                    foreach (int g in l)
                        if (component.Add(g)) fq.Enqueue((g, level + 1));
        }
        var compVerts = new HashSet<int>();
        foreach (int q in component) for (int k = 0; k < 4; k++) compVerts.Add(mesh.QuadIndices[q * 4 + k]);
        int tintedInterior = 0;
        foreach (int v in compVerts)
        {
            var p = V(neutral, v);
            // box guard: the component must stay inside the mouth
            // interior. The z side is the operative one: the pocket
            // interior lies BEHIND the teeth plane (upper teeth
            // front ~ Mz - 5 mm), while the mouth-corner crease —
            // exterior skin that the hull test also flags as
            // candidate, and through which the component walked
            // onto both cheeks in the first tinted neutral render —
            // sits at Mz - 1..-5 mm. Guard at Mz - 7 mm.
            if (p.Y > m.Y + 0.08 || p.Y < m.Y - 0.24 || p.Z > m.Z - 0.07 || Math.Abs(p.X - m.X) > 0.24) continue;
            // Boundary verts (shared with non-component faces)
            // get NO tint: vertex colours interpolate across the
            // shared quads, and even at half strength the tint
            // bled through the fold onto both cheeks in the
            // neutral render (verified by A/B render with the
            // tint disabled). Only fully interior verts (every
            // face in the component) are tinted; the untinted
            // boundary ring sits at the mouth entrance, behind
            // the lips and teeth.
            bool boundary = false;
            for (int q = 0; q < mesh.QuadCount && !boundary; q++)
            {
                if (mesh.QuadGroups[q] != "body" || component.Contains(q)) continue;
                for (int k = 0; k < 4; k++) if (mesh.QuadIndices[q * 4 + k] == v) { boundary = true; break; }
            }
            if (boundary) continue;
            double dark = 0.88;
            float r = (float)(1 - dark * (1 - 0.40)), g = (float)(1 - dark * (1 - 0.15)), b = (float)(1 - dark * (1 - 0.14));
            if (r < tint[v * 3]) tint[v * 3] = r;
            if (g < tint[v * 3 + 1]) tint[v * 3 + 1] = g;
            if (b < tint[v * 3 + 2]) tint[v * 3 + 2] = b;
            tintedInterior++;
        }
        string report = $"wall faces {wall.Count} (of {blockers.Count} posed-box blockers; {blockers.Count - wall.Count} mostly-exterior, untouched), " +
                        $"rim verts {rim.Count}, free verts retracted {free.Count}, pocket component {component.Count} faces / {tintedInterior} verts mucosa-tinted";
        return new Result { Pos = pos, Tint = tint, WallFaces = wall.Count, RimVerts = rim.Count, FreeVerts = free.Count, Report = report };
    }
}
