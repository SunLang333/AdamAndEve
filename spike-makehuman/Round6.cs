namespace MhSpike;

/// <summary>
/// Round-6 driver: the four things the user called out after round 5,
/// plus the detail-map layer.
///   1. Eyeball fit — measured, then fitted to the aperture (EyeFit).
///   2. Teeth/tongue — the base mesh's helper groups, measured against
///      the mouth, shown in a real jaw-open (they were in the vertex
///      array all along but never fitted, verified or visible), plus a
///      generated oral-cavity shell.
///   3. Expressions on the MH topology (FacialExpr): the main
///      pipeline's six drivers, rebuilt procedurally.
///   4. Vocal folds — Chimera assessment + vowel mapping (NOTES only;
///      see the round-6 chapter for why there is no .wav).
///   5. Detail-map layer (TileableDetail + Renderer6): tileable pore
///      detail on a second UV set, composited over the MH diffuse.
/// Eve only, bald (material/expression study, hair as in rounds 3–4).
/// Run with argument "round6".
/// </summary>
public static class Round6
{
    private const double CalBroad = 0.32, CalTight = 0.38, CalEnv = 0.30;

    public static void Run(string root, string assets)
    {
        TargetLib.Root = assets;
        string outDir = Path.Combine(root, "renders6");
        Directory.CreateDirectory(outDir);
        string derivDir = Path.Combine(outDir, "derived");
        Directory.CreateDirectory(derivDir);

        var mesh = MhMesh.LoadObj(Path.Combine(assets, "mesh", "base.obj"));
        var skinF = PngTexture.Load(Path.Combine(assets, "skins", "textures", "young_lightskinned_female_diffuse.png"));
        var normalF = DerivedTextures.NormalFromDiffuse(skinF, Path.Combine(derivDir, "young_lightskinned_female_normal_derived.png"));
        var roughF = SkinMaps.RoughnessFromDiffuse(skinF, Path.Combine(derivDir, "young_lightskinned_female_roughness_derived.png"));
        var microN = SkinMaps.MicroNormal(Path.Combine(derivDir, "skin_micro_normal_derived.png"));
        var lashTex = PngTexture.Load(Path.Combine(assets, "eyelashes", "eyelashes01", "eyelashes01.png"));
        var lashProxy = MhMesh.LoadObj(Path.Combine(assets, "eyelashes", "eyelashes01", "eyelashes01.obj"));
        var lashClo = MhClo.Load(Path.Combine(assets, "eyelashes", "eyelashes01", "eyelashes01.mhclo"));
        var eyeTex = PngTexture.Load(Path.Combine(assets, "eyes", "materials", "green_eye.png"));
        var proxy = MhMesh.LoadObj(Path.Combine(assets, "eyes", "low-poly", "low-poly.obj"));

        var eve = OurParams.Eve();
        var rawPos = OurParams.BuildPositions(mesh, eve);
        var rawFrame = HeadFrame.Compute(mesh, rawPos);

        // ---------- task 1: measure, then fit ----------
        Console.WriteLine("== eye fit diagnostics ==");
        var fit = EyeFit.Fit(mesh, rawPos, rawFrame, proxy, Path.Combine(assets, "eyes", "materials", "green_eye.png"));
        Console.WriteLine(fit.Report);
        var pos = fit.Pos; // lid-hugged neutral
        var frame = HeadFrame.Compute(mesh, pos);
        var anchors = FacialExpr.ComputeAnchors(mesh, pos, frame);
        Console.WriteLine($"anchors: jaw pivot {anchors.JawPivot}, corners L {anchors.CornerL} R {anchors.CornerR}");

        // ---------- task 2: teeth/tongue measurements ----------
        Console.WriteLine("== teeth / tongue measurements (neutral, mm rel. mouth centre) ==");
        var vg = anchors.VertGroup;
        void Measure(string grp)
        {
            var vs = EyeFit.GroupVerts(mesh, grp);
            if (vs.Count == 0) { Console.WriteLine($"  {grp}: ABSENT"); return; }
            double x0 = vs.Min(v => pos[v * 3]), x1 = vs.Max(v => pos[v * 3]);
            double y0 = vs.Min(v => pos[v * 3 + 1]), y1 = vs.Max(v => pos[v * 3 + 1]);
            double z0 = vs.Min(v => pos[v * 3 + 2]), z1 = vs.Max(v => pos[v * 3 + 2]);
            Console.WriteLine($"  {grp}: {vs.Count} verts, x [{(x0 - frame.Mouth.X) * 100:F1},{(x1 - frame.Mouth.X) * 100:F1}] " +
                $"y [{(y0 - frame.Mouth.Y) * 100:F1},{(y1 - frame.Mouth.Y) * 100:F1}] z [{(z0 - frame.Mouth.Z) * 100:F1},{(z1 - frame.Mouth.Z) * 100:F1}]");
        }
        Measure("helper-upper-teeth"); Measure("helper-lower-teeth"); Measure("helper-tongue");
        _ = vg;

        // ---------- shared skin bakes (round-5 pipeline) ----------
        Console.WriteLine("== skin bakes ==");
        var baked = SkinOptics.Bake(mesh, pos, frame, derivDir);
        var curv = SkinOptics.CurvatureRadiusMm(mesh, pos, frame);
        var thick = ThicknessMap.Compute(mesh, pos, frame);
        var profile = SkinProfile.Build();
        var detail = TileableDetail.Generate(derivDir);

        bool Keep(string g) =>
            g == "body" || g == "helper-upper-teeth" || g == "helper-lower-teeth" || g == "helper-tongue";
        var baseMesh = RenderMesh.FromMh(mesh, Keep);

        RenderMesh Body(float[] p)
        {
            var b = baseMesh.WithPositions(p);
            b.VertexScalar = thick; b.VertexScalar2 = curv;
            return b;
        }
        var lashesNeutral = MhClo.Fit(lashClo, lashProxy, mesh, pos, "eyelashes01");

        // Round-5 eye fit, replicated verbatim for the "before" renders.
        RenderMesh FitEyesOld()
        {
            var proxyBase = RenderMesh.FromMh(proxy, _ => true);
            (double X, double Y, double Z) Side(bool plus)
            {
                double sx = 0, sy = 0, sz = 0; int n = 0;
                for (int v = 0; v < proxy.VertexCount; v++)
                    if ((proxy.Positions[v * 3] > 0) == plus)
                    { sx += proxy.Positions[v * 3]; sy += proxy.Positions[v * 3 + 1]; sz += proxy.Positions[v * 3 + 2]; n++; }
                return (sx / n, sy / n, sz / n);
            }
            var pl = Side(true); var pr = Side(false);
            double s = Math.Abs(rawFrame.EyeL.X - rawFrame.EyeR.X) / Math.Abs(pl.X - pr.X);
            var pc = ((pl.X + pr.X) / 2, (pl.Y + pr.Y) / 2, (pl.Z + pr.Z) / 2);
            var mc = ((rawFrame.EyeL.X + rawFrame.EyeR.X) / 2, (rawFrame.EyeL.Y + rawFrame.EyeR.Y) / 2, (rawFrame.EyeL.Z + rawFrame.EyeR.Z) / 2);
            var p = new float[proxy.Positions.Length];
            for (int v = 0; v < proxy.VertexCount; v++)
            {
                p[v * 3] = (float)(mc.Item1 + (proxy.Positions[v * 3] - pc.Item1) * s);
                p[v * 3 + 1] = (float)(mc.Item2 + (proxy.Positions[v * 3 + 1] - pc.Item2) * s);
                p[v * 3 + 2] = (float)(mc.Item3 + (proxy.Positions[v * 3 + 2] - pc.Item3) * s);
            }
            var groups = new string[proxyBase.QuadCount];
            Array.Fill(groups, "proxy-eye");
            return new RenderMesh { Positions = p, Uvs = proxyBase.Uvs, Quads = proxyBase.Quads, Groups = groups };
        }

        // ---------- render helper ----------
        void Render(string tag, float[] posed, double blinkW, double jawW, bool detailOn,
            int w, int h, double frameHeight, double az,
            (double X, double Y, double Z)? target = null, bool oldEyes = false)
        {
            FragMat6 Mat(string g) => g switch
            {
                "proxy-eye" => new FragMat6(eyeTex, (1, 1, 1), Roughness: 0.08, F0: 0.03, EnvIntensity: 1.0),
                "cornea" => new FragMat6(null, (0.92, 0.97, 1.0), Roughness: 0.03, F0: 0.02, EnvIntensity: 1.6,
                        Alpha: AlphaMode.Blend),
                "tearline" => new FragMat6(null, (0.85, 0.92, 1.0), Roughness: 0.04, F0: 0.02, EnvIntensity: 1.3,
                        Alpha: AlphaMode.Blend, DoubleSided: true),
                "eyelashes01" => new FragMat6(lashTex, (1, 1, 1), Roughness: 0.9, F0: 0.02,
                        DoubleSided: true, Alpha: AlphaMode.Cutout, AlphaCutoff: 0.32, EnvIntensity: 0.25),
                "helper-upper-teeth" or "helper-lower-teeth" => new FragMat6(null, (0.84, 0.80, 0.73), Roughness: 0.30, F0: 0.03, EnvIntensity: 0.6),
                "helper-tongue" => new FragMat6(null, (0.55, 0.22, 0.24), Roughness: 0.42, F0: 0.03, EnvIntensity: 0.6),
                "mouth-cavity" => new FragMat6(null, (0.135, 0.045, 0.05), Roughness: 0.85, F0: 0.02, EnvIntensity: 0.25, DoubleSided: true),
                _ => new FragMat6(skinF, (1, 1, 1), Roughness: 0.42, F0: 0.028,
                        Wrap: 0.38, Transmission: 0.55, SssColour: (0.85, 0.22, 0.10),
                        NormalTex: normalF, NormalStrength: 0.4,
                        RoughnessTex: roughF, MicroNormalTex: detailOn ? null : microN, MicroTile: 9.0,
                        SkinPbr: true, Detail: true,
                        Sss: SssMode.PreInt, Profile: profile, DeltaTex: baked.DeltaRatio,
                        SpecBroadW: CalBroad, SpecTightW: CalTight, EnvSpecScale: CalEnv,
                        DetailNormalTex: detailOn ? detail.Normal : null,
                        DetailRoughTex: detailOn ? detail.Rough : null,
                        DetailAlbedoTex: detailOn ? detail.Albedo : null,
                        DetailTile: 26.0, DetailStrength: 0.6),
            };
            var layers = new List<(RenderMesh, Func<string, FragMat6>)> { (Body(posed), Mat) };
            if (oldEyes)
            {
                layers.Add((FitEyesOld(), Mat));
                layers.Add((MhClo.Fit(lashClo, lashProxy, mesh, rawPos, "eyelashes01"), Mat));
            }
            else
            {
                layers.Add((fit.Left.Ball, Mat)); layers.Add((fit.Right.Ball, Mat));
                layers.Add((fit.Left.Cornea, Mat)); layers.Add((fit.Right.Cornea, Mat));
                layers.Add((fit.Left.TearLine, Mat)); layers.Add((fit.Right.TearLine, Mat));
                layers.Add((FacialExpr.PoseLashes(lashesNeutral, lashClo, pos, posed, anchors, blinkW), Mat));
            }
            layers.Add((FacialExpr.MouthCavity(anchors, jawW), Mat));
            var img = Renderer6.Render(layers, frame, eve.Detail, az, w, h, frameHeight, target: target);
            string file = Path.Combine(outDir, $"{tag}.png");
            img.SavePng(file);
            Console.WriteLine($"  wrote {file}");
        }

        var eyeTarget = ((frame.EyeL.X + frame.EyeR.X) / 2, frame.EyeY + 0.02, (frame.EyeL.Z + frame.EyeR.Z) / 2);
        var mouthTarget = (frame.Mouth.X, frame.Mouth.Y - 0.06, frame.Mouth.Z);
        var cheekTarget = (frame.Centre.X + 0.34, frame.EyeY - 0.48, frame.Centre.Z + 0.12);

        // ---------- task 1: eye before / after ----------
        Console.WriteLine("== eye close-ups ==");
        Render("eye-before-front", rawPos, 0, 0, false, 620, 500, 0.82, 0, eyeTarget, oldEyes: true);
        Render("eye-before-tq", rawPos, 0, 0, false, 620, 500, 0.82, 32, eyeTarget, oldEyes: true);
        Render("eye-after-front", pos, 0, 0, false, 620, 500, 0.82, 0, eyeTarget);
        Render("eye-after-tq", pos, 0, 0, false, 620, 500, 0.82, 32, eyeTarget);

        // ---------- task 5: detail layer before / after (cheek close-up) ----------
        Console.WriteLine("== detail layer close-ups ==");
        Render("detail-before", pos, 0, 0, false, 560, 560, 0.85, 18, cheekTarget);
        Render("detail-after", pos, 0, 0, true, 560, 560, 0.85, 18, cheekTarget);
        // and at the round-5 main framing, for the sheet
        Render("eve-r6-front", pos, 0, 0, true, 560, 700, 2.2, 0);
        Render("eve-r6-tq", pos, 0, 0, true, 560, 700, 2.2, 35);

        // ---------- task 3: expression set ----------
        Console.WriteLine("== expressions ==");
        var exprs = new (string Tag, (string, double)[] Pose, double Blink, double Jaw)[]
        {
            ("neutral", Array.Empty<(string, double)>(), 0, 0),
            ("blink", new[] { ("blink", 1.0) }, 1.0, 0),
            ("smile", new[] { ("smile", 1.0) }, 0, 0),
            ("jaw-open", new[] { ("jaw-open", 1.0) }, 0, 1.0),
            ("brow-raise", new[] { ("brow-raise", 1.0) }, 0, 0),
            ("brow-lower", new[] { ("brow-lower", 1.0) }, 0, 0),
            ("squint", new[] { ("squint", 1.0) }, 0, 0),
        };
        foreach (var (tag, pose, bw, jw) in exprs)
        {
            var posed = FacialExpr.Pose(mesh, pos, anchors, pose);
            Render($"expr-{tag}", posed, bw, jw, true, 460, 575, 2.2, 0);
        }

        // ---------- task 2: jaw-open mouth close-up ----------
        Console.WriteLine("== mouth close-up ==");
        var jawPos = FacialExpr.Pose(mesh, pos, anchors, ("jaw-open", 1.0));
        Render("mouth-open", jawPos, 0, 1.0, true, 560, 500, 1.05, 22, mouthTarget);

        // ---------- task 4: vowel mouth shapes ----------
        Console.WriteLine("== vowel mouth shapes ==");
        var vA = FacialExpr.Pose(mesh, pos, anchors, ("jaw-open", 0.85));
        var vI = FacialExpr.Pose(mesh, pos, anchors, ("smile", 0.7), ("jaw-open", 0.22));
        var vU = FacialExpr.Pose(mesh, pos, anchors, ("jaw-open", 0.30), ("lip-round", 1.0));
        Render("vowel-a", vA, 0, 0.85, true, 480, 420, 1.05, 15, mouthTarget);
        Render("vowel-i", vI, 0, 0.22, true, 480, 420, 1.05, 15, mouthTarget);
        Render("vowel-u", vU, 0, 0.30, true, 480, 420, 1.05, 15, mouthTarget);

        Console.WriteLine("round6 done");
    }
}

/// <summary>Debug: is the pink slab in the jaw-open close-up the tongue?
/// Renders the posed mouth three ways (full / no tongue / tongue only)
/// with plain materials, and prints posed extents.</summary>
public static class Debug6
{
    public static void Run(string root, string assets)
    {
        TargetLib.Root = assets;
        var mesh = MhMesh.LoadObj(Path.Combine(assets, "mesh", "base.obj"));
        var skinF = PngTexture.Load(Path.Combine(assets, "skins", "textures", "young_lightskinned_female_diffuse.png"));
        var eve = OurParams.Eve();
        var pos = OurParams.BuildPositions(mesh, eve);
        var frame = HeadFrame.Compute(mesh, pos);
        var anchors = FacialExpr.ComputeAnchors(mesh, pos, frame);
        var posed = FacialExpr.Pose(mesh, pos, anchors, ("jaw-open", 1.0));
        Console.WriteLine($"jaw pivot rel mouth: ({(anchors.JawPivot.X - frame.Mouth.X) * 100:F1}, {(anchors.JawPivot.Y - frame.Mouth.Y) * 100:F1}, {(anchors.JawPivot.Z - frame.Mouth.Z) * 100:F1}) mm");
        foreach (var grp in new[] { "helper-tongue", "helper-upper-teeth", "helper-lower-teeth" })
        {
            var vs = EyeFit.GroupVerts(mesh, grp);
            Console.WriteLine($"{grp} posed: y [{(vs.Min(v => posed[v * 3 + 1]) - frame.Mouth.Y) * 100:F1},{(vs.Max(v => posed[v * 3 + 1]) - frame.Mouth.Y) * 100:F1}] mm, " +
                $"z [{(vs.Min(v => posed[v * 3 + 2]) - frame.Mouth.Z) * 100:F1},{(vs.Max(v => posed[v * 3 + 2]) - frame.Mouth.Z) * 100:F1}] mm rel mouth");
        }
        FragMat6 Mat(string g) => g switch
        {
            "helper-upper-teeth" or "helper-lower-teeth" => new FragMat6(null, (0.84, 0.80, 0.73), Roughness: 0.3),
            "helper-tongue" => new FragMat6(null, (0.55, 0.22, 0.24), Roughness: 0.42),
            "mouth-cavity" => new FragMat6(null, (0.135, 0.045, 0.05), Roughness: 0.85, DoubleSided: true),
            _ => new FragMat6(skinF, (1, 1, 1), Roughness: 0.45),
        };
        var target = (frame.Mouth.X, frame.Mouth.Y - 0.06, frame.Mouth.Z);
        void Shot(string tag, Func<string, bool> keep)
        {
            var layers = new List<(RenderMesh, Func<string, FragMat6>)>
            {
                (RenderMesh.FromMh(mesh, keep).WithPositions(posed), Mat),
                (FacialExpr.MouthCavity(anchors, 1.0), Mat),
            };
            var img = Renderer6.Render(layers, frame, eve.Detail, 22, 560, 500, 1.05, target: target);
            img.SavePng(Path.Combine(root, "renders6", tag));
            Console.WriteLine($"  wrote {tag}");
        }
        // Which body verts land in the opening box (front of mouth, between
        // the lips) in the pose? Print their neutral positions + groups.
        int inBox = 0;
        for (int v = 0; v < mesh.VertexCount; v++)
        {
            double px = posed[v * 3] - frame.Mouth.X, py = posed[v * 3 + 1] - frame.Mouth.Y, pz = posed[v * 3 + 2] - frame.Mouth.Z;
            if (Math.Abs(px) < 0.30 && py > -0.16 && py < 0.10 && pz > -0.30 && pz < 0.06)
            {
                if (inBox < 12)
                    Console.WriteLine($"  opening-box vert {v} group {anchors.VertGroup[v]} neutral rel mouth ({(pos[v * 3] - frame.Mouth.X) * 100:F1},{(pos[v * 3 + 1] - frame.Mouth.Y) * 100:F1},{(pos[v * 3 + 2] - frame.Mouth.Z) * 100:F1}) mm");
                inBox++;
            }
        }
        Console.WriteLine($"  body+helper verts in opening box: {inBox}");
        Shot("dbg-full.png", g => g == "body" || g.StartsWith("helper-"));
        Shot("dbg-notongue.png", g => g == "body" || g == "helper-upper-teeth" || g == "helper-lower-teeth");
        Shot("dbg-tongueonly.png", g => g == "helper-tongue");
    }
}
