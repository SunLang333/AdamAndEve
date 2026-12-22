namespace MhSpike;

/// <summary>
/// Round-7 driver: the two targets the user set after round 6.
///   1. Expression smoothness — FacialExpr rewritten: C2 falloffs
///      everywhere, per-driver delta fields with masked Laplacian
///      diffusion + peak re-scaling, cross-diffusion in driver
///      overlap zones. Acceptance is interpolation bands (weights
///      0 / .25 / .5 / .75 / 1) for smile, blink and jaw-open, not
///      six more static stills.
///   2. Mouth-pocket surgery — MouthSurgery retracts the membrane
///      that round 6 proved blocks the teeth, on the neutral,
///      before anchors and deltas are computed; the cavity shell
///      moved back behind the tongue. Acceptance is jaw-open
///      close-ups at 0.5 and 1.0.
/// Eve only, bald, round-6 material stack (detail layer on).
/// Run with argument "round7".
/// </summary>
public static class Round7
{
    private const double CalBroad = 0.32, CalTight = 0.38, CalEnv = 0.30;

    public static void Run(string root, string assets)
    {
        TargetLib.Root = assets;
        string outDir = Path.Combine(root, "renders7");
        Directory.CreateDirectory(outDir);
        string derivDir = Path.Combine(outDir, "derived");
        Directory.CreateDirectory(derivDir);

        var mesh = MhMesh.LoadObj(Path.Combine(assets, "mesh", "base.obj"));
        var skinF = PngTexture.Load(Path.Combine(assets, "skins", "textures", "young_lightskinned_female_diffuse.png"));
        var normalF = DerivedTextures.NormalFromDiffuse(skinF, Path.Combine(derivDir, "young_lightskinned_female_normal_derived.png"));
        var roughF = SkinMaps.RoughnessFromDiffuse(skinF, Path.Combine(derivDir, "young_lightskinned_female_roughness_derived.png"));
        var lashTex = PngTexture.Load(Path.Combine(assets, "eyelashes", "eyelashes01", "eyelashes01.png"));
        var lashProxy = MhMesh.LoadObj(Path.Combine(assets, "eyelashes", "eyelashes01", "eyelashes01.obj"));
        var lashClo = MhClo.Load(Path.Combine(assets, "eyelashes", "eyelashes01", "eyelashes01.mhclo"));
        var eyeTex = PngTexture.Load(Path.Combine(assets, "eyes", "materials", "green_eye.png"));
        var proxy = MhMesh.LoadObj(Path.Combine(assets, "eyes", "low-poly", "low-poly.obj"));

        var eve = OurParams.Eve();
        var rawPos = OurParams.BuildPositions(mesh, eve);
        var rawFrame = HeadFrame.Compute(mesh, rawPos);
        var fit = EyeFit.Fit(mesh, rawPos, rawFrame, proxy, Path.Combine(assets, "eyes", "materials", "green_eye.png"));
        var pos0 = fit.Pos;

        // ---------- target 2: mouth surgery on the neutral ----------
        Console.WriteLine("== mouth surgery ==");
        var frame0 = HeadFrame.Compute(mesh, pos0);
        var anchorsPre = FacialExpr.ComputeAnchors(mesh, pos0, frame0);
        var surgery = MouthSurgery.Apply(mesh, pos0, anchorsPre);
        Console.WriteLine("  " + surgery.Report);
        var pos = surgery.Pos;
        var frame = HeadFrame.Compute(mesh, pos);
        var anchors = FacialExpr.ComputeAnchors(mesh, pos, frame);

        // ---------- target 1: smoothed delta fields ----------
        Console.WriteLine("== delta fields ==");
        var ds = FacialExpr.PrepareDeltas(mesh, pos, anchors);
        Console.Write(ds.Report);

        // ---------- shared skin bakes ----------
        Console.WriteLine("== skin bakes ==");
        var baked = SkinOptics.Bake(mesh, pos, frame, derivDir);
        var curv = SkinOptics.CurvatureRadiusMm(mesh, pos, frame);
        var thick = ThicknessMap.Compute(mesh, pos, frame);
        var profile = SkinProfile.Build();
        var detail = TileableDetail.Generate(derivDir);

        bool Keep(string g) =>
            g == "body" || g == "helper-upper-teeth" || g == "helper-lower-teeth" || g == "helper-tongue";
        var baseMesh = RenderMesh.FromMh(mesh, Keep);

        // Fold-eligible quads (render-mesh indexing): quads with
        // >= 3 body verts inside the lip fold box. In an open pose
        // these are the single-surface fold quads that stretch
        // across the opening (see FacialExpr's fold notes); the
        // Render step drops the ones whose posed height exceeds
        // 13 mm at > 3.2x their neutral height, opening a real
        // sight path lip -> teeth -> tongue -> cavity. Closed and
        // mild poses keep every quad.
        var foldQuads = new HashSet<int>();
        {
            int rq = 0;
            for (int q = 0; q < mesh.QuadCount; q++)
            {
                if (!Keep(mesh.QuadGroups[q])) continue;
                int inside = 0;
                double cx = 0;
                for (int k = 0; k < 4; k++)
                {
                    int vi = mesh.QuadIndices[q * 4 + k];
                    cx += pos[vi * 3];
                    if (anchors.VertGroup[vi] != "body") continue;
                    double px = pos[vi * 3], py = pos[vi * 3 + 1], pz = pos[vi * 3 + 2];
                    if (Math.Abs(px - anchors.Mouth.X) < 0.29 && py > anchors.Mouth.Y - 0.06 && py < anchors.Mouth.Y + 0.04 && pz > anchors.Mouth.Z - 0.10)
                        inside++;
                }
                // centroid gate keeps the commissure/cheek wall
                // quads out — culling those opened see-through
                // holes at the mouth corners
                if (inside >= 3 && Math.Abs(cx / 4 - anchors.Mouth.X) < 0.25) foldQuads.Add(rq);
                rq++;
            }
        }
        RenderMesh DropStretched(RenderMesh src, float[] posed)
        {
            var quads = new List<int>(); var groups = new List<string>();
            int dropped = 0;
            for (int q = 0; q < src.QuadCount; q++)
            {
                bool drop = false;
                if (foldQuads.Contains(q))
                {
                    double mnN = double.MaxValue, mxN = double.MinValue, mnP = double.MaxValue, mxP = double.MinValue;
                    for (int k = 0; k < 4; k++)
                    {
                        int vi = src.Quads[q * 4 + k];
                        double yn = pos[vi * 3 + 1], yp = posed[vi * 3 + 1];
                        if (yn < mnN) mnN = yn; if (yn > mxN) mxN = yn;
                        if (yp < mnP) mnP = yp; if (yp > mxP) mxP = yp;
                    }
                    double hN = mxN - mnN, hP = mxP - mnP;
                    drop = hP > 0.11 && hP > 2.8 * Math.Max(hN, 0.004);
                }
                if (drop) { dropped++; continue; }
                for (int k = 0; k < 4; k++) quads.Add(src.Quads[q * 4 + k]);
                groups.Add(src.Groups[q]);
            }
            if (dropped > 0) Console.WriteLine($"    (fold stretch cull: dropped {dropped} quads)");
            return new RenderMesh
            {
                Positions = src.Positions, Uvs = src.Uvs, Quads = quads.ToArray(), Groups = groups.ToArray(),
                VertexTint = src.VertexTint, VertexScalar = src.VertexScalar, VertexScalar2 = src.VertexScalar2,
            };
        }
        baseMesh.VertexTint = surgery.Tint;
        RenderMesh Body(float[] p)
        {
            var b = baseMesh.WithPositions(p);
            b.VertexScalar = thick; b.VertexScalar2 = curv;
            return b;
        }
        var lashesNeutral = MhClo.Fit(lashClo, lashProxy, mesh, pos, "eyelashes01");

        void Render(string tag, float[] posed, double blinkW, double jawW,
            int w, int h, double frameHeight, double az,
            (double X, double Y, double Z)? target = null)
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
                "helper-upper-teeth" or "helper-lower-teeth" => new FragMat6(null, (0.84, 0.80, 0.73), Roughness: 0.30, F0: 0.03, EnvIntensity: 0.6, DoubleSided: true),
                "helper-tongue" => new FragMat6(null, (0.55, 0.22, 0.24), Roughness: 0.42, F0: 0.03, EnvIntensity: 0.6),
                "mouth-cavity" => new FragMat6(null, (0.07, 0.02, 0.025), Roughness: 0.95, F0: 0.02, EnvIntensity: 0.1, DoubleSided: true),
                _ => new FragMat6(skinF, (1, 1, 1), Roughness: 0.42, F0: 0.028,
                        Wrap: 0.38, Transmission: 0.55, SssColour: (0.85, 0.22, 0.10),
                        NormalTex: normalF, NormalStrength: 0.4,
                        RoughnessTex: roughF, MicroNormalTex: null, MicroTile: 9.0,
                        SkinPbr: true, Detail: true,
                        Sss: SssMode.PreInt, Profile: profile, DeltaTex: baked.DeltaRatio,
                        SpecBroadW: CalBroad, SpecTightW: CalTight, EnvSpecScale: CalEnv,
                        DetailNormalTex: detail.Normal,
                        DetailRoughTex: detail.Rough,
                        DetailAlbedoTex: detail.Albedo,
                        DetailTile: 26.0, DetailStrength: 0.6),
            };
            var bodyMesh = Body(posed);
            if (jawW > 0.03) bodyMesh = DropStretched(bodyMesh, posed);
            var layers = new List<(RenderMesh, Func<string, FragMat6>)>
            {
                (bodyMesh, Mat),
                (fit.Left.Ball, Mat), (fit.Right.Ball, Mat),
                (fit.Left.Cornea, Mat), (fit.Right.Cornea, Mat),
                (fit.Left.TearLine, Mat), (fit.Right.TearLine, Mat),
                (FacialExpr.PoseLashes(lashesNeutral, lashClo, pos, posed, anchors, blinkW), Mat),
                (FacialExpr.MouthCavity(anchors, jawW), Mat),
            };
            var img = Renderer6.Render(layers, frame, eve.Detail, az, w, h, frameHeight, target: target);
            string file = Path.Combine(outDir, $"{tag}.png");
            img.SavePng(file);
            Console.WriteLine($"  wrote {file}");
        }

        var eyeTarget = ((frame.EyeL.X + frame.EyeR.X) / 2, frame.EyeY + 0.02, (frame.EyeL.Z + frame.EyeR.Z) / 2);
        var mouthTarget = (frame.Mouth.X, frame.Mouth.Y - 0.06, frame.Mouth.Z);
        double[] weights = { 0, 0.25, 0.5, 0.75, 1.0 };

        // ---------- neutral (surgery regression check) ----------
        Console.WriteLine("== neutral ==");
        Render("eve-r7-front", pos, 0, 0, 560, 700, 2.2, 0);

        // ---------- interpolation bands ----------
        Console.WriteLine("== band: smile ==");
        for (int i = 0; i < weights.Length; i++)
        {
            var p = FacialExpr.Pose(mesh, pos, anchors, ds, ("smile", weights[i]));
            Render($"band-smile-{i}", p, 0, 0, 460, 575, 2.2, 0);
        }
        Console.WriteLine("== band: blink ==");
        for (int i = 0; i < weights.Length; i++)
        {
            var p = FacialExpr.Pose(mesh, pos, anchors, ds, ("blink", weights[i]));
            Render($"band-blink-{i}", p, weights[i], 0, 620, 500, 0.82, 0, eyeTarget);
        }
        Console.WriteLine("== band: jaw-open ==");
        for (int i = 0; i < weights.Length; i++)
        {
            var p = FacialExpr.Pose(mesh, pos, anchors, ds, ("jaw-open", weights[i]));
            Render($"band-jaw-{i}", p, 0, weights[i], 560, 500, 1.05, 15, mouthTarget);
        }

        // ---------- mouth close-ups (target-2 acceptance) ----------
        Console.WriteLine("== mouth close-ups ==");
        var jaw50 = FacialExpr.Pose(mesh, pos, anchors, ds, ("jaw-open", 0.5));
        var jaw100 = FacialExpr.Pose(mesh, pos, anchors, ds, ("jaw-open", 1.0));
        Render("mouth-open-50", jaw50, 0, 0.5, 560, 500, 1.05, 22, mouthTarget);
        Render("mouth-open-100", jaw100, 0, 1.0, 560, 500, 1.05, 22, mouthTarget);
        Render("mouth-open-front", jaw100, 0, 1.0, 560, 500, 1.05, 0, mouthTarget);

        // ---------- full expression set ----------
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
            var posed = FacialExpr.Pose(mesh, pos, anchors, ds, pose);
            Render($"expr-{tag}", posed, bw, jw, 460, 575, 2.2, 0);
        }
        Console.WriteLine("round7 done");
    }
}
