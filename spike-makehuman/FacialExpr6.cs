namespace MhSpike;

/// <summary>
/// Round 6, task 3 — expressions on the MakeHuman topology.
///
/// Source check first: MakeHuman ships no per-expression morph targets
/// for the face (its expression system is poseunits — BVH bone motion
/// for the default rig, unusable here without skinning weights), and
/// the community asset tree has no expression target set either. So,
/// per the fallback the task allows, the six drivers of the main
/// pipeline (HeadCage.fs `Expressions`: smile, brow-raise, brow-lower,
/// jaw-open, blink, squint — same names, same 0..1 weight convention)
/// are rebuilt directly on the MH topology as anatomical displacement
/// fields anchored to measured landmarks:
///
///   blink      — upper lid verts rotate about the eyeball centre's
///                horizontal axis, weight peaking at the lid margin so
///                the margin travels to meet the lower lid; lower lid
///                rises slightly. Fitted lashes follow their anchors.
///   jaw-open   — everything in the jaw zone rotates about the jaw
///                pivot (morphed joint-jaw centroid); lower teeth and
///                tongue take the full rotation, upper teeth none.
///   smile      — mouth corners up/back/out on a Gaussian field, lip
///                band dragged along, cheeks raised.
///   brow-raise — brow band up. brow-lower — inner brow down/in.
///   squint     — lower lid raised part-way (same rotation machinery
///                as blink, smaller angle) + cheek raise.
///
/// Everything is computed over the FULL base-mesh vertex array, so the
/// teeth/tongue helpers (same array) ride along consistently; the
/// fitted eyelash proxy follows via its .mhclo anchor vertices.
/// </summary>
public static class FacialExpr6
{
    public sealed class Anchors
    {
        public required (double X, double Y, double Z) EyeL, EyeR, JawPivot, Mouth, CornerL, CornerR;
        public required (double X, double Y, double Z) TongueCentre;
        public required string[] VertGroup;
    }

    private static (double X, double Y, double Z) V(float[] p, int i) => (p[i * 3], p[i * 3 + 1], p[i * 3 + 2]);
    private static double Gauss(double d, double s) => Math.Exp(-(d * d) / (2 * s * s));
    private static double Smooth(double a, double b, double x)
    { double t = Math.Clamp((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t); }
    private static double Dist((double X, double Y, double Z) a, (double X, double Y, double Z) b)
    { double dx = a.X - b.X, dy = a.Y - b.Y, dz = a.Z - b.Z; return Math.Sqrt(dx * dx + dy * dy + dz * dz); }

    public static Anchors ComputeAnchors(MhMesh mesh, float[] pos, HeadFrame frame)
    {
        var vg = EyeFit.VertexGroups(mesh);
        // Pivot: the anatomical hinge (TMJ), NOT the joint-jaw centroid.
        // Measured on this morph, the joint-jaw group centroid sits at
        // (+0.6, -21.8, -14.2) mm relative to the mouth centre — the
        // middle of the jaw body, not the hinge. Rotating around it
        // arced the lower teeth UP through the palate and thrust the
        // mouth floor forward (round-6 runs 2-6). The TMJ sits roughly
        // at mouth height, ~52 mm behind the lip plane (ear position).
        _ = EyeFit.GroupVerts(mesh, "joint-jaw"); // measured, not used as pivot
        var jaw = (frame.Mouth.X, frame.Mouth.Y + 0.02, frame.Mouth.Z - 0.52);

        // Mouth corners: extreme-x body verts in the lip band.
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

    /// <summary>Rotate a point about the X axis through `pivot` by `deg` degrees
    /// (in the YZ plane, positive angle raises the front).</summary>
    private static (double X, double Y, double Z) RotX((double X, double Y, double Z) p, (double X, double Y, double Z) pivot, double deg)
    {
        double t = deg * Math.PI / 180.0, c = Math.Cos(t), s = Math.Sin(t);
        double y = p.Y - pivot.Y, z = p.Z - pivot.Z;
        return (p.X, pivot.Y + y * c - z * s, pivot.Z + y * s + z * c);
    }

    /// <summary>Blink rotation angle (degrees) that applies to a point at
    /// `rel` from an eye centre; 0 outside the lid zone. Shared with the
    /// lash follower.</summary>
    public static double LidAngle((double X, double Y, double Z) rel, bool upper)
    {
        double r = Math.Sqrt(rel.X * rel.X + rel.Y * rel.Y + rel.Z * rel.Z);
        if (r > 0.36 || rel.Z < -0.06) return 0;
        double phi = Math.Atan2(rel.Y, rel.Z) * 180.0 / Math.PI;
        if (upper)
        {
            if (phi < -25) return 0;
            double w = Math.Exp(-Math.Pow((phi - 16) / 40.0, 2));
            return 48.0 * w;
        }
        else
        {
            double w = Math.Exp(-Math.Pow((phi + 32) / 24.0, 2));
            return -10.0 * w;
        }
    }

    /// <summary>Apply a weighted set of named expressions to a full
    /// base-mesh position array. Names are the main pipeline's.</summary>
    public static float[] Pose(MhMesh mesh, float[] neutral, Anchors a, params (string Name, double W)[] exprs)
    {
        var pos = (float[])neutral.Clone();
        double W(string n) => exprs.Where(e => e.Name == n).Sum(e => e.W);

        double blink = W("blink"), squint = W("squint"), jaw = W("jaw-open"),
               smile = W("smile"), browUp = W("brow-raise"), browDown = W("brow-lower"),
               lipRound = W("lip-round"); // vowel /u/ only, not a mainline driver

        for (int v = 0; v < mesh.VertexCount; v++)
        {
            var p = V(neutral, v);
            string g = a.VertGroup[v];
            var q = p;

            // ---- jaw: full rotation for lower teeth / tongue, field for body ----
            if (jaw > 0)
            {
                double w;
                if (g == "helper-lower-teeth") w = 1.0;
                else if (g == "helper-tongue") w = 0.35; // tongue follows the jaw only part-way
                else if (g == "helper-upper-teeth") w = 0.0;
                else
                {
                    var rel = (X: p.X - a.JawPivot.X, Y: p.Y - a.JawPivot.Y, Z: p.Z - a.JawPivot.Z);
                    w = Smooth(0.10, -0.32, rel.Y) * Smooth(1.10, 0.85, Math.Sqrt(rel.X * rel.X + rel.Y * rel.Y + rel.Z * rel.Z));
                    if (p.Z < a.JawPivot.Z - 0.60) w = 0; // keep the neck behind the pivot still
                    // Mouth zone rides rigidly: lower-lip band + mouth floor.
                    double mx = Math.Abs(p.X - a.Mouth.X), mz = a.Mouth.Z - p.Z;
                    if (p.Y < a.Mouth.Y - 0.005 && p.Y > a.Mouth.Y - 0.20 && mx < 0.38 && mz > -0.10 && mz < 0.50)
                        w = Math.Max(w, Smooth(0.42, 0.34, mx) * Smooth(0.55, 0.42, mz));
                }
                if (w > 0) q = RotX(q, a.JawPivot, 28.0 * jaw * w);
                // The MH mouth is a shallow pocket: its floor (body verts
                // behind the lip plane) stays in front of the teeth when
                // the jaw rotates, hiding them behind a skin-pink shelf
                // (round-6 runs 2-7). Drop the pocket floor below the
                // lower-teeth line as the jaw opens.
                if (g == "body" && jaw > 0)
                {
                    double mz2 = a.Mouth.Z - p.Z;
                    if (p.Y < a.Mouth.Y + 0.02 && p.Y > a.Mouth.Y - 0.22 && Math.Abs(p.X - a.Mouth.X) < 0.40 && mz2 > 0.10)
                        q = (q.X, q.Y - 0.11 * jaw * Smooth(0.10, 0.30, mz2), q.Z);
                }
                if (g == "helper-tongue" && jaw > 0)
                {
                    // The MH tongue is a closed-mouth cavity filler (26 mm
                    // tall); squashed to half height around its own centre
                    // and settled down/back it reads as a tongue resting
                    // on the mouth floor instead of a slab filling the
                    // opening (round-6 runs 3-5).
                    double sy = a.TongueCentre.Y + (q.Y - a.TongueCentre.Y) * 0.5;
                    q = (q.X, sy - 0.10 * jaw, q.Z - 0.12 * jaw);
                }
            }

            // ---- lids: blink + squint, both eyes ----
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
                // lip band dragged toward the corners' lift
                double dm = Dist(q, a.Mouth);
                if (dm < 0.34 && q.Z > a.Mouth.Z - 0.14)
                    q = (q.X, q.Y + 0.020 * Gauss(dm, 0.30) * smile, q.Z - 0.008 * Gauss(dm, 0.30) * smile);
                // cheek raise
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
                    if (Math.Abs(dx) < 0.46 && dy > 0.06 && dy < 0.62 && q.Z > c.Z - 0.30)
                    {
                        double wBand = Gauss(dy - 0.27, 0.17) * Gauss(dx, 0.40);
                        q = (q.X, q.Y + 0.055 * wBand * browUp, q.Z);
                        // lower: inner third drops and pulls to the midline
                        double inner = Gauss(Math.Abs(q.X) - 0.02, 0.20);
                        double wLow = wBand * (0.45 + 0.55 * inner);
                        q = (q.X - Math.Sign(q.X) * 0.010 * wLow * browDown,
                             q.Y - 0.042 * wLow * browDown,
                             q.Z + 0.006 * wLow * browDown);
                    }
                }
            }

            // ---- lip rounding (/u/) ----
            if (lipRound > 0)
            {
                double dm = Dist(q, a.Mouth);
                if (dm < 0.30 && q.Z > a.Mouth.Z - 0.13)
                {
                    double wgt = Gauss(dm, 0.20);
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

    /// <summary>Move the fitted eyelash proxy with the pose: each lash
    /// vertex rides its .mhclo anchor's displacement, and its offset from
    /// the anchor is rotated by the anchor's blink angle so the lashes
    /// swing with the lid instead of sliding.</summary>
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
            double tuck = 1.0 - 0.70 * blinkWeight; // closed eye: lashes tuck short onto the lid
            p[k * 3] = (float)(anchorP.X + off.X * tuck);
            p[k * 3 + 1] = (float)(anchorP.Y + off.Y * tuck);
            p[k * 3 + 2] = (float)(anchorP.Z + off.Z * tuck);
        }
        return new RenderMesh { Positions = p, Uvs = fitted.Uvs, Quads = fitted.Quads, Groups = fitted.Groups, VertexTint = fitted.VertexTint, VertexAlpha = fitted.VertexAlpha };
    }

    /// <summary>The mouth cavity: an inward-facing ellipsoid shell behind
    /// the lips so an open jaw shows a dark mouth interior instead of the
    /// inside of the head. Jaw weight sinks and stretches it slightly.</summary>
    public static RenderMesh MouthCavity(Anchors a, double jawWeight)
    {
        var cRaw = (X: a.Mouth.X, Y: a.Mouth.Y - 0.02, Z: a.Mouth.Z - 0.33);
        var cRot = RotX(cRaw, a.JawPivot, 28.0 * 0.85 * jawWeight);
        var c = (X: cRot.X, Y: cRot.Y, Z: cRot.Z);
        var r = (X: 0.25, Y: 0.155 * (1 + 0.25 * jawWeight), Z: 0.27);
        int seg = 20, rings = 12;
        var pos = new List<float>(); var uv = new List<float>();
        for (int j = 0; j <= rings; j++)
        {
            double phi = Math.PI * j / rings; // 0 top → π bottom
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
                quads.Add(A); quads.Add(D); quads.Add(B); quads.Add(C); // reversed: we see the inside
                groups.Add("mouth-cavity");
            }
        return new RenderMesh { Positions = pos.ToArray(), Uvs = uv.ToArray(), Quads = quads.ToArray(), Groups = groups.ToArray() };
    }
}
