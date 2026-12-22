namespace MhSpike;

/// <summary>
/// Expressions on the MakeHuman topology — round-7 rewrite.
///
/// Round 6 built the six mainline drivers (smile / brow-raise /
/// brow-lower / jaw-open / blink / squint, + lip-round for /u/) as
/// per-vertex procedural fields, and the user pointed at the result:
/// "变化一点都不平滑" — the changes are not smooth. Three mechanism
/// causes, all in the round-6 field construction:
///   1. hard cutoffs and a C1 smoothstep: the lid field alone had a
///      17° jump where its polar window cut at phi = −25°, the brow
///      field was gated by a hard box, the jaw's neck hold was a hard
///      z gate, and Smooth() was the C1 cubic (derivative of the
///      *field* discontinuous at every window edge → crease lines);
///   2. no diffusion: each field was sampled per-vertex on a coarse
///      triangle grid, so field gradients printed as faceted steps;
///   3. additive combination with a hard Max() where the jaw's
///      mouth-zone boost crossed the base field — a C0 seam exactly
///      at the crossing.
///
/// Round-7 fixes, in order:
///   * every falloff is the C2 quintic (6t⁵−15t⁴+10t³, first and
///     second derivatives zero at both ends); hard gates became C2
///     windows; the jaw boost crosses via a smooth-max, and its
///     top edge is anchored to the mouth-corner line so the
///     lower-lip margin actually rides the jaw (see JawWeight).
///   * every driver's field gets masked Laplacian diffusion
///     (umbrella operator, lambda 0.5, 8 iterations, support
///     dilated 6 rings) — but the field that is diffused depends
///     on the driver kind. Translation drivers (smile, brows,
///     lip-round): the displacement delta, re-scaled toward its
///     pre-diffusion body peak with the re-scale capped at x1.15
///     (Diag7f: uncapped re-scaling amplifies the whole field;
///     at 24 iterations the jaw delta grew x1.54 and the mouth
///     floor swung twice as far as under the round-6 driver).
///     Rotation drivers (jaw, blink, squint): the scalar
///     PARAMETER field (jaw weight, lid angle), with the rotation
///     applied exactly at pose time — displacement diffusion
///     measurably failed there, leaving the lip margin at
///     −8 mm of its raw −19 mm delta while the chin kept
///     −37 mm, which stretched the lip sheet across the opening
///     (the centre panel of the "curtain"; see the delta-fields
///     section comment). Helper islands (teeth, tongue) are
///     never diffused: rigid transforms have no creases.
///   * combination is linear in the smoothed deltas; where two or
///     more active drivers overlap (both above 5% of their peaks),
///     the summed field gets 8 extra diffusion iterations inside
///     the overlap zone (dilated 3 rings) instead of a hard sum.
/// The round-6 pocket-floor drop hack is gone — the mouth membrane
/// is handled by MouthSurgery on the neutral, not by the driver.
/// </summary>
public static class FacialExpr
{
    public sealed class Anchors
    {
        public required (double X, double Y, double Z) EyeL, EyeR, JawPivot, Mouth, CornerL, CornerR;
        public required (double X, double Y, double Z) TongueCentre;
        public required string[] VertGroup;
    }

    private static (double X, double Y, double Z) V(float[] p, int i) => (p[i * 3], p[i * 3 + 1], p[i * 3 + 2]);
    private static double Gauss(double d, double s) => Math.Exp(-(d * d) / (2 * s * s));
    /// <summary>C2 quintic smootherstep of x between a and b (a may exceed b for a falling ramp).</summary>
    private static double Smooth(double a, double b, double x)
    {
        double t = Math.Clamp((x - a) / (b - a), 0, 1);
        return t * t * t * (t * (t * 6 - 15) + 10);
    }
    private static double Quintic(double t) { t = Math.Clamp(t, 0, 1); return t * t * t * (t * (t * 6 - 15) + 10); }
    /// <summary>C∞ smooth maximum (overshoots by at most k/2 at the crossing).</summary>
    private static double SMax(double a, double b, double k = 0.04)
        => 0.5 * (a + b + Math.Sqrt((a - b) * (a - b) + k * k));
    private static double Dist((double X, double Y, double Z) a, (double X, double Y, double Z) b)
    { double dx = a.X - b.X, dy = a.Y - b.Y, dz = a.Z - b.Z; return Math.Sqrt(dx * dx + dy * dy + dz * dz); }

    public static Anchors ComputeAnchors(MhMesh mesh, float[] pos, HeadFrame frame)
    {
        var vg = EyeFit.VertexGroups(mesh);
        // Anatomical TMJ pivot (see round-6 notes: joint-jaw centroid is
        // the jaw body's middle, not the hinge).
        var jaw = (frame.Mouth.X, frame.Mouth.Y + 0.02, frame.Mouth.Z - 0.52);
        var band = new List<int>();
        for (int v = 0; v < mesh.VertexCount; v++)
        {
            if (vg[v] != "body") continue;
            var p = V(pos, v);
            if (Math.Abs(p.Y - frame.Mouth.Y) < 0.085 && p.Z > frame.Mouth.Z - 0.18) band.Add(v);
        }
        var byX = band.OrderBy(v => pos[v * 3]).ToList();
        var cornerR = EyeFit.Centroid(pos, byX.Take(6));
        var cornerL = EyeFit.Centroid(pos, byX.TakeLast(6));
        return new Anchors
        {
            EyeL = frame.EyeL, EyeR = frame.EyeR, JawPivot = jaw, Mouth = frame.Mouth,
            TongueCentre = EyeFit.Centroid(pos, EyeFit.GroupVerts(mesh, "helper-tongue")),
            CornerL = cornerL, CornerR = cornerR, VertGroup = vg,
        };
    }

    private static (double X, double Y, double Z) RotX((double X, double Y, double Z) p, (double X, double Y, double Z) pivot, double deg)
    {
        double t = deg * Math.PI / 180.0, c = Math.Cos(t), s = Math.Sin(t);
        double y = p.Y - pivot.Y, z = p.Z - pivot.Z;
        return (p.X, pivot.Y + y * c - z * s, pivot.Z + y * s + z * c);
    }

    /// <summary>Blink rotation angle (degrees) at `rel` from an eye
    /// centre; C2-windowed in radius, depth and polar angle (round 6
    /// had a 17° step at its polar cutoff). Shared with the lash
    /// follower.</summary>
    public static double LidAngle((double X, double Y, double Z) rel, bool upper)
    {
        double r = Math.Sqrt(rel.X * rel.X + rel.Y * rel.Y + rel.Z * rel.Z);
        double wr = 1 - Quintic((r - 0.29) / 0.09);
        double wz = Quintic((rel.Z + 0.10) / 0.08);
        if (wr <= 0 || wz <= 0) return 0;
        double phi = Math.Atan2(rel.Y, rel.Z) * 180.0 / Math.PI;
        if (upper)
        {
            double wPhi = Quintic((phi + 48) / 24.0);
            double w = Math.Exp(-Math.Pow((phi - 16) / 40.0, 2));
            return 48.0 * w * wr * wz * wPhi;
        }
        else
        {
            double wPhi = 1 - Quintic((phi - 2) / 16.0);
            double w = Math.Exp(-Math.Pow((phi + 32) / 24.0, 2));
            return -10.0 * w * wr * wz * wPhi;
        }
    }

    /// <summary>The jaw driver's per-vertex weight: helpers are
    /// rigid constants; body verts get the TMJ rotation field with
    /// the mouth-zone rigid boost. The boost's top edge matters:
    /// every version up to round 7 gated it at or below the mouth
    /// centre, but the lower-lip margin verts sit ABOVE the centre
    /// (the centre is the region centroid), so the margin never
    /// rode the jaw — it stayed at the opening while the boosted
    /// sheet below it dropped, stretching the lip front across
    /// the opening. That stretched sheet is the centre panel of
    /// the round-6/7 "curtain" (Diag7g measured its verts carrying
    /// jaw deltas of only −6..−10 mm against −19..−25 mm just
    /// below them). The fade is now placed between the measured
    /// margin rows (see the yBand comment in the body).</summary>
    private static double JawWeight((double X, double Y, double Z) p, string g, Anchors a)
    {
        var (b, boost) = JawParts(p, g, a);
        return SMax(b, boost);
    }

    /// <summary>The jaw weight split into its base TMJ field and
    /// the mouth-zone boost (boost already includes the y band).
    /// PrepareDeltas re-composes these across the lip fold: the
    /// fold band's verts are assigned wholly to one side.</summary>
    private static (double Base, double Boost) JawParts((double X, double Y, double Z) p, string g, Anchors a, double topFadeOverride = -1)
    {
        if (g == "helper-lower-teeth") return (1.0, 0.0);
        if (g == "helper-tongue") return (0.8, 0.0);
        if (g == "helper-upper-teeth") return (0.0, 0.0);
        if (g != "body") return (0.0, 0.0);
        var rel = (X: p.X - a.JawPivot.X, Y: p.Y - a.JawPivot.Y, Z: p.Z - a.JawPivot.Z);
        double w = Smooth(0.10, -0.32, rel.Y) * Smooth(1.10, 0.85, Math.Sqrt(rel.X * rel.X + rel.Y * rel.Y + rel.Z * rel.Z));
        // neck behind the pivot held, through a C2 window (was a hard gate)
        w *= Quintic((p.Z - (a.JawPivot.Z - 0.72)) / 0.18);
        // mouth zone rides rigidly; boost crosses the base field
        // through a smooth-max (was a hard Max — a C0 seam). The
        // band's top fade is placed from measured row positions
        // (Diag7h): at the centre the lower-lip front margin row
        // sits at Mouth.Y +0.5 mm and the upper-lip front margin
        // row at +1.4 mm, so the fade runs from full at +0.5 mm to
        // zero at +1.6 mm — sharp, but it lies exactly on the lip
        // contact line, the one place a sharp transition is real.
        double mx = Math.Abs(p.X - a.Mouth.X), mz = a.Mouth.Z - p.Z;
        double topFade = topFadeOverride >= 0 ? topFadeOverride : Quintic((a.Mouth.Y + 0.016 - p.Y) / 0.011);
        double yBand = topFade * Quintic((p.Y - (a.Mouth.Y - 0.235)) / 0.035);
        double boost = Smooth(0.42, 0.34, mx) * Smooth(0.55, 0.42, mz) * yBand;
        return (w, boost);
    }

    /// <summary>The raw driver evaluation: all requested drivers
    /// applied sequentially at their given weights, C2 fields
    /// throughout. Delta fields are derived from this (single driver
    /// at weight 1, minus neutral).</summary>
    private static float[] PoseRaw(MhMesh mesh, float[] neutral, Anchors a, params (string Name, double W)[] exprs)
    {
        var pos = (float[])neutral.Clone();
        double W(string n) => exprs.Where(e => e.Name == n).Sum(e => e.W);

        double blink = W("blink"), squint = W("squint"), jaw = W("jaw-open"),
               smile = W("smile"), browUp = W("brow-raise"), browDown = W("brow-lower"),
               lipRound = W("lip-round");

        for (int v = 0; v < mesh.VertexCount; v++)
        {
            var p = V(neutral, v);
            string g = a.VertGroup[v];
            var q = p;

            // ---- jaw ----
            if (jaw > 0)
            {
                double w = JawWeight(p, g, a);
                if (w > 0) q = RotX(q, a.JawPivot, 28.0 * jaw * w);
                if (g == "helper-tongue")
                {
                    // Round 6 settled the tongue −12 mm back / −10 mm
                    // down to hide it behind the (then present) mouth
                    // membrane. With the membrane retracted (round-7
                    // surgery) that left a 21 mm gap between the
                    // tongue front (−26.9 mm) and the teeth, and the
                    // mouth-floor sheet showed through it as a fake
                    // tongue. The tongue now stays forward: front
                    // edge ~−18 mm posed, just behind the lower
                    // teeth, dorsum filling the lower opening.
                    double sy = a.TongueCentre.Y + (q.Y - a.TongueCentre.Y) * 0.5;
                    q = (q.X, sy - 0.16 * jaw, q.Z - 0.03 * jaw);
                }
            }

            // ---- lids: blink + squint ----
            if (blink > 0 || squint > 0)
            {
                foreach (var c in new[] { a.EyeL, a.EyeR })
                {
                    var rel = (X: q.X - c.X, Y: q.Y - c.Y, Z: q.Z - c.Z);
                    double ang = LidAngle(rel, upper: true) * blink + LidAngle(rel, upper: true) * squint * 0.35
                               + LidAngle(rel, upper: false) * blink + LidAngle(rel, upper: false) * squint * 0.9;
                    if (ang != 0) q = RotX(q, c, ang);
                }
            }

            // ---- smile ----
            if (smile > 0)
            {
                foreach (var (corner, sgn) in new[] { (a.CornerL, 1.0), (a.CornerR, -1.0) })
                {
                    double d = Dist(q, corner);
                    double wgt = Gauss(d, 0.17);
                    q = (q.X + sgn * 0.030 * wgt * smile, q.Y + 0.052 * wgt * smile, q.Z - 0.026 * wgt * smile);
                }
                double dm = Dist(q, a.Mouth);
                if (dm < 0.46)
                {
                    // C2 windows replace the round-6 hard box (the
                    // Gaussian still had 53% of its peak at the old
                    // dm = 0.34 cutoff — a visible step ring).
                    double wz = Quintic((q.Z - (a.Mouth.Z - 0.22)) / 0.08);
                    double wdm = 1 - Quintic((dm - 0.30) / 0.14);
                    double wgt = Gauss(dm, 0.30) * wz * wdm;
                    q = (q.X, q.Y + 0.020 * wgt * smile, q.Z - 0.008 * wgt * smile);
                }
                foreach (double sgn in new[] { 1.0, -1.0 })
                {
                    var cheek = (a.Mouth.X + sgn * 0.44, a.Mouth.Y + 0.20, a.Mouth.Z - 0.04);
                    double wgt = Gauss(Dist(q, cheek), 0.26);
                    q = (q.X, q.Y + 0.020 * wgt * smile, q.Z + 0.006 * wgt * smile);
                }
            }

            // ---- brows ----
            if (browUp > 0 || browDown > 0)
            {
                foreach (var c in new[] { a.EyeL, a.EyeR })
                {
                    double dx = q.X - c.X, dy = q.Y - c.Y;
                    // C2 window product replaces the round-6 hard box gate
                    double win = (1 - Quintic((Math.Abs(dx) - 0.40) / 0.14))
                               * Quintic((dy - 0.02) / 0.08) * (1 - Quintic((dy - 0.54) / 0.14))
                               * Quintic((q.Z - (c.Z - 0.38)) / 0.10);
                    if (win <= 0) continue;
                    double wBand = Gauss(dy - 0.27, 0.17) * Gauss(dx, 0.40) * win;
                    q = (q.X, q.Y + 0.055 * wBand * browUp, q.Z);
                    double inner = Gauss(Math.Abs(q.X) - 0.02, 0.20);
                    double wLow = wBand * (0.45 + 0.55 * inner);
                    q = (q.X - Math.Sign(q.X) * 0.010 * wLow * browDown,
                         q.Y - 0.042 * wLow * browDown,
                         q.Z + 0.006 * wLow * browDown);
                }
            }

            // ---- lip rounding (/u/) ----
            if (lipRound > 0)
            {
                double dm = Dist(q, a.Mouth);
                if (dm < 0.40)
                {
                    double wz = Quintic((q.Z - (a.Mouth.Z - 0.20)) / 0.08);
                    double wdm = 1 - Quintic((dm - 0.22) / 0.12);
                    double wgt = Gauss(dm, 0.20) * wz * wdm;
                    double midX = a.Mouth.X;
                    q = (midX + (q.X - midX) * (1 - 0.20 * wgt * lipRound),
                         q.Y,
                         q.Z + 0.052 * wgt * lipRound);
                }
            }

            pos[v * 3] = (float)q.X; pos[v * 3 + 1] = (float)q.Y; pos[v * 3 + 2] = (float)q.Z;
        }
        return pos;
    }

    // ---------- smoothed driver fields + Laplacian diffusion ----------
    //
    // Two field families, because the drivers are of two kinds:
    //
    // * Rotation drivers (jaw-open, blink, squint) are parameterised
    //   by a scalar field — the jaw weight w(v), the lid angle
    //   theta(v). Their DISPLACEMENT field is a nonlinear function
    //   of that parameter (a rotation), and diffusing the
    //   displacement measurably fails: the lip margin's raw jaw
    //   delta is −19 mm, but its neighbours above are the upper lip
    //   (delta ~0), so displacement diffusion + capped re-scale
    //   left it at −8 mm while the chin kept −37 mm — the margin
    //   stayed at the opening and the lip sheet stretched across
    //   it (round-7 runs 1–3). So for these drivers the SCALAR
    //   field is diffused instead and the rotation is applied
    //   exactly at pose time. The margin's smoothed weight is
    //   ~0.7, its drop ~19 mm, and the transition is as smooth as
    //   the weight field is.
    //
    // * Translation drivers (smile, brow-raise, brow-lower,
    //   lip-round) keep the delta-field route: delta at weight 1,
    //   masked Laplacian diffusion (umbrella, lambda 0.5, 8
    //   iterations, support = |delta| > 2% of body peak dilated
    //   6 rings), re-scale toward the pre-diffusion body peak
    //   capped at x1.15 (Diag7f: uncapped re-scaling amplifies
    //   the whole field — the peak of a rotation-shaped field
    //   always drops 20–35% under diffusion, and restoring it
    //   in full multiplies every other vert by the same factor).
    //   Combination adds 8 cross-diffusion iterations inside the
    //   overlap zone of >= 2 active translation drivers.
    //
    // Helper islands (teeth, tongue) are never diffused: their
    // transforms are rigid constants, with no creases to smooth.

    public sealed class DeltaSet
    {
        public required Dictionary<string, float[]> Deltas;   // translation drivers only
        public required Dictionary<string, double> Peaks;     // raw body peaks, all drivers
        public required int[][] Adj;
        public required bool[] IsBody;
        public required float[] JawW;                          // smoothed jaw weight per vert
        public required float[] LidUpL, LidLowL, LidUpR, LidLowR; // smoothed lid angles (deg)
        public string Report = "";
    }

    /// <summary>One driver's raw (unsmoothed) delta at weight 1.</summary>
    public static float[] RawDelta(MhMesh mesh, float[] neutral, Anchors a, string name)
    {
        var posed = PoseRaw(mesh, neutral, a, (name, 1.0));
        var delta = new float[neutral.Length];
        for (int i = 0; i < neutral.Length; i++) delta[i] = posed[i] - neutral[i];
        return delta;
    }

    private static readonly string[] TranslationDrivers =
        { "smile", "brow-raise", "brow-lower", "lip-round" };

    private static int[][] BuildAdjacency(MhMesh mesh)
    {
        var sets = new HashSet<int>[mesh.VertexCount];
        for (int i = 0; i < sets.Length; i++) sets[i] = new HashSet<int>();
        for (int q = 0; q < mesh.QuadCount; q++)
        {
            int i0 = mesh.QuadIndices[q * 4], i1 = mesh.QuadIndices[q * 4 + 1],
                i2 = mesh.QuadIndices[q * 4 + 2], i3 = mesh.QuadIndices[q * 4 + 3];
            sets[i0].Add(i1); sets[i1].Add(i0); sets[i1].Add(i2); sets[i2].Add(i1);
            sets[i2].Add(i3); sets[i3].Add(i2); sets[i3].Add(i0); sets[i0].Add(i3);
        }
        return sets.Select(s => s.ToArray()).ToArray();
    }

    private static bool[] Dilate(bool[] seed, int[][] adj, int rings, bool[] within)
    {
        var mask = (bool[])seed.Clone();
        var frontier = new List<int>();
        for (int i = 0; i < mask.Length; i++) if (mask[i]) frontier.Add(i);
        for (int r = 0; r < rings; r++)
        {
            var next = new List<int>();
            foreach (int u in frontier)
                foreach (int w in adj[u])
                    if (within[w] && !mask[w]) { mask[w] = true; next.Add(w); }
            frontier = next;
        }
        return mask;
    }

    /// <summary>Umbrella diffusion of a delta field inside a mask;
    /// verts outside the mask keep their values and act as the
    /// boundary. Returns a new array.</summary>
    private static float[] Diffuse(float[] delta, int[][] adj, bool[] mask, int iterations, double lambda)
    {
        var cur = (float[])delta.Clone();
        var nxt = (float[])delta.Clone();
        int n = adj.Length;
        for (int it = 0; it < iterations; it++)
        {
            for (int v = 0; v < n; v++)
            {
                if (!mask[v]) continue;
                var nb = adj[v];
                if (nb.Length == 0) continue;
                double sx = 0, sy = 0, sz = 0;
                foreach (int u in nb) { sx += cur[u * 3]; sy += cur[u * 3 + 1]; sz += cur[u * 3 + 2]; }
                double k = lambda / nb.Length;
                nxt[v * 3] = (float)(cur[v * 3] + k * (sx - nb.Length * cur[v * 3]));
                nxt[v * 3 + 1] = (float)(cur[v * 3 + 1] + k * (sy - nb.Length * cur[v * 3 + 1]));
                nxt[v * 3 + 2] = (float)(cur[v * 3 + 2] + k * (sz - nb.Length * cur[v * 3 + 2]));
            }
            (cur, nxt) = (nxt, cur);
        }
        return cur;
    }

    /// <summary>Umbrella diffusion of a scalar field (jaw weight,
    /// lid angle) inside a mask; same boundary rule as Diffuse.</summary>
    private static float[] DiffuseScalar(float[] field, int[][] adj, bool[] mask, int iterations, double lambda)
    {
        var cur = (float[])field.Clone();
        var nxt = (float[])field.Clone();
        for (int it = 0; it < iterations; it++)
        {
            for (int v = 0; v < field.Length; v++)
            {
                if (!mask[v]) continue;
                var nb = adj[v];
                if (nb.Length == 0) continue;
                double s = 0;
                foreach (int u in nb) s += cur[u];
                nxt[v] = (float)(cur[v] + lambda * (s / nb.Length - cur[v]));
            }
            (cur, nxt) = (nxt, cur);
        }
        return cur;
    }

    private static double BodyPeak(float[] delta, bool[] isBody)
    {
        double peak = 0;
        for (int v = 0; v < isBody.Length; v++)
        {
            if (!isBody[v]) continue;
            double d = Math.Sqrt((double)delta[v * 3] * delta[v * 3] + (double)delta[v * 3 + 1] * delta[v * 3 + 1] + (double)delta[v * 3 + 2] * delta[v * 3 + 2]);
            if (d > peak) peak = d;
        }
        return peak;
    }

    /// <summary>Prepare every driver's smoothed field: scalar
    /// parameter fields for the rotation drivers, delta fields for
    /// the translation drivers. See the section comment for why the
    /// two families are treated differently.</summary>
    public static DeltaSet PrepareDeltas(MhMesh mesh, float[] neutral, Anchors a,
        int iterations = 8, double lambda = 0.5, double rescaleCap = 1.15)
    {
        var adj = BuildAdjacency(mesh);
        var isBody = a.VertGroup.Select(g => g == "body").ToArray();
        var peaks = new Dictionary<string, double>();
        var report = new System.Text.StringBuilder();
        int n = mesh.VertexCount;

        // ---- jaw weight field ----
        var jawRaw = new float[n];
        for (int v = 0; v < n; v++) jawRaw[v] = (float)JawWeight(V(neutral, v), a.VertGroup[v], a);
        var jawSupport = new bool[n];
        for (int v = 0; v < n; v++) jawSupport[v] = isBody[v] && jawRaw[v] > 0.02f;
        var jawMask = Dilate(jawSupport, adj, 6, isBody);
        // The jaw weight field is already C2 except at the lip
        // contact line, where the fade is deliberately sharp;
        // it gets only 3 diffusion iterations (the full 8 pulled
        // the topmost lower-margin vert's weight from 0.56 raw
        // back to 0.35 via its upper-lip neighbours, re-opening
        // the stretch the fade placement had just closed).
        var jawW = DiffuseScalar(jawRaw, adj, jawMask, 3, lambda);
        for (int v = 0; v < n; v++) if (!isBody[v]) jawW[v] = jawRaw[v]; // helpers keep rigid constants
        // ---- lip fold blend ----
        // The mouth is one continuous surface folded at the contact
        // line. The lower-lip FRONT sheet hangs from the margin
        // row: if a margin vert keeps a low weight while the row
        // below it rides the jaw at ~0.9, the sheet stretches
        // across the opening as a membrane (Diag7k face 449: top
        // vert jawW 0.14, bottom row 0.87–0.94, one quad spanning
        // 24 mm posed). No y-fade can fix the whole fold — the
        // margin row interleaves with the upper lip's rows in y,
        // and a hard topological split only moves the stretched
        // quad row to the boundary. So the band's boost is
        // BLENDED, from two different signals by region:
        //   * front lip surface (z > Mz + 1.5 mm): the measured
        //     row fade (Diag7h: lower margin row at +0.5 mm,
        //     upper at +1.4 mm — on the front surface y separates
        //     the rows cleanly);
        //   * inner fold lining (z <= Mz + 1.5 mm): a ramp on
        //     the difference of two surface-distance fields
        //     (euclidean-edge Dijkstra over the mouth window to
        //     unambiguous skull verts at y > +3 mm and jaw verts
        //     at y < -3 mm), 4 mm wide — the lining unfolds
        //     progressively instead of tearing at one row.
        // Even blended, the fold's front quads stretch across a
        // wide opening; Round7's render step culls the worst of
        // them per-pose (see Round7.DropStretched).
        {
            // Two distance fields over the mouth window: surface
            // (euclidean-edge) distance to the nearest unambiguous
            // skull vert (y > +3 mm) and jaw vert (y < -3 mm).
            // A hard watershed assignment was tried first and
            // failed twice over: whichever row of quads straddles
            // the boundary stretches across the whole opening as a
            // curtain, because the surface is continuous and the
            // opening is ~27 mm tall. The fold has to UNFOLD
            // instead: the boost is blended by the distance
            // difference over a 4 mm ramp, so the weight ramps
            // 0 -> 1 across ~4 mm of fold surface and the fold
            // lining curves down into the mouth.
            bool InWin(int v)
            {
                var p = V(neutral, v);
                return isBody[v] && Math.Abs(p.X - a.Mouth.X) < 0.45 && p.Z > a.Mouth.Z - 0.35
                    && p.Y > a.Mouth.Y - 0.10 && p.Y < a.Mouth.Y + 0.10;
            }
            double[] Flood(bool jawSeeds)
            {
                var d = new double[n];
                for (int i = 0; i < n; i++) d[i] = double.MaxValue;
                var pq = new PriorityQueue<int, double>();
                for (int v = 0; v < n; v++)
                {
                    if (!InWin(v)) continue;
                    var p = V(neutral, v);
                    bool seed = jawSeeds ? p.Y < a.Mouth.Y - 0.03 : p.Y > a.Mouth.Y + 0.03;
                    if (seed) { d[v] = 0; pq.Enqueue(v, 0); }
                }
                while (pq.Count > 0)
                {
                    int u = pq.Dequeue();
                    foreach (int w in adj[u])
                    {
                        if (!InWin(w)) continue;
                        var pu = V(neutral, u); var pw = V(neutral, w);
                        double nd = d[u] + Math.Sqrt((pu.X - pw.X) * (pu.X - pw.X) + (pu.Y - pw.Y) * (pu.Y - pw.Y) + (pu.Z - pw.Z) * (pu.Z - pw.Z));
                        if (nd < d[w]) { d[w] = nd; pq.Enqueue(w, nd); }
                    }
                }
                return d;
            }
            var distSkull = Flood(false);
            var distJaw = Flood(true);
            int reassigned = 0;
            for (int v = 0; v < n; v++)
            {
                if (!isBody[v]) continue;
                var p = V(neutral, v);
                if (p.Y < a.Mouth.Y - 0.045 || p.Y > a.Mouth.Y + 0.030) continue;
                if (p.Z < a.Mouth.Z - 0.08) continue; // deep pocket: surgery + tint own it
                if (distSkull[v] >= double.MaxValue / 2 || distJaw[v] >= double.MaxValue / 2) continue;
                double blend;
                if (p.Z > a.Mouth.Z + 0.015)
                {
                    // Front lip surface: here y IS a valid
                    // discriminator — the measured rows (Diag7h)
                    // put the lower margin at +0.5 mm and the
                    // upper margin at +1.4 mm, and the distance
                    // fields misjudge exactly this strip (local
                    // graph paths are asymmetric: vert 512, the
                    // left margin, measured dSkull 4.7 < dJaw 6.0
                    // and was blended to 0.14 while its mirror
                    // vert 513 blended to 1.0). Use the row fade.
                    blend = Quintic((a.Mouth.Y + 0.016 - p.Y) / 0.011);
                }
                else
                {
                    // Inner fold lining: intermediate weights are
                    // correct here — this surface unfolds into the
                    // mouth. Distance-difference ramp.
                    blend = Quintic(Math.Clamp(0.5 + (distSkull[v] - distJaw[v]) / 0.04, 0, 1));
                }
                var (b, _) = JawParts(p, a.VertGroup[v], a);
                var (_, boostFull) = JawParts(p, a.VertGroup[v], a, topFadeOverride: 1.0);
                float target = (float)SMax(b, boostFull * blend);
                if (Math.Abs(target - jawW[v]) > 0.01) reassigned++;
                jawW[v] = target;
            }
            report.AppendLine($"  jaw-open: lip fold blend re-set {reassigned} band verts (front row fade + inner distance ramp)");

        }
        peaks["jaw-open"] = BodyPeak(RawDelta(mesh, neutral, a, "jaw-open"), isBody);
        double marginW = 0; int marginN = 0;
        for (int v = 0; v < n; v++)
            if (isBody[v] && jawRaw[v] > 0.9f) { marginW += jawW[v]; marginN++; }
        report.AppendLine($"  jaw-open: weight plateau retention {(marginN > 0 ? marginW / marginN : 1):F2} over {marginN} verts with raw w > 0.9");

        // ---- lid angle fields, per eye ----
        float[] LidField((double X, double Y, double Z) c, bool upper)
        {
            var raw = new float[n];
            double peak = 0;
            for (int v = 0; v < n; v++)
            {
                if (!isBody[v]) continue;
                var p = V(neutral, v);
                var rel = (X: p.X - c.X, Y: p.Y - c.Y, Z: p.Z - c.Z);
                raw[v] = (float)LidAngle(rel, upper);
                if (Math.Abs(raw[v]) > peak) peak = Math.Abs(raw[v]);
            }
            var support = new bool[n];
            for (int v = 0; v < n; v++) support[v] = isBody[v] && Math.Abs(raw[v]) > 0.5f;
            var mask = Dilate(support, adj, 4, isBody);
            var sm = DiffuseScalar(raw, adj, mask, iterations, lambda);
            double peakAfter = 0;
            for (int v = 0; v < n; v++) if (isBody[v] && Math.Abs(sm[v]) > peakAfter) peakAfter = Math.Abs(sm[v]);
            if (peakAfter > 1e-9 && peak > 1e-9)
            {
                double s = peak / peakAfter;
                for (int v = 0; v < n; v++) if (isBody[v]) sm[v] = (float)(sm[v] * s);
            }
            return sm;
        }
        var lidUpL = LidField(a.EyeL, true); var lidLowL = LidField(a.EyeL, false);
        var lidUpR = LidField(a.EyeR, true); var lidLowR = LidField(a.EyeR, false);
        peaks["blink"] = BodyPeak(RawDelta(mesh, neutral, a, "blink"), isBody);
        peaks["squint"] = BodyPeak(RawDelta(mesh, neutral, a, "squint"), isBody);
        report.AppendLine($"  blink/squint: lid angle fields diffused ({iterations} iters), peaks re-scaled to raw");

        // ---- translation driver deltas ----
        var deltas = new Dictionary<string, float[]>();
        foreach (string name in TranslationDrivers)
        {
            var delta = RawDelta(mesh, neutral, a, name);
            double peak = BodyPeak(delta, isBody);
            peaks[name] = peak;
            if (peak < 1e-9) { deltas[name] = delta; continue; }
            var support = new bool[n];
            for (int v = 0; v < n; v++)
            {
                if (!isBody[v]) continue;
                double d = Math.Sqrt((double)delta[v * 3] * delta[v * 3] + (double)delta[v * 3 + 1] * delta[v * 3 + 1] + (double)delta[v * 3 + 2] * delta[v * 3 + 2]);
                support[v] = d > 0.02 * peak;
            }
            var mask = Dilate(support, adj, 6, isBody);
            var smoothed = Diffuse(delta, adj, mask, iterations, lambda);
            double peakAfter = BodyPeak(smoothed, isBody);
            double rescale = 1.0;
            if (peakAfter > 1e-9)
            {
                rescale = Math.Min(peak / peakAfter, rescaleCap);
                for (int v = 0; v < n; v++)
                {
                    if (!isBody[v]) continue;
                    smoothed[v * 3] = (float)(smoothed[v * 3] * rescale);
                    smoothed[v * 3 + 1] = (float)(smoothed[v * 3 + 1] * rescale);
                    smoothed[v * 3 + 2] = (float)(smoothed[v * 3 + 2] * rescale);
                }
            }
            report.AppendLine($"  {name}: peak {peak * 100:F1} mm, after diffusion {peakAfter * 100:F1} mm, rescale x{rescale:F2}");
            deltas[name] = smoothed;
        }
        return new DeltaSet
        {
            Deltas = deltas, Peaks = peaks, Adj = adj, IsBody = isBody,
            JawW = jawW, LidUpL = lidUpL, LidLowL = lidLowL, LidUpR = lidUpR, LidLowR = lidLowR,
            Report = report.ToString(),
        };
    }

    /// <summary>Pose from the smoothed fields: jaw rotation by the
    /// diffused weight field, lid rotations by the diffused angle
    /// fields (both applied exactly, in round-6 order), then the
    /// translation deltas summed, with cross-diffusion inside the
    /// overlap zone of >= 2 active translation drivers.</summary>
    public static float[] Pose(MhMesh mesh, float[] neutral, Anchors a, DeltaSet ds, params (string Name, double W)[] exprs)
    {
        double W(string n) => exprs.Where(e => e.Name == n).Sum(e => e.W);
        double jaw = W("jaw-open"), blink = W("blink"), squint = W("squint");
        var pos = (float[])neutral.Clone();
        int n = mesh.VertexCount;

        if (jaw > 0)
        {
            for (int v = 0; v < n; v++)
            {
                var p = V(pos, v);
                var q = p;
                double w = ds.JawW[v];
                if (w > 0) q = RotX(q, a.JawPivot, 28.0 * jaw * w);
                if (a.VertGroup[v] == "helper-tongue")
                {
                    double sy = a.TongueCentre.Y + (q.Y - a.TongueCentre.Y) * 0.5;
                    q = (q.X, sy - 0.16 * jaw, q.Z - 0.03 * jaw);
                }
                pos[v * 3] = (float)q.X; pos[v * 3 + 1] = (float)q.Y; pos[v * 3 + 2] = (float)q.Z;
            }
        }
        if (blink > 0 || squint > 0)
        {
            for (int v = 0; v < n; v++)
            {
                var q = V(pos, v);
                foreach (var (c, up, low) in new[] { (a.EyeL, ds.LidUpL, ds.LidLowL), (a.EyeR, ds.LidUpR, ds.LidLowR) })
                {
                    double ang = up[v] * blink + up[v] * squint * 0.35
                               + low[v] * blink + low[v] * squint * 0.9;
                    if (ang != 0) q = RotX(q, c, ang);
                }
                pos[v * 3] = (float)q.X; pos[v * 3 + 1] = (float)q.Y; pos[v * 3 + 2] = (float)q.Z;
            }
        }
        var active = exprs.Where(e => e.W > 0.001 && ds.Deltas.ContainsKey(e.Name)).ToList();
        if (active.Count > 0)
        {
            var combined = new float[neutral.Length];
            foreach (var (name, w) in active)
            {
                var d = ds.Deltas[name];
                for (int i = 0; i < combined.Length; i++) combined[i] += (float)(d[i] * w);
            }
            if (active.Count >= 2)
            {
                var overlap = new bool[n];
                for (int v = 0; v < n; v++)
                {
                    if (!ds.IsBody[v]) continue;
                    int hits = 0;
                    foreach (var (name, _) in active)
                    {
                        var d = ds.Deltas[name];
                        double m = Math.Sqrt((double)d[v * 3] * d[v * 3] + (double)d[v * 3 + 1] * d[v * 3 + 1] + (double)d[v * 3 + 2] * d[v * 3 + 2]);
                        if (m > 0.05 * ds.Peaks[name]) hits++;
                    }
                    overlap[v] = hits >= 2;
                }
                var mask = Dilate(overlap, ds.Adj, 3, ds.IsBody);
                combined = Diffuse(combined, ds.Adj, mask, 8, 0.5);
            }
            for (int i = 0; i < pos.Length; i++) pos[i] += combined[i];
        }
        return pos;
    }

    public static float[] Pose(MhMesh mesh, float[] neutral, Anchors a, params (string Name, double W)[] exprs)
        => Pose(mesh, neutral, a, PrepareDeltas(mesh, neutral, a), exprs);


    /// <summary>Move the fitted eyelash proxy with the pose (unchanged
    /// from round 6 except it now reads the C2 LidAngle).</summary>
    public static RenderMesh PoseLashes(RenderMesh fitted, MhClo clo, float[] neutral, float[] posed, Anchors a, double blinkWeight)
    {
        var p = (float[])fitted.Positions.Clone();
        for (int k = 0; k < clo.VertMap.Length; k++)
        {
            int b = clo.VertMap[k];
            var anchorN = V(neutral, b);
            var anchorP = V(posed, b);
            var off = (X: p[k * 3] - anchorN.X, Y: p[k * 3 + 1] - anchorN.Y, Z: p[k * 3 + 2] - anchorN.Z);
            if (blinkWeight > 0)
            {
                foreach (var c in new[] { a.EyeL, a.EyeR })
                {
                    var rel = (X: anchorN.X - c.X, Y: anchorN.Y - c.Y, Z: anchorN.Z - c.Z);
                    double ang = (LidAngle(rel, true) + LidAngle(rel, false)) * blinkWeight * 0.45;
                    if (ang != 0)
                    {
                        var r = RotX((anchorN.X + off.X, anchorN.Y + off.Y, anchorN.Z + off.Z), c, ang);
                        off = (X: r.X - anchorN.X, Y: r.Y - anchorN.Y, Z: r.Z - anchorN.Z);
                    }
                }
            }
            double tuck = 1.0 - 0.70 * blinkWeight;
            p[k * 3] = (float)(anchorP.X + off.X * tuck);
            p[k * 3 + 1] = (float)(anchorP.Y + off.Y * tuck);
            p[k * 3 + 2] = (float)(anchorP.Z + off.Z * tuck);
        }
        return new RenderMesh { Positions = p, Uvs = fitted.Uvs, Quads = fitted.Quads, Groups = fitted.Groups, VertexTint = fitted.VertexTint, VertexAlpha = fitted.VertexAlpha };
    }

    /// <summary>The mouth cavity shell. Round 7 moves it back and
    /// widens it: with the membrane retracted (MouthSurgery), the
    /// shell's front cap must sit BEHIND the tongue front (−14.3 mm
    /// rel mouth) or it hides the tongue — centre z −0.46, radii
    /// (0.30, 0.185·(1+0.25·jaw), 0.28) puts the cap at −18 mm and
    /// the sides at ±30 mm, just inside the mouth's ±31 mm span, so
    /// it still plugs every sightline past the funnel.</summary>
    public static RenderMesh MouthCavity(Anchors a, double jawWeight)
    {
        var cRaw = (X: a.Mouth.X, Y: a.Mouth.Y - 0.06, Z: a.Mouth.Z - 0.58);
        var cRot = RotX(cRaw, a.JawPivot, 28.0 * 0.85 * jawWeight);
        var c = (X: cRot.X, Y: cRot.Y, Z: cRot.Z);
        var r = (X: 0.27, Y: 0.16 * (1 + 0.25 * jawWeight), Z: 0.26);
        int seg = 20, rings = 12;
        var pos = new List<float>(); var uv = new List<float>();
        for (int j = 0; j <= rings; j++)
        {
            double phi = Math.PI * j / rings;
            for (int i = 0; i <= seg; i++)
            {
                double t = 2 * Math.PI * i / seg;
                pos.Add((float)(c.X + r.X * Math.Sin(phi) * Math.Cos(t)));
                pos.Add((float)(c.Y + r.Y * Math.Cos(phi)));
                pos.Add((float)(c.Z + r.Z * Math.Sin(phi) * Math.Sin(t)));
                uv.Add(0.5f); uv.Add(0.5f);
            }
        }
        var quads = new List<int>(); var groups = new List<string>();
        for (int j = 0; j < rings; j++)
            for (int i = 0; i < seg; i++)
            {
                int A = j * (seg + 1) + i, B = A + 1, C = A + seg + 1, D = C + 1;
                quads.Add(A); quads.Add(D); quads.Add(B); quads.Add(C);
                groups.Add("mouth-cavity");
            }
        return new RenderMesh { Positions = pos.ToArray(), Uvs = uv.ToArray(), Quads = quads.ToArray(), Groups = groups.ToArray() };
    }
}
