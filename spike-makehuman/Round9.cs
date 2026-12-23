namespace MhSpike;

/// <summary>
/// Round 9 (2026-12-23): face + hair to a standard that survives a
/// portrait-distance look. Five targets, each with its own evidence
/// in renders9/ and contact-sheet-round9.png:
///   1. Hair into the portrait pipeline (round-4 groom was never
///      merged): Adam crop; Eve TRUE long hair (length 3.30 dm —
///      round 4's 2.30 was eaten by the held arc and read as a bob),
///      side part, face-blocker particles measured (target 0).
///   2. Identity faces: OurParams.Adam9 / Eve9, authored in opposite
///      directions on the bone axes (see OurParams). Old Adam/Eve
///      fronts are rendered in the same sheet as the baseline.
///   3. Eyes: IrisPaint procedural repaint at 2048² (fibres,
///      collarette, limbal ring, 0.32 pupil) replacing the MH eye
///      texture at the same UV layout; Adam's EyeSize 0.10 → 0.25.
///   4. Mid-frequency skin band (MidDetail, 0.5–3 mm) with regional
///      strength in Renderer6.
///   5. Ankle band fix: NOT SSS (Diag9: unchanged with SSS off and
///      in albedo-only renders, absent in clay). Root cause found
///      by the Diag9b experiment chain: MhMesh.LoadObj collapses
///      UVs to one per vertex ("first vt wins"), but 2,262 base
///      vertices carry two vts (UV seams); collapsed seam verts
///      make their quads interpolate UVs across the atlas, and at
///      the ankles the far island is separated by background, so
///      the seam ring rendered as a pale strap. Fix: SeamSplit
///      (per-corner UVs, verts split at seams). Three texture-side
///      fixes (coverage / colour-mask / erosion padding) failed
///      first — the sampled texels were never the problem.
/// Run with argument "round9".
/// </summary>
public static class Round9
{
    private const double CalBroad = 0.32, CalTight = 0.38, CalEnv = 0.30;

    private sealed class Built
    {
        public required CharSpec Spec;
        public required HeadFrame Frame;
        public required DetailParams Detail;
        public required List<(RenderMesh, Func<string, FragMat6>)> BaseLayers;
        public required RenderMesh? Cap;
        public required HairSim? Sim;
        public required float[] Pos;
        public required int FaceBlockerParticles;
        public required string HairReport;
        public double MinY, MaxY, CentreZ;
    }

    public static void Run(string root, string assets)
    {
        TargetLib.Root = assets;
        string outDir = Path.Combine(root, "renders9");
        Directory.CreateDirectory(outDir);
        string shared = Path.Combine(outDir, "derived");
        Directory.CreateDirectory(shared);

        var mesh = MhMesh.LoadObj(Path.Combine(assets, "mesh", "base.obj"));
        var lashTex = PngTexture.Load(Path.Combine(assets, "eyelashes", "eyelashes01", "eyelashes01.png"));
        var lashProxy = MhMesh.LoadObj(Path.Combine(assets, "eyelashes", "eyelashes01", "eyelashes01.obj"));
        var lashClo = MhClo.Load(Path.Combine(assets, "eyelashes", "eyelashes01", "eyelashes01.mhclo"));
        var proxy = MhMesh.LoadObj(Path.Combine(assets, "eyes", "low-poly", "low-poly.obj"));
        var hairTex = DerivedTextures.HairCardTexture(Path.Combine(shared, "hair-card.png"));

        // ---- task 3: repainted eye textures (same layout, new paint) ----
        Console.WriteLine("== iris repaint ==");
        string greenNewPath = Path.Combine(shared, "green_eye9.png");
        string brownNewPath = Path.Combine(shared, "brown_eye9.png");
        var greenNew = IrisPaint.Paint(Path.Combine(assets, "eyes", "materials", "green_eye.png"), greenNewPath, IrisPaint.Green, 901);
        var brownNew = IrisPaint.Paint(Path.Combine(assets, "eyes", "materials", "brown_eye.png"), brownNewPath, IrisPaint.Brown, 902);
        string greenOldPath = Path.Combine(assets, "eyes", "materials", "green_eye.png");
        string brownOldPath = Path.Combine(assets, "eyes", "materials", "brown_eye.png");
        var greenOld = PngTexture.Load(greenOldPath);
        var brownOld = PngTexture.Load(brownOldPath);

        // ---- task 5: raw diffuse; the band fix is the UV seam
        // split (SeamSplit), applied per build below ----
        var skinFRaw = PngTexture.Load(Path.Combine(assets, "skins", "textures", "young_lightskinned_female_diffuse.png"));
        var skinMRaw = PngTexture.Load(Path.Combine(assets, "skins", "textures", "young_lightskinned_male_diffuse.png"));

        Built BuildChar(CharSpec spec, bool seam, bool newEye, bool mid, bool hair, string tag)
        {
            string derivDir = Path.Combine(outDir, "derived-" + tag);
            Directory.CreateDirectory(derivDir);
            bool female = spec.Sex < 0.5;
            var skin = female ? skinFRaw : skinMRaw;
            string skinTag = (female ? "female" : "male") + "_raw";
            var normal = DerivedTextures.NormalFromDiffuse(skin, Path.Combine(derivDir, $"normal_{skinTag}.png"));
            var rough = SkinMaps.RoughnessFromDiffuse(skin, Path.Combine(derivDir, $"roughness_{skinTag}.png"));
            string eyePath = female ? (newEye ? greenNewPath : greenOldPath) : (newEye ? brownNewPath : brownOldPath);
            var eyeTex = female ? (newEye ? greenNew : greenOld) : (newEye ? brownNew : brownOld);

            var rawPos = OurParams.BuildPositions(mesh, spec);
            var rawFrame = HeadFrame.Compute(mesh, rawPos);
            var fit = EyeFit.Fit(mesh, rawPos, rawFrame, proxy, eyePath);
            var frame0 = HeadFrame.Compute(mesh, fit.Pos);
            var anchorsPre = FacialExpr.ComputeAnchors(mesh, fit.Pos, frame0);
            var surgery = MouthSurgery.Apply(mesh, fit.Pos, anchorsPre);
            var pos = surgery.Pos;
            var frame = HeadFrame.Compute(mesh, pos);
            var anchors = FacialExpr.ComputeAnchors(mesh, pos, frame);

            var baked = SkinOptics.Bake(mesh, pos, frame, derivDir);
            var curv = SkinOptics.CurvatureRadiusMm(mesh, pos, frame);
            var thick = ThicknessMap.Compute(mesh, pos, frame);
            var profile = SkinProfile.Build();
            var detail = TileableDetail.Generate(derivDir);
            var midSet = MidDetail.Generate(derivDir);

            bool Keep(string g) =>
                g == "body" || g == "helper-upper-teeth" || g == "helper-lower-teeth" || g == "helper-tongue";
            var body = RenderMesh.FromMh(mesh, Keep);
            body.VertexTint = surgery.Tint;
            body = body.WithPositions(pos);
            body.VertexScalar = thick; body.VertexScalar2 = curv;
            if (seam) body = SeamSplit.Apply(body, mesh, Keep);
            var lashes = MhClo.Fit(lashClo, lashProxy, mesh, pos, "eyelashes01");

            FragMat6 Mat(string g) => g switch
            {
                "proxy-eye" => new FragMat6(eyeTex, (1, 1, 1), Roughness: 0.08, F0: 0.03, EnvIntensity: 1.0),
                "cornea" => new FragMat6(null, (0.92, 0.97, 1.0), Roughness: 0.03, F0: 0.02, EnvIntensity: 1.6,
                        Alpha: AlphaMode.Blend),
                "tearline" => new FragMat6(null, (0.85, 0.92, 1.0), Roughness: 0.04, F0: 0.02, EnvIntensity: 1.3,
                        Alpha: AlphaMode.Blend, DoubleSided: true),
                "eyelashes01" => new FragMat6(lashTex, (1, 1, 1), Roughness: 0.9, F0: 0.02,
                        DoubleSided: true, Alpha: AlphaMode.Cutout, AlphaCutoff: 0.32, EnvIntensity: 0.25),
                "helper-upper-teeth" or "helper-lower-teeth" => new FragMat6(null, (0.84, 0.80, 0.73), Roughness: 0.30, F0: 0.03, EnvIntensity: 0.6, DoubleSided: true),
                "helper-tongue" => new FragMat6(null, (0.55, 0.22, 0.24), Roughness: 0.42, F0: 0.03, EnvIntensity: 0.6),
                "mouth-cavity" => new FragMat6(null, (0.07, 0.02, 0.025), Roughness: 0.95, F0: 0.02, EnvIntensity: 0.1, DoubleSided: true),
                "cloth" => new FragMat6(null, (0.42, 0.07, 0.10), Roughness: 0.88, F0: 0.02, DoubleSided: true, EnvIntensity: 0.8),
                _ => new FragMat6(skin, (1, 1, 1), Roughness: 0.42, F0: 0.028,
                        Wrap: 0.38, Transmission: 0.55, SssColour: (0.85, 0.22, 0.10),
                        NormalTex: normal, NormalStrength: 0.4,
                        RoughnessTex: rough, MicroNormalTex: null, MicroTile: 9.0,
                        SkinPbr: true, Detail: true,
                        Sss: SssMode.PreInt, Profile: profile, DeltaTex: baked.DeltaRatio,
                        SpecBroadW: CalBroad, SpecTightW: CalTight, EnvSpecScale: CalEnv,
                        DetailNormalTex: detail.Normal,
                        DetailRoughTex: detail.Rough,
                        DetailAlbedoTex: detail.Albedo,
                        DetailTile: 26.0, DetailStrength: 0.6,
                        MidNormalTex: mid ? midSet.Normal : null,
                        MidRoughTex: mid ? midSet.Rough : null,
                        MidAlbedoTex: mid ? midSet.Albedo : null,
                        MidStrength: mid ? 0.75 : 0.0),
            };

            var layers = new List<(RenderMesh, Func<string, FragMat6>)>
            {
                (body, Mat),
                (fit.Left.Ball, Mat), (fit.Right.Ball, Mat),
                (fit.Left.Cornea, Mat), (fit.Right.Cornea, Mat),
                (fit.Left.TearLine, Mat), (fit.Right.TearLine, Mat),
                (lashes, Mat),
                (FacialExpr.MouthCavity(anchors, 0), Mat),
            };

            // ---- hair (task 1) ----
            HairSim? sim = null;
            RenderMesh? cap = null;
            int blockers = -1;
            string hairReport = "no hair";
            if (hair && spec.Hair is not null)
            {
                var hp = spec.Hair;
                var sdf = HeadSdf.Build(mesh, pos, frame);
                var groom = female ? GroomSpec.EveSidePart() : GroomSpec.AdamCrop();
                sim = HairSim.Simulate(mesh, pos, frame, sdf, hp, female ? 2400 : 1700, true, groom);
                HairSim.Diagnose(sim, frame, tag + "-raw");
                int culled = CullStrays(sim, frame, sdf, mesh, pos);
                HairSim.Diagnose(sim, frame, tag + "-final");
                blockers = CountFaceParticles(sim, frame);
                cap = OurHair.GenerateCap(mesh, pos, frame, hp);
                // Eve length evidence: tip heights vs the shoulder line.
                double shoulderY = ShoulderLine(mesh, pos, frame);
                var tips = sim.Strands.Select(s => s.Pts[s.Pts.Length - 2]).OrderBy(v => v).ToList();
                double medianTip = tips[tips.Count / 2];
                int below = tips.Count(t => t < shoulderY);
                hairReport = $"strands {sim.Strands.Count}, culled {culled}, face-blocker particles {blockers}, " +
                             $"settle Δ {sim.SettleDelta:F3}, collision violations {sim.CollisionViolations}; " +
                             $"shoulder line y {shoulderY:F2} dm, median tip y {medianTip:F2} dm, " +
                             $"tips below shoulder {below}/{tips.Count}, lowest tip y {tips[0]:F2} dm";
                Console.WriteLine($"  [{tag}] hair: {hairReport}");
            }

            double minY = double.MaxValue, maxY = double.MinValue, sz = 0; int n = 0;
            var seen = new HashSet<int>();
            for (int q = 0; q < mesh.QuadCount; q++)
            {
                if (mesh.QuadGroups[q] != "body") continue;
                for (int k = 0; k < 4; k++)
                {
                    int v = mesh.QuadIndices[q * 4 + k];
                    if (!seen.Add(v)) continue;
                    double y = pos[v * 3 + 1];
                    if (y < minY) minY = y; if (y > maxY) maxY = y;
                    sz += pos[v * 3 + 2]; n++;
                }
            }
            return new Built
            {
                Spec = spec, Frame = frame, Detail = spec.Detail, Pos = pos,
                BaseLayers = layers, Cap = cap, Sim = sim,
                FaceBlockerParticles = blockers, HairReport = hairReport,
                MinY = minY, MaxY = maxY, CentreZ = sz / n,
            };
        }

        // Round-4 stray cleanup, verbatim logic: strands crossing the
        // face zone, crown floaters, crown loops.
        int CullStrays(HairSim sim, HeadFrame frame, HeadSdf sdf, MhMesh m, float[] pos)
        {
            int before = sim.Strands.Count;
            double maxRootDist = 0;
            foreach (var st in sim.Strands)
            {
                double dx = st.Pts[0] - frame.Centre.X, dy = st.Pts[1] - frame.Centre.Y, dz = st.Pts[2] - frame.Centre.Z;
                maxRootDist = Math.Max(maxRootDist, Math.Sqrt(dx * dx + dy * dy + dz * dz));
            }
            sim.Strands.RemoveAll(st =>
            {
                int cnt = st.Pts.Length / 3;
                for (int k = 1; k < cnt; k++)
                {
                    double x = st.Pts[k * 3], y = st.Pts[k * 3 + 1], z = st.Pts[k * 3 + 2];
                    if (Math.Abs(y - frame.EyeY) < 0.35 && z > frame.Centre.Z + 0.25 && Math.Abs(x - frame.Centre.X) < 0.52)
                        return true;
                    // Round-9 widening: a strand lying ON the cheek
                    // (close to the surface, well in front of the
                    // centre plane, at/below eye level) reads as a
                    // streak across the face even outside the narrow
                    // central zone — iteration 1 showed one at
                    // |x-cx| ≈ 0.7. Beside-the-face framing strands
                    // hang near the ear plane (z ≈ cz) and survive.
                    // The y window is capped at EyeY + 0.10: an
                    // earlier symmetric window (EyeY ± 0.55) ate
                    // Adam's whole fringe — 95 strands (Diag9e) —
                    // because fringe tips hang in front of the
                    // forehead inside that band.
                    if (y < frame.EyeY + 0.10 && y > frame.EyeY - 0.55 && z > frame.Centre.Z + 0.30
                        && Math.Abs(x - frame.Centre.X) < 0.80 && sdf.Sample(x, y, z) < 0.35)
                        return true;
                    if (y > frame.Centre.Y + 0.10 * frame.Radius && sdf.Sample(x, y, z) > 0.50)
                        return true;
                    if (y > frame.Centre.Y)
                    {
                        double dx = x - frame.Centre.X, dy = y - frame.Centre.Y, dz = z - frame.Centre.Z;
                        if (Math.Sqrt(dx * dx + dy * dy + dz * dz) > maxRootDist + 0.32) return true;
                    }
                }
                return false;
            });
            return before - sim.Strands.Count;
        }

        int CountFaceParticles(HairSim sim, HeadFrame frame)
        {
            int count = 0;
            foreach (var st in sim.Strands)
            {
                int cnt = st.Pts.Length / 3;
                for (int k = 1; k < cnt; k++)
                {
                    double x = st.Pts[k * 3], y = st.Pts[k * 3 + 1], z = st.Pts[k * 3 + 2];
                    if (Math.Abs(y - frame.EyeY) < 0.35 && z > frame.Centre.Z + 0.25 && Math.Abs(x - frame.Centre.X) < 0.52)
                        count++;
                }
            }
            return count;
        }

        double ShoulderLine(MhMesh m, float[] pos, HeadFrame frame)
        {
            double best = double.MinValue;
            var seen = new HashSet<int>();
            for (int q = 0; q < m.QuadCount; q++)
            {
                if (m.QuadGroups[q] != "body") continue;
                for (int k = 0; k < 4; k++)
                {
                    int v = m.QuadIndices[q * 4 + k];
                    if (!seen.Add(v)) continue;
                    double x = Math.Abs(pos[v * 3] - frame.Centre.X), y = pos[v * 3 + 1];
                    if (x > 0.62 && x < 1.10 && y < frame.Chin.Y - 0.55 && y > best) best = y;
                }
            }
            return best;
        }

        void RenderView(Built b, string file, double az, int w, int h, double fh,
            (double X, double Y, double Z)? target = null, bool withHair = true)
        {
            var layers = new List<(RenderMesh, Func<string, FragMat6>)>(b.BaseLayers);
            if (withHair && b.Sim is not null && b.Spec.Hair is not null)
            {
                var hp = b.Spec.Hair;
                bool female = b.Spec.Sex < 0.5;
                if (b.Cap is not null)
                {
                    var capCol = (hp.Colour.R * 0.7, hp.Colour.G * 0.7, hp.Colour.B * 0.7);
                    layers.Add((b.Cap, _ => new FragMat6(null, capCol, Roughness: 0.65, F0: 0.03,
                        DoubleSided: true, Alpha: AlphaMode.Blend, EnvIntensity: 0.4)));
                }
                var eyePos = Renderer6.CameraEye(b.Frame, az, fh, target);
                var cards = HairSim.BuildCards(b.Sim, eyePos, female ? 0.070 : 0.072, female ? 0.018 : 0.016,
                    hairlineAlpha0: female ? 0.30 : 0.55);
                layers.Add((cards, _ => new FragMat6(hairTex, hp.Colour, Roughness: 0.5, F0: 0.04,
                    TexRaw: true, UseFlatWithTex: true, DoubleSided: true, Alpha: AlphaMode.Cutout,
                    AlphaCutoff: 0.42, HairShading: true, EnvIntensity: 0.0)));
            }
            var img = Renderer6.Render(layers, b.Frame, b.Detail, az, w, h, fh, target: target);
            string path = Path.Combine(outDir, file);
            img.SavePng(path);
            Console.WriteLine($"  wrote {path}");
        }

        // ================= builds =================
        Console.WriteLine("== build Adam9 / Eve9 ==");
        var adam9spec = OurParams.Adam9();
        var eve9spec = OurParams.Eve9();
        eve9spec.Hair = eve9spec.Hair! with { Length = 3.30 };
        var adam9 = BuildChar(adam9spec, true, true, true, true, "adam9");
        var eve9 = BuildChar(eve9spec, true, true, true, true, "eve9");

        Console.WriteLine("== build baselines (round-7 faces) ==");
        var adamOld = BuildChar(OurParams.Adam(), false, false, false, false, "adamold");
        var eveOld = BuildChar(OurParams.Eve(), false, false, false, false, "eveold");

        Console.WriteLine("== build eye-old variants on the new faces ==");
        var adam9EyeOld = BuildChar(OurParams.Adam9(), true, false, true, false, "adam9eyeold");
        var eve9EyeOld = BuildChar(OurParams.Eve9(), true, false, true, false, "eve9eyeold");

        Console.WriteLine("== build Adam9 collapsed-UV (foot/ear/chest 'before') ==");
        var adam9Raw = BuildChar(OurParams.Adam9(), false, true, false, false, "adam9raw");

        // ================= renders =================
        Console.WriteLine("== head close-ups ==");
        foreach (var (b, tag) in new[] { (adam9, "adam9"), (eve9, "eve9") })
        {
            var t = (b.Frame.Centre.X, b.Frame.Centre.Y + 0.02, b.Frame.Centre.Z);
            RenderView(b, $"{tag}-front.png", 0, 700, 880, 2.8, t);
            RenderView(b, $"{tag}-tq.png", 35, 700, 880, 2.8, t);
            RenderView(b, $"{tag}-back.png", 180, 700, 880, 2.8, t);
        }
        foreach (var (b, tag) in new[] { (adamOld, "adam-old"), (eveOld, "eve-old") })
        {
            var t = (b.Frame.Centre.X, b.Frame.Centre.Y + 0.02, b.Frame.Centre.Z);
            RenderView(b, $"{tag}-front.png", 0, 700, 880, 2.8, t, withHair: false);
        }

        Console.WriteLine("== eye close-ups (old vs new texture, same face) ==");
        foreach (var (bNew, bOld, tag) in new[] { (eve9, eve9EyeOld, "eve"), (adam9, adam9EyeOld, "adam") })
        {
            foreach (var (b, suffix) in new[] { (bNew, "new"), (bOld, "old") })
            {
                var f = b.Frame;
                var eyeMid = ((f.EyeL.X + f.EyeR.X) / 2, f.EyeY + 0.02, (f.EyeL.Z + f.EyeR.Z) / 2);
                RenderView(b, $"eye-{tag}-{suffix}.png", 0, 760, 520, 1.02, eyeMid, withHair: false);
            }
        }

        Console.WriteLine("== cheek close-ups (mid band off vs on) ==");
        {
            var f = eve9.Frame;
            var cheek = (f.Centre.X + 0.10, f.EyeY - 0.34, f.Centre.Z);
            RenderView(eve9, "cheek-mid-on.png", 20, 620, 620, 1.55, cheek, withHair: false);
            // mid-off twin: same build, materials rebuilt without mid —
            // rendered via the adam9raw-style build is wrong (different
            // skin chain); instead use eve9 build but note MidStrength is
            // baked into the material closure, so build a dedicated twin.
        }
        var eve9NoMid = BuildChar(OurParams.Eve9(), true, true, false, false, "eve9nomid");
        {
            var f = eve9NoMid.Frame;
            var cheek = (f.Centre.X + 0.10, f.EyeY - 0.34, f.Centre.Z);
            RenderView(eve9NoMid, "cheek-mid-off.png", 20, 620, 620, 1.55, cheek, withHair: false);
        }

        Console.WriteLine("== foot / ear / chest before-after ==");
        {
            var footT = (1.62, -7.75, 0.55);
            RenderView(adam9Raw, "foot-before.png", 0, 520, 640, 1.9, footT, withHair: false);
            RenderView(adam9, "foot-after.png", 0, 520, 640, 1.9, footT, withHair: false);
            var f = adam9.Frame;
            var earT = (f.Centre.X + 1.00, f.EyeY - 0.02, f.Centre.Z - 0.02);
            RenderView(adam9Raw, "ear-before.png", 62, 520, 520, 1.3, earT, withHair: false);
            RenderView(adam9, "ear-after.png", 62, 520, 520, 1.3, earT, withHair: false);
            var chestT = (0.20, f.Chin.Y - 2.05, 0.60);
            RenderView(adam9Raw, "chest-before.png", 12, 560, 560, 2.4, chestT, withHair: false);
            RenderView(adam9, "chest-after.png", 12, 560, 560, 2.4, chestT, withHair: false);
        }

        Console.WriteLine("== full body (with hair) ==");
        string portraitDir = Path.Combine(root, "renders_portrait");
        Directory.CreateDirectory(portraitDir);
        void RenderFull(Built b, string tag, bool skirt)
        {
            var layers = new List<(RenderMesh, Func<string, FragMat6>)>(b.BaseLayers);
            // hair cards for the front view
            var fhFull = (b.MaxY - b.MinY) * 1.07;
            var targetFull = (0.0, (b.MinY + b.MaxY) / 2, b.CentreZ);
            if (b.Sim is not null && b.Spec.Hair is not null)
            {
                var hp = b.Spec.Hair;
                bool female = b.Spec.Sex < 0.5;
                if (b.Cap is not null)
                {
                    var capCol = (hp.Colour.R * 0.7, hp.Colour.G * 0.7, hp.Colour.B * 0.7);
                    layers.Add((b.Cap, _ => new FragMat6(null, capCol, Roughness: 0.65, F0: 0.03,
                        DoubleSided: true, Alpha: AlphaMode.Blend, EnvIntensity: 0.4)));
                }
                var eyePos = Renderer6.CameraEye(b.Frame, 0, fhFull, targetFull);
                var cards = HairSim.BuildCards(b.Sim, eyePos, female ? 0.070 : 0.072, female ? 0.018 : 0.016,
                    hairlineAlpha0: female ? 0.30 : 0.55);
                layers.Add((cards, _ => new FragMat6(hairTex, hp.Colour, Roughness: 0.5, F0: 0.04,
                    TexRaw: true, UseFlatWithTex: true, DoubleSided: true, Alpha: AlphaMode.Cutout,
                    AlphaCutoff: 0.42, HairShading: true, EnvIntensity: 0.0)));
            }
            if (skirt)
            {
                // Mesh-indexed morph positions — NOT
                // BaseLayers[0].Positions, which after SeamSplit is
                // the split mesh (different indexing) and scrambles
                // the cloth's body reference.
                var evePos = b.Pos;
                var clothSdf = BodySdf.Build(mesh, evePos, (-3.0, -3.8, -2.2), (3.0, 1.3, 2.6), 0.08, 0.45, (0, -0.3, 0.35), "hips-legs");
                var cloth = ClothSim.Build(mesh, evePos, clothSdf);
                cloth.Reset();
                for (double t = 0; t < 1.4; t += 1.0 / 120.0) cloth.Step(1.0 / 120.0, 10);
                Console.WriteLine($"  skirt settled: minSdf {cloth.MinSdf():F3} (pinned {cloth.MinSdfPinned():F3})");
                layers.Add((cloth.ToRenderMesh(), b.BaseLayers[0].Item2));
            }
            var img = Renderer6.Render(layers, b.Frame, b.Detail, 0, 760, 1900, fhFull, target: targetFull);
            string file = Path.Combine(portraitDir, $"{tag}.png");
            img.SavePng(file);
            Console.WriteLine($"  wrote {file}");
        }
        RenderFull(adam9, "adam-full", false);
        RenderFull(eve9, "eve-full", true);

        Console.WriteLine("round9 done");
    }
}
