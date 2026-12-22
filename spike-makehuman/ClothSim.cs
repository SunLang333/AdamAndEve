namespace MhSpike;

/// <summary>
/// Round 8, target 2: one cloth garment — an A-line skirt for Eve —
/// simulated with the same PBD family as the hair and the soft
/// tissue (Verlet integration + distance-constraint projection;
/// structural / shear / bend constraint sets, the standard cloth
/// split). Built from scratch on our own pattern; no third-party
/// cloth code read or copied.
///
/// Pattern: 12 rings × 56 segments from the waistband (y = +0.62 dm,
/// just above the hip crest) to a mid-thigh hem (length 3.55 dm).
/// The rest radius follows the measured body: near the top it is
/// the torso ellipse (rx / rz / z-centre per height row, Diag8c
/// method), blending to the circular leg envelope lower down, plus
/// a gap that grows down the skirt (0.055 dm at the band, +0.85 dm
/// of A-line flare at the hem).
///
/// Collision: the hips/legs BodySdf, sampled in body-local frame
/// (the driver moves the body on a turntable: rotation θ about the
/// vertical axis through (0, 0.25) plus a lateral sway translation;
/// both are inverted exactly here). Particles are projected to
/// sdf ≥ ClothOff — the cloth thickness offset. SELF-COLLISION IS
/// THE STATED SIMPLIFICATION: cloth–cloth interaction is only this
/// thickness offset against the body; skirt panels can pass through
/// each other where they fold onto themselves.
///
/// The top ring is pinned to anchors that follow the body transform,
/// so the skirt is driven purely by the waistband; everything below
/// is inertia, gravity (98 dm/s², the HairSim convention) and
/// constraints. All units dm, seconds.
/// </summary>
public sealed class ClothSim
{
    public const double TopY = 0.62, Length = 3.55;
    public const int Rings = 12, Segs = 56;
    public const double ClothOff = 0.045;
    public const double AxisZ = 0.25;

    public double[] Rest = Array.Empty<double>();   // pattern positions (body-local)
    public double[] Pos = Array.Empty<double>();
    public double[] Vel = Array.Empty<double>();
    public int Count => Rings * Segs;
    public double Theta;                            // turntable angle (rad)
    public double SwayX;                            // lateral translation (dm)
    public string Report = "";

    private BodySdf _sdf = null!;
    private (int A, int B, double Len, double K)[] _cons = Array.Empty<(int, int, double, double)>();

    private int Idx(int j, int s) => j * Segs + ((s % Segs) + Segs) % Segs;

    public static ClothSim Build(MhMesh mesh, float[] pos, BodySdf sdf)
    {
        var cs = new ClothSim { _sdf = sdf };
        var bodyVerts = new List<int>();
        for (int q = 0; q < mesh.QuadCount; q++)
            if (mesh.QuadGroups[q] == "body")
                for (int k = 0; k < 4; k++) bodyVerts.Add(mesh.QuadIndices[q * 4 + k]);
        var bodySet = new HashSet<int>(bodyVerts);

        // --- measured profiles, 0.2 dm rows from y +0.8 to −3.6 ---
        const double pY0 = 0.8, pH = 0.2; int pRows = 23;
        var eRx = new double[pRows]; var eRz = new double[pRows]; var eZc = new double[pRows];
        var cR = new double[pRows]; var cZc = new double[pRows];
        for (int r = 0; r < pRows; r++)
        {
            double yHi = pY0 - r * pH, yLo = yHi - pH;
            double rx = 0, zF = double.MinValue, zB = double.MaxValue;
            double rMax = 0, zSum = 0; int nAll = 0;
            foreach (int v in bodySet)
            {
                double x = pos[v * 3], y = pos[v * 3 + 1], z = pos[v * 3 + 2];
                if (y < yLo || y >= yHi) continue;
                zSum += z; nAll++;
                if (Math.Abs(x) < 2.05) { rx = Math.Max(rx, Math.Abs(x)); zF = Math.Max(zF, z); zB = Math.Min(zB, z); }
            }
            double zcAll = nAll > 0 ? zSum / nAll : 0.3;
            foreach (int v in bodySet)
            {
                double x = pos[v * 3], y = pos[v * 3 + 1], z = pos[v * 3 + 2];
                if (y < yLo || y >= yHi) continue;
                rMax = Math.Max(rMax, Math.Sqrt(x * x + (z - zcAll) * (z - zcAll)));
            }
            eRx[r] = rx > 0 ? rx : 1.3; eRz[r] = zF > zB ? (zF - zB) / 2 : 0.9; eZc[r] = zF > zB ? (zF + zB) / 2 : 0.3;
            cR[r] = rMax > 0 ? rMax : 1.4; cZc[r] = zcAll;
        }
        (double Rx, double Rz, double Zc, double CR, double CZc) Profile(double y)
        {
            double t = Math.Clamp((pY0 - y) / pH - 0.5, 0, pRows - 1.001);
            int r = (int)t; double f = t - r;
            double L(double[] a) => a[r] + (a[r + 1] - a[r]) * f;
            return (L(eRx), L(eRz), L(eZc), L(cR), L(cZc));
        }

        // --- pattern ---
        cs.Rest = new double[cs.Count * 3];
        cs.Pos = new double[cs.Count * 3];
        cs.Vel = new double[cs.Count * 3];
        for (int j = 0; j < Rings; j++)
        {
            double tj = (double)j / (Rings - 1);
            double y = TopY - Length * tj;
            var (rx, rz, zc, cr, czc) = Profile(y);
            double gap = 0.055 + 0.85 * Math.Pow(tj, 1.3);
            // ellipse→circle blend between y −0.8 and −1.6
            double blend = Quintic(Math.Clamp((-0.8 - y) / 0.8, 0, 1));
            for (int s = 0; s < Segs; s++)
            {
                double phi = 2 * Math.PI * s / Segs;
                double dx = Math.Sin(phi), dz = Math.Cos(phi);   // φ=0 → front (+z)
                double re = 1.0 / Math.Sqrt((dx / rx) * (dx / rx) + (dz / rz) * (dz / rz));
                double rad = re + (cr - re) * blend + gap;
                double cz = zc + (czc - zc) * blend;
                // The ellipse underestimates the real cross-section
                // at the diagonals (rounded-rectangle corners): the
                // pinned top ring ended up INSIDE the body by up to
                // 0.11 dm there (measured per angle, round-8 diag) —
                // the scalloped bites in the first skirt renders.
                // Floor every segment at the body's measured radial
                // extent along its own direction, plus gap and the
                // collision offset. The 0.995 direction cone and the
                // 2.1 dm radial cap keep arm verts out of the scan.
                double bodyRad = 0;
                foreach (int v in bodySet)
                {
                    double vx = pos[v * 3], vy = pos[v * 3 + 1], vz = pos[v * 3 + 2];
                    if (Math.Abs(vy - y) > 0.10) continue;
                    double wx = vx, wz = vz - cz;
                    double wl = Math.Sqrt(wx * wx + wz * wz);
                    if (wl < 1e-6 || wl > 2.1) continue;
                    if ((wx * dx + wz * dz) / wl > 0.995 && wl > bodyRad) bodyRad = wl;
                }
                if (bodyRad > 0) rad = Math.Max(rad, bodyRad + gap + ClothOff);
                int i = cs.Idx(j, s);
                cs.Rest[i * 3] = dx * rad;
                cs.Rest[i * 3 + 1] = y;
                cs.Rest[i * 3 + 2] = cz + dz * rad;
            }
        }
        Array.Copy(cs.Rest, cs.Pos, cs.Pos.Length);

        // --- constraints ---
        var cons = new List<(int, int, double, double)>();
        void Add(int a, int b, double k)
        {
            double dx = cs.Rest[b * 3] - cs.Rest[a * 3], dy = cs.Rest[b * 3 + 1] - cs.Rest[a * 3 + 1], dz = cs.Rest[b * 3 + 2] - cs.Rest[a * 3 + 2];
            cons.Add((a, b, Math.Sqrt(dx * dx + dy * dy + dz * dz), k));
        }
        for (int j = 0; j < Rings; j++)
        for (int s = 0; s < Segs; s++)
        {
            Add(cs.Idx(j, s), cs.Idx(j, s + 1), 0.9);                       // ring structural
            if (j + 1 < Rings) Add(cs.Idx(j, s), cs.Idx(j + 1, s), 0.9);   // vertical structural
            if (j + 1 < Rings) { Add(cs.Idx(j, s), cs.Idx(j + 1, s + 1), 0.7); Add(cs.Idx(j, s + 1), cs.Idx(j + 1, s), 0.7); } // shear
            Add(cs.Idx(j, s), cs.Idx(j, s + 2), 0.35);                      // ring bend
            if (j + 2 < Rings) Add(cs.Idx(j, s), cs.Idx(j + 2, s), 0.35);   // vertical bend
        }
        cs._cons = cons.ToArray();
        cs.Report = $"cloth: {cs.Count} particles, {cs._cons.Length} constraints " +
                    $"(structural/shear/bend), top y {TopY:F2}, hem y {TopY - Length:F2}";
        return cs;
    }

    private static double Quintic(double t)
    {
        t = Math.Clamp(t, 0, 1);
        return t * t * t * (t * (t * 6 - 15) + 10);
    }

    private (double X, double Y, double Z) ToWorld(double lx, double ly, double lz)
    {
        double c = Math.Cos(Theta), s = Math.Sin(Theta);
        return ToWorld(lx, ly, lz, c, s);
    }

    private (double X, double Y, double Z) ToWorld(double lx, double ly, double lz, double c, double s)
    {
        double x = lx, z = lz - AxisZ;
        return (c * x + s * z + SwayX, ly, -s * x + c * z + AxisZ);
    }

    private (double X, double Y, double Z) ToLocal(double wx, double wy, double wz)
    {
        double c = Math.Cos(Theta), s = Math.Sin(Theta);
        return ToLocal(wx, wy, wz, c, s);
    }

    private (double X, double Y, double Z) ToLocal(double wx, double wy, double wz, double c, double s)
    {
        double x = wx - SwayX, z = wz - AxisZ;
        return (c * x - s * z, wy, s * x + c * z + AxisZ);
    }

    /// <summary>Anchor (world) for a top-ring rest position.</summary>
    public (double X, double Y, double Z) AnchorOf(int i) =>
        ToWorld(Rest[i * 3], Rest[i * 3 + 1], Rest[i * 3 + 2]);

    public void Step(double dt, int iterations)
    {
        int n = Count;
        var before = new double[n * 3];
        Array.Copy(Pos, before, Pos.Length);
        for (int i = 0; i < n; i++)
        {
            Vel[i * 3 + 1] -= 98.0 * dt;                    // gravity, dm/s^2
            Vel[i * 3] *= 0.995; Vel[i * 3 + 1] *= 0.995; Vel[i * 3 + 2] *= 0.995;
            Pos[i * 3] += Vel[i * 3] * dt;
            Pos[i * 3 + 1] += Vel[i * 3 + 1] * dt;
            Pos[i * 3 + 2] += Vel[i * 3 + 2] * dt;
        }
        PinRing();
        for (int it = 0; it < iterations; it++)
        {
            foreach (var (a, b, rest, k) in _cons)
            {
                bool aPin = a < Segs, bPin = b < Segs;
                if (aPin && bPin) continue;
                double dx = Pos[b * 3] - Pos[a * 3], dy = Pos[b * 3 + 1] - Pos[a * 3 + 1], dz = Pos[b * 3 + 2] - Pos[a * 3 + 2];
                double d = Math.Sqrt(dx * dx + dy * dy + dz * dz);
                if (d < 1e-9) continue;
                double diff = (d - rest) / d * k;
                double wa = aPin ? 0 : (bPin ? 1 : 0.5), wb = bPin ? 0 : (aPin ? 1 : 0.5);
                Pos[a * 3] += dx * diff * wa; Pos[a * 3 + 1] += dy * diff * wa; Pos[a * 3 + 2] += dz * diff * wa;
                Pos[b * 3] -= dx * diff * wb; Pos[b * 3 + 1] -= dy * diff * wb; Pos[b * 3 + 2] -= dz * diff * wb;
            }
            // body collision in local frame
            double cth = Math.Cos(Theta), sth = Math.Sin(Theta);
            for (int i = Segs; i < n; i++)
            {
                var lp = ToLocal(Pos[i * 3], Pos[i * 3 + 1], Pos[i * 3 + 2], cth, sth);
                double d = _sdf.Sample(lp.X, lp.Y, lp.Z);
                if (d < ClothOff)
                {
                    var g = _sdf.Gradient(lp.X, lp.Y, lp.Z);
                    double push = ClothOff - d;
                    double nlx = lp.X + g.X * push, nly = lp.Y + g.Y * push, nlz = lp.Z + g.Z * push;
                    var wp = ToWorld(nlx, nly, nlz, cth, sth);
                    Pos[i * 3] = wp.X; Pos[i * 3 + 1] = wp.Y; Pos[i * 3 + 2] = wp.Z;
                }
            }
            PinRing();
        }
        for (int i = 0; i < n * 3; i++) Vel[i] = (Pos[i] - before[i]) / dt;
    }

    private void PinRing()
    {
        for (int s = 0; s < Segs; s++)
        {
            int i = Idx(0, s);
            var a = AnchorOf(i);
            Pos[i * 3] = a.X; Pos[i * 3 + 1] = a.Y; Pos[i * 3 + 2] = a.Z;
        }
    }

    public void Reset()
    {
        Theta = 0; SwayX = 0;
        for (int i = 0; i < Count; i++)
        {
            var a = AnchorOf(i);
            Pos[i * 3] = a.X; Pos[i * 3 + 1] = a.Y; Pos[i * 3 + 2] = a.Z;
        }
        Array.Clear(Vel);
    }

    /// <summary>Current cloth as a renderable mesh (positions in world).</summary>
    public RenderMesh ToRenderMesh()
    {
        var pos = new float[Count * 3];
        for (int i = 0; i < Count * 3; i++) pos[i] = (float)Pos[i];
        var uv = new float[Count * 2];
        for (int j = 0; j < Rings; j++)
        for (int s = 0; s < Segs; s++)
        {
            int i = Idx(j, s);
            uv[i * 2] = (float)s / Segs; uv[i * 2 + 1] = (float)j / (Rings - 1);
        }
        var quads = new List<int>(); var groups = new List<string>();
        for (int j = 0; j + 1 < Rings; j++)
        for (int s = 0; s < Segs; s++)
        {
            quads.Add(Idx(j, s)); quads.Add(Idx(j, s + 1)); quads.Add(Idx(j + 1, s + 1)); quads.Add(Idx(j + 1, s));
            groups.Add("cloth");
        }
        return new RenderMesh { Positions = pos, Uvs = uv, Quads = quads.ToArray(), Groups = groups.ToArray() };
    }

    /// <summary>Diagnostic: deepest cloth penetration of the body SDF
    /// (should be ≥ −ε after a step; negative = inside).</summary>
    /// <summary>Min SDF over FREE particles (the pinned ring cannot
    /// be pushed out by collision, so it is reported separately —
    /// MinSdfPinned. An earlier cut reported only this number, which
    /// hid the pinned ring sitting inside the body.)</summary>
    public double MinSdf()
    {
        double m = double.MaxValue;
        for (int i = Segs; i < Count; i++)
        {
            var lp = ToLocal(Pos[i * 3], Pos[i * 3 + 1], Pos[i * 3 + 2]);
            m = Math.Min(m, _sdf.Sample(lp.X, lp.Y, lp.Z));
        }
        return m;
    }

    /// <summary>Min SDF over the pinned top ring alone.</summary>
    public double MinSdfPinned()
    {
        double m = double.MaxValue;
        for (int i = 0; i < Segs; i++)
        {
            var lp = ToLocal(Pos[i * 3], Pos[i * 3 + 1], Pos[i * 3 + 2]);
            m = Math.Min(m, _sdf.Sample(lp.X, lp.Y, lp.Z));
        }
        return m;
    }
}
