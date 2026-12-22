namespace MhSpike;

/// <summary>
/// Round 3: OUR simulated hair — the replacement for the round-2 static
/// cap+curtain. Pipeline:
///   * guide strands are rooted by area-weighted sampling of the scalp
///     quads (the same ScalpMask the cap uses), root normal = interpolated
///     vertex normal; strands on the hairline ring are flagged and grown
///     short ("baby hair") with a stronger alpha ramp;
///   * each strand is a particle chain integrated with Verlet + PBD
///     constraint projection (the XPBD family: distance constraints are
///     rigid, bend constraints between i and i+2 run at reduced
///     stiffness) under gravity;
///   * VOLUME COLLISION (the hard requirement): every particle is
///     projected out of the head SDF (HeadSdf) to a per-strand layer
///     offset — offset = f(layer, t along strand), layer ∈ [0,1] per
///     strand — so strands stack into a shell of real thickness around
///     the skull instead of lying on one surface. The hair silhouette at
///     rest is therefore the skull silhouette dilated by the offset
///     field, not the skull silhouette. Neck and shoulders are inside the
///     same SDF grid, so long strands land on them.
///   * rendering geometry: camera-facing ribbon cards per segment with a
///     procedural streak texture; width tapers root→tip.
/// No self-collision between strands (documented limitation); density and
/// the under-cap carry the coverage instead.
/// </summary>
public sealed class Strand
{
    public required double[] Pts;      // n*3 world positions, root first
    public double Tint = 1.0;
    public bool Hairline;
    public double Layer;
    public int Clump = -1;             // round 4: groom clump id (-1 = ungroomed legacy path)
}

public sealed class HairSim
{
    public required List<Strand> Strands;
    public int ParticleCount;
    public double SettleDelta;
    public int CollisionViolations;    // particles still inside their offset at the end (should be ~0 with collision on)

    public static HairSim Simulate(MhMesh mesh, float[] pos, HeadFrame frame, HeadSdf sdf,
        HairParams hp, int guideCount, bool collide, GroomSpec? groom = null, int stepsOverride = -1)
    {
        var normals = HeadFrame.VertexNormals(mesh, pos, bodyOnly: true);
        var (isScalp, boundary, bodyQuads) = OurHair.ScalpMask(mesh, pos, frame);
        var rng = new Noise.Rng(hp.Seed * 7919 + 13);

        // --- Root sampling over scalp triangles (area-weighted). ---
        var tris = new List<(int A, int B, int C, double Area, bool Hairline)>();
        void AddTri(int a, int b, int c)
        {
            if (!isScalp[a] || !isScalp[b] || !isScalp[c]) return;
            double ux = pos[b * 3] - pos[a * 3], uy = pos[b * 3 + 1] - pos[a * 3 + 1], uz = pos[b * 3 + 2] - pos[a * 3 + 2];
            double vx = pos[c * 3] - pos[a * 3], vy = pos[c * 3 + 1] - pos[a * 3 + 1], vz = pos[c * 3 + 2] - pos[a * 3 + 2];
            double area = 0.5 * Math.Sqrt(Sq(uy * vz - uz * vy) + Sq(uz * vx - ux * vz) + Sq(ux * vy - uy * vx));
            if (area <= 1e-9) return;
            tris.Add((a, b, c, area, boundary.Contains(a) || boundary.Contains(b) || boundary.Contains(c)));
        }
        foreach (int q in bodyQuads)
        {
            int a = mesh.QuadIndices[q * 4], b = mesh.QuadIndices[q * 4 + 1],
                c = mesh.QuadIndices[q * 4 + 2], d = mesh.QuadIndices[q * 4 + 3];
            AddTri(a, b, c); AddTri(a, c, d);
        }
        double totalArea = tris.Sum(t => t.Area);
        var cum = new double[tris.Count];
        double acc = 0;
        for (int i = 0; i < tris.Count; i++) { acc += tris[i].Area; cum[i] = acc; }

        (double X, double Y, double Z) P(int v) => (pos[v * 3], pos[v * 3 + 1], pos[v * 3 + 2]);
        (double X, double Y, double Z) N(int v) => (normals[v * 3], normals[v * 3 + 1], normals[v * 3 + 2]);

        // --- Build strands (rest chains). ---
        var strands = new List<Strand>();
        var chains = new List<(int Start, int Count, int StrandIdx)>();
        var px = new List<double>(); var py = new List<double>(); var pz = new List<double>();
        var restSeg = new List<double>();   // per particle (segment length to previous; 0 at roots)
        var restBend = new List<double>();  // per particle (rest |p[i]-p[i-2]|; 0 where n/a)
        var partT = new List<double>();     // per particle t along strand
        var partOff = new List<double>();   // per particle collision offset target
        var partFront = new List<double>(); // per particle root "frontness" (styling-force weight)
        var partLat = new List<double>();   // per particle signed lateral styling force weight
        var partClumpKey = new List<int>(); // per particle clump*16 + t-bucket (round 4 cohesion); -1 = ungroomed
        double layerDepth = 0.185 * Math.Min(1.0, hp.Length / 1.2);

        // ---- Round 4 groomed build (design layer in HairGroom.cs). ----
        // Same root sampler and the same downstream lists as the legacy
        // path; what differs is WHERE the design comes from: a part line,
        // a descent gate, a length map, and clumps that share flow/length/
        // tint and cohere in the sim.
        void BuildGroomed()
        {
            var g = groom!;
            // Phase A: sample roots (identical sampler to the legacy path).
            var roots = new List<(double X, double Y, double Z, double NX, double NY, double NZ, bool Hairline, double Layer)>();
            for (int s = 0; s < guideCount; s++)
            {
                double pick = rng.Unit() * totalArea;
                int ti = Array.BinarySearch(cum, pick); if (ti < 0) ti = ~ti; if (ti >= tris.Count) ti = tris.Count - 1;
                var tri = tris[ti];
                double r1 = Math.Sqrt(rng.Unit()), r2 = rng.Unit();
                double wa = 1 - r1, wb = r1 * (1 - r2), wc = r1 * r2;
                var A = P(tri.A); var B = P(tri.B); var C = P(tri.C);
                var root = (X: wa * A.X + wb * B.X + wc * C.X, Y: wa * A.Y + wb * B.Y + wc * C.Y, Z: wa * A.Z + wb * B.Z + wc * C.Z);
                var na = N(tri.A); var nb = N(tri.B); var nc = N(tri.C);
                var nrm = Norm((wa * na.X + wb * nb.X + wc * nc.X, wa * na.Y + wb * nb.Y + wc * nc.Y, wa * na.Z + wb * nb.Z + wc * nc.Z));
                if (nrm.X == 0 && nrm.Y == 0 && nrm.Z == 0) continue;
                double layer = (Noise.Hash(s, 31, 7, hp.Seed) & 0xFFFF) / 65535.0;
                roots.Add((root.X, root.Y, root.Z, nrm.X, nrm.Y, nrm.Z, tri.Hairline, layer));
            }
            // Phase B: clumps by quantised root position; per-clump centres.
            var clumpIds = new Dictionary<(int, int, int), int>();
            var clumpCentre = new List<(double X, double Y, double Z)>();
            var clumpCount = new List<int>();
            var strandClump = new int[roots.Count];
            for (int i = 0; i < roots.Count; i++)
            {
                var r = roots[i];
                var key = ((int)Math.Round(r.X / g.ClumpCell), (int)Math.Round(r.Y / g.ClumpCell), (int)Math.Round(r.Z / g.ClumpCell));
                if (!clumpIds.TryGetValue(key, out int cid))
                {
                    cid = clumpCentre.Count;
                    clumpIds[key] = cid;
                    clumpCentre.Add((0, 0, 0));
                    clumpCount.Add(0);
                }
                strandClump[i] = cid;
                var c = clumpCentre[cid];
                clumpCentre[cid] = (c.X + r.X, c.Y + r.Y, c.Z + r.Z);
                clumpCount[cid]++;
            }
            for (int cid = 0; cid < clumpCentre.Count; cid++)
            {
                var c = clumpCentre[cid]; int cnt = clumpCount[cid];
                clumpCentre[cid] = (c.X / cnt, c.Y / cnt, c.Z / cnt);
            }
            double partX = frame.Centre.X + g.PartOffset;

            // Phase C: chains, groomed flow.
            for (int i = 0; i < roots.Count; i++)
            {
                var r = roots[i];
                int cid = strandClump[i];
                var cc = clumpCentre[cid];
                double relZ = r.Z - frame.Centre.Z, relY = r.Y - frame.Centre.Y;
                double sweep = Math.Clamp((relZ / frame.Radius - 0.02) / 0.55, 0, 1)
                             * Math.Clamp((relY / frame.Radius + 0.55) / 0.8, 0, 1);
                double frontness = Math.Clamp((relZ / frame.Radius + 0.15) / 0.75, 0, 1);
                // Side is decided by the CLUMP centre (a lock does not split
                // at the part line); the root only breaks near-part ties.
                double sideRef = Math.Abs(cc.X - partX) > 0.04 ? cc.X : r.X;
                double sideSign = sideRef >= partX ? 1 : -1;
                double partDist = Math.Abs(r.X - partX);
                double latWeight = frontness * Math.Clamp(partDist / 0.5 + 0.35, 0, 1);
                double latForce = sideSign * frontness * Math.Clamp(1 - partDist / 0.75, 0, 1) * 1.15;
                double temple = Math.Clamp((Math.Abs(r.X - frame.Centre.X) - 0.42) / 0.30, 0, 1) * frontness;

                // Length design (see HairGroom.cs).
                double clumpJitter = 0.90 + 0.20 * ((Noise.Hash(cid, 3, 91, hp.Seed) & 0xFFFF) / 65535.0);
                double ownJitter = 0.82 + 0.36 * ((Noise.Hash(i, 3, 91, hp.Seed) & 0xFFFF) / 65535.0);
                double lenJitter = 0.35 * ownJitter + 0.65 * clumpJitter;
                if (g.TightHairlineJitter && r.Hairline)
                    lenJitter = 0.95 + 0.10 * ((Noise.Hash(i, 3, 91, hp.Seed) & 0xFFFF) / 65535.0);
                double lenMul = 1.0;
                if (r.Hairline) lenMul = frontness > 0.5 ? Math.Max(0.45, g.FrontLenMul) : 0.45;
                else if (frontness > 0.55) lenMul = g.FrontTopLenMul;
                if (g.FadeLow < 1.0)
                {
                    double hf = Math.Clamp((relY / frame.Radius + 0.35) / 0.75, 0, 1);
                    hf = hf * hf * (3 - 2 * hf);
                    lenMul *= g.FadeLow + (1 - g.FadeLow) * hf;
                }
                double len = hp.Length * lenJitter * lenMul;
                int nSeg = Math.Clamp((int)Math.Round(len / 0.17), 4, 14);
                double segLen = len / nSeg;
                double topness = Math.Clamp(relY / frame.Radius, 0, 1);

                var dir = Norm((
                    r.NX * (0.55 - 0.22 * sweep) + sideSign * 0.18 * frontness + (rng.Unit() - 0.5) * 0.06,
                    r.NY * (0.55 - 0.30 * sweep) + 0.16 * sweep - (0.62 - 0.40 * sweep),
                    r.NZ * (0.55 - 0.22 * sweep) - 0.85 * sweep + g.TopForward * topness * 0.45));

                int start = px.Count;
                var pts = new double[(nSeg + 1) * 3];
                var cur = (X: r.X + r.NX * 0.03, Y: r.Y + r.NY * 0.03, Z: r.Z + r.NZ * 0.03);
                var d = dir;
                for (int k = 0; k <= nSeg; k++)
                {
                    px.Add(cur.X); py.Add(cur.Y); pz.Add(cur.Z);
                    pts[k * 3] = cur.X; pts[k * 3 + 1] = cur.Y; pts[k * 3 + 2] = cur.Z;
                    restSeg.Add(k == 0 ? 0 : segLen);
                    restBend.Add(0);
                    double t = k / (double)nSeg;
                    partT.Add(t);
                    partOff.Add(OffsetAt(t, r.Layer, layerDepth));
                    partFront.Add(frontness);
                    partLat.Add(latForce);
                    partClumpKey.Add(cid * 16 + (int)Math.Round(t * 10));
                    if (k < nSeg)
                    {
                        var pn = Norm((cur.X - frame.Centre.X, (cur.Y - frame.Centre.Y) / 0.95, cur.Z - frame.Centre.Z));
                        // Descent gate: a front strand may not descend
                        // until it has cleared the face width laterally or
                        // moved behind the ear plane. While gated, downward
                        // flow is 10% and lateral flow is boosted — the
                        // strand travels the forehead arc and out past the
                        // temple first.
                        double dxCur = Math.Abs(cur.X - frame.Centre.X);
                        double clearLat = Math.Clamp((dxCur - g.GateWidth) / 0.22, 0, 1);
                        double behind = Math.Clamp(-(cur.Z - frame.Centre.Z) / 0.25, 0, 1);
                        double gate = frontness > 0.35 ? Math.Max(clearLat, behind) : 1.0;
                        double downW = 0.10 + 0.90 * gate;
                        double latBoost = 1.0 + 1.1 * (1 - gate) * frontness;
                        var f = (X: sideSign * latWeight * 0.95 * latBoost,
                                 Y: -0.62 * downW,
                                 Z: -(0.80 * (0.35 + 0.65 * frontness) + 0.15) - 0.45 * temple + g.TopForward * topness);
                        double fn = f.X * pn.X + f.Y * pn.Y + f.Z * pn.Z;
                        var ft = Norm((f.X - pn.X * fn, f.Y - pn.Y * fn, f.Z - pn.Z * fn));
                        if (ft.X == 0 && ft.Y == 0 && ft.Z == 0) ft = (0, -1, 0);
                        d = Norm((d.X + (ft.X - d.X) * 0.32, d.Y + (ft.Y - d.Y) * 0.32, d.Z + (ft.Z - d.Z) * 0.32));
                        cur = (cur.X + d.X * segLen, cur.Y + d.Y * segLen, cur.Z + d.Z * segLen);
                    }
                }
                for (int k = 2; k <= nSeg; k++)
                {
                    double dx = pts[k * 3] - pts[(k - 2) * 3], dy = pts[k * 3 + 1] - pts[(k - 2) * 3 + 1], dz = pts[k * 3 + 2] - pts[(k - 2) * 3 + 2];
                    restBend[start + k] = Math.Sqrt(dx * dx + dy * dy + dz * dz);
                }
                chains.Add((start, nSeg + 1, strands.Count));
                double tintH = 0.5 * ((Noise.Hash(i, 7, 3, hp.Seed) & 0xFFFF) / 65535.0)
                             + 0.5 * ((Noise.Hash(cid, 7, 3, hp.Seed) & 0xFFFF) / 65535.0);
                strands.Add(new Strand
                {
                    Pts = pts,
                    Tint = 0.82 + 0.34 * tintH,
                    Hairline = r.Hairline,
                    Layer = r.Layer,
                    Clump = cid,
                });
            }
        }

        if (groom is not null) BuildGroomed();
        else for (int s = 0; s < guideCount; s++)
        {
            double pick = rng.Unit() * totalArea;
            int ti = Array.BinarySearch(cum, pick); if (ti < 0) ti = ~ti; if (ti >= tris.Count) ti = tris.Count - 1;
            var tri = tris[ti];
            double r1 = Math.Sqrt(rng.Unit()), r2 = rng.Unit();
            double wa = 1 - r1, wb = r1 * (1 - r2), wc = r1 * r2;
            var A = P(tri.A); var B = P(tri.B); var C = P(tri.C);
            var root = (X: wa * A.X + wb * B.X + wc * C.X, Y: wa * A.Y + wb * B.Y + wc * C.Y, Z: wa * A.Z + wb * B.Z + wc * C.Z);
            var na = N(tri.A); var nb = N(tri.B); var nc = N(tri.C);
            var nrm = Norm((wa * na.X + wb * nb.X + wc * nc.X, wa * na.Y + wb * nb.Y + wc * nc.Y, wa * na.Z + wb * nb.Z + wc * nc.Z));
            if (nrm.X == 0 && nrm.Y == 0 && nrm.Z == 0) continue;

            double layer = (Noise.Hash(s, 31, 7, hp.Seed) & 0xFFFF) / 65535.0;
            double lenJitter = 0.82 + 0.36 * ((Noise.Hash(s, 3, 91, hp.Seed) & 0xFFFF) / 65535.0);
            double len = hp.Length * lenJitter * (tri.Hairline ? 0.45 : 1.0);
            int nSeg = Math.Clamp((int)Math.Round(len / 0.17), 4, 14);
            double segLen = len / nSeg;

            // Initial comb direction, driven by WHERE the root sits, not
            // just its normal: `sweep` is 0 at the back/sides and 1 at the
            // front hairline and front-top. Iteration 1 keyed the sweep off
            // the normal's Y, so the front hairline ring (normals pointing
            // forward, Y < 0.25) took the "fall straight down" branch and
            // the whole front fell as a veil in front of the face. Front
            // strands now arc BACK over the crown first (slow curve-down
            // rate below) and only then descend — behind the hairline, the
            // way unstyled long hair actually leaves the forehead.
            double relZ = root.Z - frame.Centre.Z, relY = root.Y - frame.Centre.Y;
            double sweep = Math.Clamp((relZ / frame.Radius - 0.02) / 0.55, 0, 1)
                         * Math.Clamp((relY / frame.Radius + 0.55) / 0.8, 0, 1);
            // Frontness for the fall line (temples included): how far in
            // front of the ear plane this strand's root sits.
            double frontness = Math.Clamp((relZ / frame.Radius + 0.15) / 0.75, 0, 1);
            // Comb-field parameters (iteration 3): which side of the centre
            // part this strand belongs to, and how strongly the flow pushes
            // it laterally. Near-centre roots get a hash-assigned side —
            // without it they have no reason to leave the middle of the
            // forehead and they fall straight down the nose.
            double dxC = root.X - frame.Centre.X;
            double sideSign = Math.Abs(dxC) > 0.05 ? Math.Sign(dxC)
                : ((Noise.Hash(s, 41, 3, hp.Seed) & 1) == 0 ? -1 : 1);
            double latWeight = frontness * Math.Clamp(Math.Abs(dxC) / 0.5 + 0.30, 0, 1);
            double latForce = sideSign * frontness * Math.Clamp(1 - Math.Abs(dxC) / 0.55, 0, 1);
            // Temple factor: roots out at the sides of the front scalp
            // should fall BEHIND the ear, not in front of the cheek.
            double temple = Math.Clamp((Math.Abs(dxC) - 0.42) / 0.30, 0, 1) * frontness;
            var dir = Norm((
                nrm.X * (0.55 - 0.22 * sweep) + (rng.Unit() - 0.5) * 0.10,
                nrm.Y * (0.55 - 0.30 * sweep) + 0.16 * sweep - (0.62 - 0.40 * sweep),
                nrm.Z * (0.55 - 0.22 * sweep) - 0.85 * sweep));


            int start = px.Count; // particle index of this strand's root
            var pts = new double[(nSeg + 1) * 3];
            var cur = (X: root.X + nrm.X * 0.03, Y: root.Y + nrm.Y * 0.03, Z: root.Z + nrm.Z * 0.03);
            var d = dir;
            for (int k = 0; k <= nSeg; k++)
            {
                px.Add(cur.X); py.Add(cur.Y); pz.Add(cur.Z);
                pts[k * 3] = cur.X; pts[k * 3 + 1] = cur.Y; pts[k * 3 + 2] = cur.Z;
                restSeg.Add(k == 0 ? 0 : segLen);
                restBend.Add(0);
                double t = k / (double)nSeg;
                partT.Add(t);
                partOff.Add(OffsetAt(t, layer, layerDepth));
                partFront.Add(frontness);
                partLat.Add(latForce);
                partClumpKey.Add(-1);
                if (k < nSeg)
                {
                    // Follow the comb field: the flow at the current point
                    // is (lateral away from the part + down + back),
                    // projected onto the head's pseudo-tangent plane
                    // (ellipsoid pseudo-normal around the frame centre).
                    // Front-centre strands are routed OUTWARD over the
                    // temples and down beside the ears; back strands just
                    // flow down. Iterations 1–2 had no lateral routing:
                    // front strands draped over the cheeks and the face
                    // stayed ~75% covered no matter how the backward
                    // drift was tuned.
                    var pn = Norm((cur.X - frame.Centre.X, (cur.Y - frame.Centre.Y) / 0.95, cur.Z - frame.Centre.Z));
                    var f = (X: sideSign * latWeight * 0.95,
                             Y: -0.62,
                             Z: -(0.80 * (0.35 + 0.65 * frontness) + 0.15) - 0.45 * temple);
                    double fn = f.X * pn.X + f.Y * pn.Y + f.Z * pn.Z;
                    var ft = Norm((f.X - pn.X * fn, f.Y - pn.Y * fn, f.Z - pn.Z * fn));
                    if (ft.X == 0 && ft.Y == 0 && ft.Z == 0) ft = (0, -1, 0);
                    d = Norm((d.X + (ft.X - d.X) * 0.32, d.Y + (ft.Y - d.Y) * 0.32, d.Z + (ft.Z - d.Z) * 0.32));
                    cur = (cur.X + d.X * segLen, cur.Y + d.Y * segLen, cur.Z + d.Z * segLen);
                }
            }
            for (int k = 2; k <= nSeg; k++)
            {
                double dx = pts[k * 3] - pts[(k - 2) * 3], dy = pts[k * 3 + 1] - pts[(k - 2) * 3 + 1], dz = pts[k * 3 + 2] - pts[(k - 2) * 3 + 2];
                restBend[start + k] = Math.Sqrt(dx * dx + dy * dy + dz * dz);
            }
            chains.Add((start, nSeg + 1, strands.Count));
            strands.Add(new Strand
            {
                Pts = pts, // replaced by sim result below
                Tint = 0.82 + 0.34 * ((Noise.Hash(s, 7, 3, hp.Seed) & 0xFFFF) / 65535.0),
                Hairline = tri.Hairline,
                Layer = layer,
            });
        }

        int n = px.Count;
        var X = px.ToArray(); var Y = py.ToArray(); var Z = pz.ToArray();
        var pX = (double[])X.Clone(); var pY = (double[])Y.Clone(); var pZ = (double[])Z.Clone();
        var vX = new double[n]; var vY = new double[n]; var vZ = new double[n];
        var seg = restSeg.ToArray(); var bend = restBend.ToArray();
        var tArr = partT.ToArray(); var offArr = partOff.ToArray();
        var clumpKeyArr = partClumpKey.ToArray();
        // Bend stiffness ramps up toward the root: near-root segments are
        // nearly rigid in the combed direction. Without this (iterations
        // 1–4) gravity torques each chain down around its root pin — the
        // strand drapes down the forehead no matter how the rest chain was
        // combed, because a single strand has no neighbours holding it up.
        // Real groomed hair gets this support from the mass; the ramp is
        // the standard stand-in (root stiffness in production groom tools).
        var bendStiff = new double[partT.Count];
        for (int i = 0; i < partT.Count; i++)
            bendStiff[i] = 0.50 + 0.48 * (1 - partT[i]) * (1 - partT[i]);
        // Rest positions for the shape-memory term below.
        var restX = (double[])X.Clone(); var restY = (double[])Y.Clone(); var restZ = (double[])Z.Clone();
        var frontArr = partFront.ToArray();
        var latArr = partLat.ToArray();
        var isRoot = new bool[n];
        foreach (var (st, _, _) in chains) isRoot[st] = true;
        var collided = new bool[n];

        // --- Simulate: Verlet + PBD projections, XPBD-style substeps. ---
        const double dt = 1.0 / 60.0;
        int steps = stepsOverride >= 0 ? stepsOverride : 150;
        const int iters = 2;
        double settle = 0;
        for (int step = 0; step < steps; step++)
        {
            double maxDelta = 0;
            for (int i = 0; i < n; i++)
            {
                if (isRoot[i]) continue;
                vY[i] -= 98.0 * dt;                       // gravity, dm/s^2
                vZ[i] -= frontArr[i] * 0.55 * dt;         // styling memory: front strands keep drifting back
                vX[i] += latArr[i] * 0.45 * dt;           // styling memory: centre strands keep parting outward
                vX[i] *= 0.985; vY[i] *= 0.985; vZ[i] *= 0.985;
                pX[i] = X[i]; pY[i] = Y[i]; pZ[i] = Z[i];
                X[i] += vX[i] * dt; Y[i] += vY[i] * dt; Z[i] += vZ[i] * dt;
            }
            for (int it = 0; it < iters; it++)
            {
                foreach (var (st, cnt, _) in chains)
                {
                    // Distance constraints along the chain.
                    for (int k = 1; k < cnt; k++)
                    {
                        int a = st + k - 1, b = st + k;
                        ProjectDist(a, b, seg[b], 1.0);
                    }
                    // Bend constraints (i, i+2), stiffness ramped by the
                    // far particle's t (root-stiff, tip-loose).
                    for (int k = 2; k < cnt; k++)
                    {
                        int a = st + k - 2, b = st + k;
                        if (bend[b] > 0) ProjectDist(a, b, bend[b], bendStiff[b]);
                    }
                }
                if (collide)
                    for (int i = 0; i < n; i++)
                    {
                        if (isRoot[i]) continue;
                        double d = sdf.Sample(X[i], Y[i], Z[i]);
                        double target = offArr[i];
                        if (d < target)
                        {
                            var g = sdf.Gradient(X[i], Y[i], Z[i]);
                            double push = Math.Min(target - d, 0.12); // capped: a bad gradient must not inject energy
                            X[i] += g.X * push; Y[i] += g.Y * push; Z[i] += g.Z * push;
                            collided[i] = true;
                        }
                    }
            }
            // Shape memory (iteration 6): blend each particle a few percent
            // toward its combed rest position, weighted to the root half.
            // Six rounds of tuning showed why this is needed: a chain
            // pinned at one point with sub-unity bend stiffness creeps
            // under gravity until it hangs from the pin, whatever the rest
            // shape said — friction (it.5) and root stiffness (it.4) each
            // moved the blocker count by <5%. Groomed hair holds its style
            // through inter-strand support our single-strand model lacks;
            // a weak pull to the combed pose is the standard stand-in.
            for (int i = 0; i < n; i++)
            {
                if (isRoot[i]) continue;
                // Round 4 measured the failure precisely: the groomed REST
                // shape has 0 face blockers; the sim creates all 107. The
                // mechanism is rigid rotation of locks around their root
                // pins — and the legacy (1-t)^2 memory profile is exactly
                // wrong against rotation: it pins the root region (which
                // barely moves in a rotation) and frees the tips (which
                // move most). Groomed mode therefore uses a much flatter,
                // stronger profile that holds the whole lock's pose; the
                // legacy profile is kept for the round 1-3 path.
                double w = groom is not null
                    ? 0.16 * (1 - 0.55 * tArr[i]) * (0.35 + 0.65 * frontArr[i])
                    : 0.085 * (1 - tArr[i]) * (1 - tArr[i]) * (0.35 + 0.65 * frontArr[i]);
                X[i] += (restX[i] - X[i]) * w;
                Y[i] += (restY[i] - Y[i]) * w;
                Z[i] += (restZ[i] - Z[i]) * w;
            }
            // Clump cohesion (round 4, groomed mode only): pull each
            // particle toward the centroid of its clump at the same
            // t-bucket. This is the inter-strand support a single strand
            // lacks — locks hold together and hold their groomed shape
            // instead of every strand negotiating gravity alone.
            if (groom is not null)
            {
                var sums = new Dictionary<int, (double X, double Y, double Z, int N)>();
                for (int i = 0; i < n; i++)
                {
                    int key = clumpKeyArr[i];
                    if (key < 0) continue;
                    sums.TryGetValue(key, out var sv);
                    sums[key] = (sv.X + X[i], sv.Y + Y[i], sv.Z + Z[i], sv.N + 1);
                }
                double coh = groom.Cohesion;
                for (int i = 0; i < n; i++)
                {
                    if (isRoot[i]) continue;
                    int key = clumpKeyArr[i];
                    if (key < 0) continue;
                    var sv = sums[key];
                    if (sv.N < 2) continue;
                    double wgt = coh * (1 - 0.4 * tArr[i]);
                    X[i] += (sv.X / sv.N - X[i]) * wgt;
                    Y[i] += (sv.Y / sv.N - Y[i]) * wgt;
                    Z[i] += (sv.Z / sv.N - Z[i]) * wgt;
                }
            }
            for (int i = 0; i < n; i++)
            {
                if (isRoot[i]) { vX[i] = vY[i] = vZ[i] = 0; continue; }
                vX[i] = (X[i] - pX[i]) / dt; vY[i] = (Y[i] - pY[i]) / dt; vZ[i] = (Z[i] - pZ[i]) / dt;
                // Tangential friction on contact (iteration 5): the
                // projection above is frictionless, so on the convex
                // forehead every strand eventually slides down the face
                // no matter how it was combed — the diagnostic showed
                // blockers rooted all over the front scalp, not one bad
                // population. Friction against the SDF gradient is what
                // keeps a combed strand where the comb put it.
                if (collide && collided[i])
                {
                    var g = sdf.Gradient(X[i], Y[i], Z[i]);
                    double vn = vX[i] * g.X + vY[i] * g.Y + vZ[i] * g.Z;
                    double tx = vX[i] - vn * g.X, ty = vY[i] - vn * g.Y, tz = vZ[i] - vn * g.Z;
                    const double mu = 0.55;
                    vX[i] = vn * g.X + tx * (1 - mu);
                    vY[i] = vn * g.Y + ty * (1 - mu);
                    vZ[i] = vn * g.Z + tz * (1 - mu);
                    collided[i] = false;
                }
                if (step == steps - 1)
                {
                    double dl = Math.Abs(X[i] - pX[i]) + Math.Abs(Y[i] - pY[i]) + Math.Abs(Z[i] - pZ[i]);
                    if (dl > maxDelta) maxDelta = dl;
                }
            }
            if (step == steps - 1) settle = maxDelta;
        }

        void ProjectDist(int a, int b, double rest, double stiff)
        {
            double dx = X[b] - X[a], dy = Y[b] - Y[a], dz = Z[b] - Z[a];
            double d = Math.Sqrt(dx * dx + dy * dy + dz * dz);
            if (d < 1e-12) return;
            double wa = isRoot[a] ? 0 : 1, wb = isRoot[b] ? 0 : 1;
            double wsum = wa + wb; if (wsum == 0) return;
            double diff = (d - rest) / d * stiff;
            X[a] += dx * diff * (wa / wsum); Y[a] += dy * diff * (wa / wsum); Z[a] += dz * diff * (wa / wsum);
            X[b] -= dx * diff * (wb / wsum); Y[b] -= dy * diff * (wb / wsum); Z[b] -= dz * diff * (wb / wsum);
        }

        // --- Harvest strands + diagnostics. ---
        int violations = 0;
        foreach (var (st, cnt, si) in chains)
        {
            var pts = new double[cnt * 3];
            for (int k = 0; k < cnt; k++)
            {
                pts[k * 3] = X[st + k]; pts[k * 3 + 1] = Y[st + k]; pts[k * 3 + 2] = Z[st + k];
                if (collide && k > 0 && sdf.Sample(X[st + k], Y[st + k], Z[st + k]) < offArr[st + k] - 0.02) violations++;
            }
            strands[si].Pts = pts;
        }
        Console.WriteLine($"  hair sim: {strands.Count} strands, {n} particles, collide={collide}, settleΔ {settle:F4}, violations {violations}");
        return new HairSim { Strands = strands, ParticleCount = n, SettleDelta = settle, CollisionViolations = violations };
    }

    private static double OffsetAt(double t, double layer, double layerDepth)
    {
        double grow = Smooth01(t / 0.30);
        return 0.030 + (0.028 + layerDepth * layer) * grow;
    }

    /// <summary>
    /// Turn simulated strands into camera-facing ribbon cards for one view.
    /// Width tapers root→tip; per-vertex strand tangent is stored for the
    /// Kajiya-Kay highlight; per-vertex alpha carries the hairline ramp.
    /// </summary>
    public static RenderMesh BuildCards(HairSim sim, (double X, double Y, double Z) eye,
        double rootWidth, double tipWidth, double hairlineAlpha0 = 0.30)
    {
        var outPos = new List<float>(); var outUv = new List<float>();
        var outTint = new List<float>(); var outAlpha = new List<float>();
        var outDir = new List<float>(); var outQuads = new List<int>(); var outGroups = new List<string>();

        int strandIdx = -1;
        foreach (var strand in sim.Strands)
        {
            strandIdx++;
            // Per-strand texture phase: without it every card repeats the
            // same streak pattern and the mass reads as barcode stripes.
            double uOff = (Noise.Hash(strandIdx, 5, 23, 777) & 0xFFFF) / 65535.0 * 3.7;
            int cnt = strand.Pts.Length / 3;
            if (cnt < 2) continue;
            var left = new int[cnt]; var right = new int[cnt];
            (double X, double Y, double Z) prevSide = (0, 0, 0);
            for (int k = 0; k < cnt; k++)
            {
                double t = k / (double)(cnt - 1);
                var p = (X: strand.Pts[k * 3], Y: strand.Pts[k * 3 + 1], Z: strand.Pts[k * 3 + 2]);
                // Tangent: central difference along the strand.
                int k0 = Math.Max(0, k - 1), k1 = Math.Min(cnt - 1, k + 1);
                var tan = Norm((strand.Pts[k1 * 3] - strand.Pts[k0 * 3],
                                strand.Pts[k1 * 3 + 1] - strand.Pts[k0 * 3 + 1],
                                strand.Pts[k1 * 3 + 2] - strand.Pts[k0 * 3 + 2]));
                var toEye = Norm((eye.X - p.X, eye.Y - p.Y, eye.Z - p.Z));
                var side = Norm(Cross(tan, toEye));
                if (side.X == 0 && side.Y == 0 && side.Z == 0) side = (1, 0, 0);
                // Continuity: where the tangent passes near the view
                // direction the cross product flips sign, twisting the
                // ribbon into a rope (seen as a braided wisp down the
                // centre of the face in iteration 4). Keep the side vector
                // on the same side as the previous point's.
                if (k > 0 && side.X * prevSide.X + side.Y * prevSide.Y + side.Z * prevSide.Z < 0)
                    side = (-side.X, -side.Y, -side.Z);
                prevSide = side;
                double w = (rootWidth + (tipWidth - rootWidth) * Math.Pow(t, 0.8)) / 2;
                double alpha = strand.Hairline
                    ? Lerp(hairlineAlpha0, 1.0, Smooth01(t / 0.22))
                    : Lerp(0.78, 1.0, Smooth01(t / 0.12));
                alpha *= 1.0 - 0.18 * Smooth01((t - 0.85) / 0.15);
                left[k] = Emit(-1); right[k] = Emit(+1);
                int Emit(int sgn)
                {
                    outPos.Add((float)(p.X + side.X * w * sgn)); outPos.Add((float)(p.Y + side.Y * w * sgn)); outPos.Add((float)(p.Z + side.Z * w * sgn));
                    outUv.Add((float)(uOff + (sgn < 0 ? 0 : 1))); outUv.Add((float)t);
                    outTint.Add((float)strand.Tint); outTint.Add((float)strand.Tint); outTint.Add((float)strand.Tint);
                    outAlpha.Add((float)alpha);
                    outDir.Add((float)tan.X); outDir.Add((float)tan.Y); outDir.Add((float)tan.Z);
                    return outPos.Count / 3 - 1;
                }
            }
            for (int k = 0; k + 1 < cnt; k++)
            {
                outQuads.AddRange(new[] { left[k], right[k], right[k + 1], left[k + 1] });
                outGroups.Add("our-hair-cards");
            }
        }
        int nv = outPos.Count / 3;
        return new RenderMesh
        {
            Positions = outPos.ToArray(), Uvs = outUv.ToArray(), Quads = outQuads.ToArray(),
            Groups = outGroups.ToArray(), VertexTint = outTint.ToArray(),
            VertexAlpha = outAlpha.ToArray(), VertexDir = outDir.ToArray(),
        };
    }

    /// <summary>
    /// Diagnostic (added iteration 5, after three tuning attempts failed to
    /// clear Eve's face): count "face blocker" particles — at eye height,
    /// in front of the face plane, within the face's width — and bucket
    /// them by where their strand is ROOTED. Data over intuition.
    /// </summary>
    public static void Diagnose(HairSim sim, HeadFrame frame, string tag)
    {
        double cx = frame.Centre.X, cz = frame.Centre.Z, eyeY = frame.EyeY;
        var buckets = new Dictionary<string, int>();
        int blockerStrands = 0;
        foreach (var st in sim.Strands)
        {
            int cnt = st.Pts.Length / 3;
            bool blocks = false;
            for (int k = 1; k < cnt; k++)
            {
                double x = st.Pts[k * 3], y = st.Pts[k * 3 + 1], z = st.Pts[k * 3 + 2];
                if (Math.Abs(y - eyeY) < 0.35 && z > cz + 0.25 && Math.Abs(x - cx) < 0.52) { blocks = true; break; }
            }
            if (!blocks) continue;
            blockerStrands++;
            double rx = st.Pts[0] - cx, rz = st.Pts[2] - cz;
            string key = $"rootRelZ {Math.Round(rz / frame.Radius, 1):F1} |dx| {Math.Round(Math.Abs(rx), 1):F1} hairline={st.Hairline}";
            buckets[key] = buckets.TryGetValue(key, out var n) ? n + 1 : 1;
        }
        Console.WriteLine($"  [diag {tag}] blocker strands: {blockerStrands} / {sim.Strands.Count}");
        foreach (var kv in buckets.OrderByDescending(kv => kv.Value).Take(8))
            Console.WriteLine($"    {kv.Value,5}  {kv.Key}");
    }

    private static double Sq(double v) => v * v;
    private static double Lerp(double a, double b, double t) => a + (b - a) * Math.Clamp(t, 0, 1);
    private static double Smooth01(double t) { t = Math.Clamp(t, 0, 1); return t * t * (3 - 2 * t); }
    private static (double X, double Y, double Z) Cross((double X, double Y, double Z) a, (double X, double Y, double Z) b) =>
        (a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
    private static (double X, double Y, double Z) Norm((double X, double Y, double Z) a)
    {
        double l = Math.Sqrt(a.X * a.X + a.Y * a.Y + a.Z * a.Z);
        return l < 1e-12 ? (0, 0, 0) : (a.X / l, a.Y / l, a.Z / l);
    }
}
