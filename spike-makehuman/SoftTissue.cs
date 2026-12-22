namespace MhSpike;

/// <summary>
/// Round 8, target 1: a soft-tissue layer over Eve's chest and abdomen,
/// built on the spike's existing PBD family (HairSim's Verlet + PBD
/// projection; the constraint solver conventions follow the XPBD
/// literature — Macklin et al. 2016 — the same method family the
/// VNyan SoftBody Suite documents; no third-party code was read or
/// copied, this is a from-scratch implementation on our own mesh).
///
/// Model, per surface particle (the region's own body-mesh vertices):
///   * attachment: a damped spring to the particle's anchor — its
///     position on the rigidly-animated base mesh. a = −k(p−a) −
///     c(v−va), integrated semi-implicitly. The rest pose is the
///     gravity-equilibrated shape (the mesh was modelled in it), so
///     no gravity term is applied on top — we simulate *deviations*
///     from the anchors, which is the standard jiggle-bone model
///     extended from a bone chain to a surface patch.
///   * distance constraints over the region's mesh edges (PBD
///     projection), so the patch moves as a sheet, not as confetti.
///   * volume preservation: per height-row, the XZ polygon area of
///     the patch is measured (shoelace over the rest angular order);
///     per group (belly / chest) the summed row volume is held at
///     its rest value by radially rescaling the *free* rows. Rows
///     clamped by the strap are excluded from the rescale, so the
///     volume the strap displaces reappears as bulge in the free
///     rows above and below it — that redistribution IS the demo.
///   * strap: a rigid band around the abdomen. In ellipse-normalised
///     radius (per-row measured rx / rz / z-centre), particles in
///     the band are clamped to ρ ≤ ρmax(depth); band friction damps
///     their velocity so flesh piles up instead of squirting away.
///   * depth floor: a torso SDF (BodySdf, built on the neutral mesh)
///     forbids any particle deeper than MaxDepth inside the rest
///     surface, so pressure can never push flesh through the core.
/// Output is feathered by the per-particle region weight, so the
/// patch boundary has no seam. All units dm, seconds.
/// </summary>
public sealed class SoftTissue
{
    // Measured landmarks (Diag8c, Eve neutral): waist rMean min at
    // y≈2.0–2.5, breast apex y≈3.35, belly front band y 0.5–2.3.
    public const double BellyCentreY = 1.35, BellySigma = 0.66;
    public const double ChestCentreY = 3.35, ChestSigma = 0.52;
    public const double StrapCentreY = 1.45, StrapHalfWidth = 0.30, StrapEdge = 0.14;
    public const double MaxDepth = 0.34;

    public int[] Verts = Array.Empty<int>();        // mesh vertex index per particle
    public double[] Weight = Array.Empty<double>(); // feather weight 0..1
    public double[] Rest = Array.Empty<double>();   // neutral positions, n*3
    public double[] Pos = Array.Empty<double>();
    public double[] Vel = Array.Empty<double>();
    public int Count => Verts.Length;

    private (int A, int B, double Len)[] _edges = Array.Empty<(int, int, double)>();
    private int[] _rowOf = Array.Empty<int>();
    private int[] _rowStart = Array.Empty<int>();      // per row: start into _rowOrder
    private int[] _rowOrder = Array.Empty<int>();      // particle indices, angular order per row
    private double[] _rowRestArea = Array.Empty<double>();
    private double[] _rowY = Array.Empty<double>();
    private double[] _rowZc = Array.Empty<double>();
    private int[] _rowGroup = Array.Empty<int>();      // 0 belly, 1 chest
    private double[] _groupRestVol = new double[2];
    private const double RowH = 0.22;
    private const int RowCount = 18;                   // y 0.40 .. 4.36
    private const double RowY0 = 0.40;

    // Ellipse profile per row (for the strap metric), from the mesh.
    private double[] _profRx = Array.Empty<double>();
    private double[] _profRz = Array.Empty<double>();
    private double[] _profZc = Array.Empty<double>();

    private bool[] _front = Array.Empty<bool>();   // rest normal z > 0.4 (diagnostics)
    private BodySdf _sdf = null!;
    public double StrapDepth;                          // dm of radial press-in, 0 = no strap
    public double LocalOffsetY;                        // world→local y shift for SDF sampling (drop moves)
    public string Report = "";

    public static SoftTissue Build(MhMesh mesh, float[] pos, BodySdf sdf)
    {
        var st = new SoftTissue { _sdf = sdf };
        var normals = HeadFrame.VertexNormals(mesh, pos, bodyOnly: true);
        var bodyVerts = new HashSet<int>();
        for (int q = 0; q < mesh.QuadCount; q++)
            if (mesh.QuadGroups[q] == "body")
                for (int k = 0; k < 4; k++) bodyVerts.Add(mesh.QuadIndices[q * 4 + k]);

        // --- ellipse profile per 0.2 dm row from torso verts ---
        int profRows = 22; double profY0 = 0.2, profH = 0.2;
        st._profRx = new double[profRows]; st._profRz = new double[profRows]; st._profZc = new double[profRows];
        for (int r = 0; r < profRows; r++)
        {
            double yLo = profY0 + r * profH, yHi = yLo + profH;
            double rx = 0, zF = double.MinValue, zB = double.MaxValue; bool any = false;
            foreach (int v in bodyVerts)
            {
                double x = pos[v * 3], y = pos[v * 3 + 1], z = pos[v * 3 + 2];
                if (y < yLo || y >= yHi || Math.Abs(x) > 2.05) continue;
                any = true;
                rx = Math.Max(rx, Math.Abs(x));
                zF = Math.Max(zF, z); zB = Math.Min(zB, z);
            }
            st._profRx[r] = any ? rx : 1.2;
            st._profRz[r] = any ? (zF - zB) / 2 : 0.8;
            st._profZc[r] = any ? (zF + zB) / 2 : 0.4;
        }
        // --- particle selection ---
        var verts = new List<int>(); var weights = new List<double>();
        var indexOf = new Dictionary<int, int>();
        foreach (int v in bodyVerts)
        {
            double x = pos[v * 3], y = pos[v * 3 + 1];
            if (Math.Abs(x) > 2.05 || y < 0.42 || y > 4.15) continue;
            double gBelly = Math.Exp(-Sq(y - BellyCentreY) / (2 * BellySigma * BellySigma));
            double gChest = Math.Exp(-Sq(y - ChestCentreY) / (2 * ChestSigma * ChestSigma));
            double band = Math.Max(gBelly, gChest);
            double nz = normals[v * 3 + 2];
            double facing = Math.Clamp(0.55 + 0.75 * nz, 0.18, 1.0);
            double w = band * facing;
            if (w < 0.04) continue;
            indexOf[v] = verts.Count;
            verts.Add(v); weights.Add(w);
        }
        st.Verts = verts.ToArray(); st.Weight = weights.ToArray();
        st._front = st.Verts.Select(v => normals[v * 3 + 2] > 0.4).ToArray();
        int n = st.Count;
        st.Rest = new double[n * 3]; st.Pos = new double[n * 3]; st.Vel = new double[n * 3];
        for (int i = 0; i < n; i++)
        {
            int v = st.Verts[i];
            st.Rest[i * 3] = pos[v * 3]; st.Rest[i * 3 + 1] = pos[v * 3 + 1]; st.Rest[i * 3 + 2] = pos[v * 3 + 2];
        }
        Array.Copy(st.Rest, st.Pos, st.Pos.Length);

        // --- edges from body quads ---
        var edgeSet = new HashSet<(int, int)>();
        void AddEdge(int a, int b)
        {
            if (a == b) return;
            if (a > b) (a, b) = (b, a);
            edgeSet.Add((a, b));
        }
        for (int q = 0; q < mesh.QuadCount; q++)
        {
            if (mesh.QuadGroups[q] != "body") continue;
            var idx = new int[4];
            bool ok = true;
            for (int k = 0; k < 4; k++)
            {
                if (!indexOf.TryGetValue(mesh.QuadIndices[q * 4 + k], out idx[k])) { ok = false; break; }
            }
            if (!ok) continue;
            AddEdge(idx[0], idx[1]); AddEdge(idx[1], idx[2]); AddEdge(idx[2], idx[3]); AddEdge(idx[3], idx[0]);
        }
        st._edges = edgeSet.Select(e =>
        {
            double dx = st.Rest[e.Item1 * 3] - st.Rest[e.Item2 * 3];
            double dy = st.Rest[e.Item1 * 3 + 1] - st.Rest[e.Item2 * 3 + 1];
            double dz = st.Rest[e.Item1 * 3 + 2] - st.Rest[e.Item2 * 3 + 2];
            return (e.Item1, e.Item2, Math.Sqrt(dx * dx + dy * dy + dz * dz));
        }).ToArray();

        // --- rows: angular order + rest area (shoelace in XZ) ---
        st._rowOf = new int[n];
        var rowMembers = new List<int>[RowCount];
        for (int r = 0; r < RowCount; r++) rowMembers[r] = new List<int>();
        for (int i = 0; i < n; i++)
        {
            int r = Math.Clamp((int)((st.Rest[i * 3 + 1] - RowY0) / RowH), 0, RowCount - 1);
            st._rowOf[i] = r; rowMembers[r].Add(i);
        }
        st._rowStart = new int[RowCount]; st._rowY = new double[RowCount];
        st._rowZc = new double[RowCount]; st._rowRestArea = new double[RowCount];
        st._rowGroup = new int[RowCount];
        var order = new List<int>();
        for (int r = 0; r < RowCount; r++)
        {
            st._rowStart[r] = order.Count;
            st._rowY[r] = RowY0 + (r + 0.5) * RowH;
            st._rowGroup[r] = st._rowY[r] < 2.45 ? 0 : 1;
            var mem = rowMembers[r];
            // (min+max)/2, not the particle mean: front/back sampling
            // density differs, and the mean drags the scale centre
            // toward the denser side, skewing the volume rescale.
            double cz = mem.Count > 0 ? (mem.Min(i => st.Rest[i * 3 + 2]) + mem.Max(i => st.Rest[i * 3 + 2])) / 2 : 0.4;
            st._rowZc[r] = cz;
            var sorted = mem.OrderBy(i => Math.Atan2(st.Rest[i * 3 + 2] - cz, st.Rest[i * 3])).ToList();
            order.AddRange(sorted);
            st._rowRestArea[r] = sorted.Count >= 8 ? PolygonArea(sorted, st.Rest, cz) : 0;
            if (sorted.Count >= 8) st._groupRestVol[st._rowGroup[r]] += st._rowRestArea[r] * RowH;
        }
        st._rowOrder = order.ToArray();
        st.Report = $"soft tissue: {n} particles, {st._edges.Length} edges, {RowCount} rows, " +
                    $"rest vol belly {st._groupRestVol[0]:F3} / chest {st._groupRestVol[1]:F3} dm^3-proxy";
        return st;
        static double Sq(double x) => x * x;
    }

    private static double PolygonArea(List<int> ring, double[] p, double cz)
    {
        double a = 0;
        for (int i = 0; i < ring.Count; i++)
        {
            int j = ring[(i + 1) % ring.Count];
            a += p[ring[i] * 3] * p[j * 3 + 2] - p[j * 3] * p[ring[i] * 3 + 2];
        }
        return Math.Abs(a) / 2;
    }

    private double RowAreaCurrent(int r, int start, int count, double cz)
    {
        double a = 0;
        for (int i = 0; i < count; i++)
        {
            int i0 = _rowOrder[start + i], i1 = _rowOrder[start + (i + 1) % count];
            a += Pos[i0 * 3] * Pos[i1 * 3 + 2] - Pos[i1 * 3] * Pos[i0 * 3 + 2];
        }
        return Math.Abs(a) / 2;
    }

    /// <summary>Measured torso ellipse at a height: (rx, rz, z-centre).</summary>
    public (double Rx, double Rz, double Zc) ProfileAt(double y)
    {
        double profY0 = 0.2, profH = 0.2;
        double t = Math.Clamp((y - profY0) / profH - 0.5, 0, _profRx.Length - 1.001);
        int r = (int)t; double f = t - r;
        return (_profRx[r] + (_profRx[r + 1] - _profRx[r]) * f,
                _profRz[r] + (_profRz[r + 1] - _profRz[r]) * f,
                _profZc[r] + (_profZc[r + 1] - _profZc[r]) * f);
    }

    private static double Quintic(double t)
    {
        t = Math.Clamp(t, 0, 1);
        return t * t * t * (t * (t * 6 - 15) + 10);
    }

    /// <summary>Ellipse-normalised radius cap the strap imposes at a
    /// rest height, at the current StrapDepth (1 = no press).</summary>
    public double StrapRhoMax(double restY)
    {
        var (rx, rz, _) = ProfileAt(restY);
        double rMean = (rx + rz) / 2;
        return 1 - (StrapDepth / rMean) * StrapFalloff(restY);
    }

    /// <summary>Strap falloff for a rest height: 1 inside the band core,
    /// quintic falloff across StrapEdge outside it.</summary>
    public double StrapFalloff(double restY)
    {
        double d = Math.Abs(restY - StrapCentreY) - StrapHalfWidth;
        if (d <= 0) return 1;
        return 1 - Quintic(d / StrapEdge);
    }

    /// <summary>One substep. anchors / anchorsPrev are world-frame
    /// anchor positions per particle (n*3). k, c: attachment spring
    /// and damping (per second units: a = −k(p−a) − c(v−va)).</summary>
    public void Step(double dt, double[] anchors, double[] anchorsPrev, double k, double c, int iterations)
    {
        int n = Count;
        // --- integrate spring forces (semi-implicit) ---
        for (int i = 0; i < n; i++)
        {
            for (int j = 0; j < 3; j++)
            {
                int o = i * 3 + j;
                double va = (anchors[o] - anchorsPrev[o]) / dt;
                double acc = -k * (Pos[o] - anchors[o]) - c * (Vel[o] - va);
                Vel[o] += acc * dt;
            }
            double sp = Math.Sqrt(Vel[i * 3] * Vel[i * 3] + Vel[i * 3 + 1] * Vel[i * 3 + 1] + Vel[i * 3 + 2] * Vel[i * 3 + 2]);
            if (sp > 30) { double s = 30 / sp; Vel[i * 3] *= s; Vel[i * 3 + 1] *= s; Vel[i * 3 + 2] *= s; }
            // strap grip: velocity damping inside the band while cinched
            if (StrapDepth > 0.001)
            {
                double f = StrapFalloff(Rest[i * 3 + 1]);
                if (f > 0) { double dmp = 1 - 0.45 * f; Vel[i * 3] *= dmp; Vel[i * 3 + 1] *= dmp; Vel[i * 3 + 2] *= dmp; }
            }
        }
        var before = new double[n * 3];
        Array.Copy(Pos, before, Pos.Length);
        for (int i = 0; i < n * 3; i++) Pos[i] += Vel[i] * dt;

        // --- constraint projection ---
        for (int it = 0; it < iterations; it++)
        {
            // distance constraints (sheet coherence)
            foreach (var (a, b, rest) in _edges)
            {
                double dx = Pos[b * 3] - Pos[a * 3], dy = Pos[b * 3 + 1] - Pos[a * 3 + 1], dz = Pos[b * 3 + 2] - Pos[a * 3 + 2];
                double d = Math.Sqrt(dx * dx + dy * dy + dz * dz);
                if (d < 1e-9) continue;
                double diff = (d - rest) / d * 0.5 * 0.45;
                Pos[a * 3] += dx * diff; Pos[a * 3 + 1] += dy * diff; Pos[a * 3 + 2] += dz * diff;
                Pos[b * 3] -= dx * diff; Pos[b * 3 + 1] -= dy * diff; Pos[b * 3 + 2] -= dz * diff;
            }
            // strap clamp (ellipse-normalised radius, rest-row profile)
            if (StrapDepth > 0.001)
            {
                for (int i = 0; i < n; i++)
                {
                    double ry = Rest[i * 3 + 1];
                    double f = StrapFalloff(ry);
                    if (f <= 0) continue;
                    var (rx, rz, zc) = ProfileAt(ry);
                    double rMean = (rx + rz) / 2;
                    double rhoMax = 1 - (StrapDepth / rMean) * f;
                    double lx = Pos[i * 3], lz = Pos[i * 3 + 2] - zc;
                    double rho = Math.Sqrt((lx / rx) * (lx / rx) + (lz / rz) * (lz / rz));
                    if (rho > rhoMax && rho > 1e-9)
                    {
                        double s = rhoMax / rho;
                        Pos[i * 3] = lx * s; Pos[i * 3 + 2] = zc + lz * s;
                    }
                }
            }
            // volume preservation per group (free rows absorb the
            // clamped rows' displaced volume)
            for (int g = 0; g < 2; g++)
            {
                double vc = 0, vf = 0;
                var areas = new double[RowCount];
                for (int r = 0; r < RowCount; r++)
                {
                    if (_rowGroup[r] != g || _rowRestArea[r] <= 0) continue;
                    int start = _rowStart[r];
                    int count = (r + 1 < RowCount ? _rowStart[r + 1] : _rowOrder.Length) - start;
                    areas[r] = RowAreaCurrent(r, start, count, _rowZc[r]);
                    bool clamped = StrapDepth > 0.001 && Math.Abs(_rowY[r] - StrapCentreY) < StrapHalfWidth + 0.05;
                    if (clamped) vc += areas[r] * RowH; else vf += areas[r] * RowH;
                }
                double targetFree = _groupRestVol[g] - vc;
                if (vf < 1e-6 || targetFree <= 0) continue;
                double s = Math.Sqrt(Math.Clamp(targetFree / vf, 0.80, 1.25));
                double apply = 1 + (s - 1) * 0.55;
                if (Math.Abs(apply - 1) < 1e-4) continue;
                for (int r = 0; r < RowCount; r++)
                {
                    if (_rowGroup[r] != g || _rowRestArea[r] <= 0) continue;
                    bool clamped = StrapDepth > 0.001 && Math.Abs(_rowY[r] - StrapCentreY) < StrapHalfWidth + 0.05;
                    if (clamped) continue;
                    // Displaced volume piles up NEXT to the strap; it
                    // does not inflate the whole group uniformly.
                    // Weight the rescale by proximity to the band
                    // (uniform when no strap is active).
                    double rowApply = apply;
                    if (StrapDepth > 0.001)
                    {
                        double distBand = Math.Max(0, Math.Abs(_rowY[r] - StrapCentreY) - (StrapHalfWidth + 0.05));
                        double prox = Math.Exp(-(distBand / 0.55) * (distBand / 0.55));
                        rowApply = 1 + (apply - 1) * (0.25 + 0.75 * prox);
                    }
                    int start = _rowStart[r];
                    int count = (r + 1 < RowCount ? _rowStart[r + 1] : _rowOrder.Length) - start;
                    for (int i = 0; i < count; i++)
                    {
                        int p = _rowOrder[start + i];
                        Pos[p * 3] *= rowApply;
                        Pos[p * 3 + 2] = _rowZc[r] + (Pos[p * 3 + 2] - _rowZc[r]) * rowApply;
                    }
                }
            }
            // SDF depth floor (local frame: world minus the drop offset)
            for (int i = 0; i < n; i++)
            {
                double lx = Pos[i * 3], ly = Pos[i * 3 + 1] - LocalOffsetY, lz = Pos[i * 3 + 2];
                double d = _sdf.Sample(lx, ly, lz);
                if (d < -MaxDepth)
                {
                    var gr = _sdf.Gradient(lx, ly, lz);
                    double push = -MaxDepth - d;
                    Pos[i * 3] += gr.X * push; Pos[i * 3 + 1] += gr.Y * push; Pos[i * 3 + 2] += gr.Z * push;
                }
            }
        }
        // Fold the constraint projection back into velocity (PBD):
        // blend the spring-integrated velocity toward the realised
        // velocity (Pos − before)/dt so clamps and volume pushes
        // next step start from where the surface actually is.
        for (int i = 0; i < n * 3; i++)
        {
            double realised = (Pos[i] - before[i]) / dt;
            Vel[i] = Vel[i] * 0.35 + realised * 0.65;
        }
    }

    /// <summary>Write feathered results into a full position buffer
    /// (which the caller pre-filled with the posed base mesh).</summary>
    public void WriteInto(float[] outPos, double[] anchors)
    {
        for (int i = 0; i < Count; i++)
        {
            int v = Verts[i]; double w = Weight[i];
            outPos[v * 3] = (float)(anchors[i * 3] + w * (Pos[i * 3] - anchors[i * 3]));
            outPos[v * 3 + 1] = (float)(anchors[i * 3 + 1] + w * (Pos[i * 3 + 1] - anchors[i * 3 + 1]));
            outPos[v * 3 + 2] = (float)(anchors[i * 3 + 2] + w * (Pos[i * 3 + 2] - anchors[i * 3 + 2]));
        }
    }

    /// <summary>Max |particle − anchor| over front particles near a
    /// height (rest normal z &gt; 0.4, rest |y − yTarget| &lt; 0.35).
    /// Diagnostic for the jiggle time series.</summary>
    public double DeviationNear(double yTarget, double[] anchors)
    {
        double best = 0;
        for (int i = 0; i < Count; i++)
        {
            if (Math.Abs(Rest[i * 3 + 1] - yTarget) > 0.35 || !_front[i]) continue;
            double dx = Pos[i * 3] - anchors[i * 3], dy = Pos[i * 3 + 1] - anchors[i * 3 + 1], dz = Pos[i * 3 + 2] - anchors[i * 3 + 2];
            best = Math.Max(best, Math.Sqrt(dx * dx + dy * dy + dz * dz));
        }
        return best;
    }

    public double MaxDeviation(double[] anchors)
    {
        double best = 0;
        for (int i = 0; i < Count; i++)
        {
            double dx = Pos[i * 3] - anchors[i * 3], dy = Pos[i * 3 + 1] - anchors[i * 3 + 1], dz = Pos[i * 3 + 2] - anchors[i * 3 + 2];
            best = Math.Max(best, Math.Sqrt(dx * dx + dy * dy + dz * dz));
        }
        return best;
    }

    public void Reset()
    {
        Array.Copy(Rest, Pos, Pos.Length);
        Array.Clear(Vel);
    }

    private static double Sq(double x) => x * x;
}
