namespace MhSpike;

/// <summary>
/// Current-state portrait driver (user request 2026-12-23, "aae
/// 长啥样了"): Adam and Eve side by side, full body, front,
/// neutral expression and stance, through the full round-6/7
/// stack — MH diffuse + round-5 true SSS (PreInt) + round-6
/// tileable detail layer + PBR skin, fitted eyes (ball + cornea
/// + tear line), lashes, round-7 mouth surgery on the neutral.
/// Eve wears the round-8 A-line skirt (cloth sim settled at
/// rest); Adam is unclothed, as he currently is. Both bald, as
/// in rounds 7/8. Soft tissue at rest is the identity (round-8
/// neutral regression: 0.0000 dm), so it is not re-run.
/// Run with argument "portrait".
/// </summary>
public static class Portrait
{
    private const double CalBroad = 0.32, CalTight = 0.38, CalEnv = 0.30;

    private sealed class CharResult
    {
        public required RenderMesh Body;
        public required List<(RenderMesh, Func<string, FragMat6>)> Layers;
        public required HeadFrame Frame;
        public required DetailParams Detail;
        public double MinY, MaxY, CentreZ;
    }

    public static void Run(string root, string assets)
    {
        TargetLib.Root = assets;
        string outDir = Path.Combine(root, "renders_portrait");
        Directory.CreateDirectory(outDir);

        var mesh = MhMesh.LoadObj(Path.Combine(assets, "mesh", "base.obj"));
        var lashTex = PngTexture.Load(Path.Combine(assets, "eyelashes", "eyelashes01", "eyelashes01.png"));
        var lashProxy = MhMesh.LoadObj(Path.Combine(assets, "eyelashes", "eyelashes01", "eyelashes01.obj"));
        var lashClo = MhClo.Load(Path.Combine(assets, "eyelashes", "eyelashes01", "eyelashes01.mhclo"));
        var proxy = MhMesh.LoadObj(Path.Combine(assets, "eyes", "low-poly", "low-poly.obj"));

        CharResult BuildChar(CharSpec spec, string skinFile, string eyeFile, string tag)
        {
            string derivDir = Path.Combine(outDir, "derived-" + tag);
            Directory.CreateDirectory(derivDir);
            var skin = PngTexture.Load(Path.Combine(assets, "skins", "textures", skinFile));
            var normal = DerivedTextures.NormalFromDiffuse(skin, Path.Combine(derivDir, "normal_derived.png"));
            var rough = SkinMaps.RoughnessFromDiffuse(skin, Path.Combine(derivDir, "roughness_derived.png"));
            var eyeTex = PngTexture.Load(Path.Combine(assets, "eyes", "materials", eyeFile));

            var rawPos = OurParams.BuildPositions(mesh, spec);
            var rawFrame = HeadFrame.Compute(mesh, rawPos);
            var fit = EyeFit.Fit(mesh, rawPos, rawFrame, proxy, Path.Combine(assets, "eyes", "materials", eyeFile));
            var frame0 = HeadFrame.Compute(mesh, fit.Pos);
            var anchorsPre = FacialExpr.ComputeAnchors(mesh, fit.Pos, frame0);
            var surgery = MouthSurgery.Apply(mesh, fit.Pos, anchorsPre);
            Console.WriteLine($"[{tag}] surgery: {surgery.Report}");
            var pos = surgery.Pos;
            var frame = HeadFrame.Compute(mesh, pos);
            var anchors = FacialExpr.ComputeAnchors(mesh, pos, frame);

            var baked = SkinOptics.Bake(mesh, pos, frame, derivDir);
            var curv = SkinOptics.CurvatureRadiusMm(mesh, pos, frame);
            var thick = ThicknessMap.Compute(mesh, pos, frame);
            var profile = SkinProfile.Build();
            var detail = TileableDetail.Generate(derivDir);

            bool Keep(string g) =>
                g == "body" || g == "helper-upper-teeth" || g == "helper-lower-teeth" || g == "helper-tongue";
            var body = RenderMesh.FromMh(mesh, Keep);
            body.VertexTint = surgery.Tint;
            body = body.WithPositions(pos);
            body.VertexScalar = thick; body.VertexScalar2 = curv;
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
                        DetailTile: 26.0, DetailStrength: 0.6),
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

            // body bounds from body-group verts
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
            Console.WriteLine($"[{tag}] body Y [{minY:F2}, {maxY:F2}], height {maxY - minY:F2} dm");
            return new CharResult
            {
                Body = body, Layers = layers, Frame = frame, Detail = spec.Detail,
                MinY = minY, MaxY = maxY, CentreZ = sz / n,
            };
        }

        var adam = BuildChar(OurParams.Adam(), "young_lightskinned_male_diffuse.png", "brown_eye.png", "adam");
        var eveSpec = OurParams.Eve();
        var eve = BuildChar(eveSpec, "young_lightskinned_female_diffuse.png", "green_eye.png", "eve");

        // ---- Eve's skirt: round-8 cloth, settled at rest ----
        Console.WriteLine("== eve skirt settle ==");
        var evePos = eve.Body.Positions;
        var clothSdf = BodySdf.Build(mesh, evePos, (-3.0, -3.8, -2.2), (3.0, 1.3, 2.6), 0.08, 0.45, (0, -0.3, 0.35), "hips-legs");
        var cloth = ClothSim.Build(mesh, evePos, clothSdf);
        Console.WriteLine("  " + cloth.Report);
        cloth.Reset();
        for (double t = 0; t < 1.4; t += 1.0 / 120.0) cloth.Step(1.0 / 120.0, 10);
        Console.WriteLine($"  settled: minSdf {cloth.MinSdf():F3} dm (pinned ring {cloth.MinSdfPinned():F3})");
        eve.Layers.Add((cloth.ToRenderMesh(), eve.Layers[0].Item2));

        void RenderFull(CharResult c, string tag)
        {
            double h = c.MaxY - c.MinY;
            double fh = h * 1.07;
            var target = (0.0, (c.MinY + c.MaxY) / 2, c.CentreZ);
            var img = Renderer6.Render(c.Layers, c.Frame, c.Detail, 0, 760, 1900, fh, target: target);
            string file = Path.Combine(outDir, $"{tag}.png");
            img.SavePng(file);
            Console.WriteLine($"  wrote {file}");
        }

        RenderFull(adam, "adam-full");
        RenderFull(eve, "eve-full");

        // Eve half-body: face + skirt drape, closer.
        {
            double fh = 12.8;
            var target = (0.0, 2.45, eve.CentreZ);
            var img = Renderer6.Render(eve.Layers, eve.Frame, eve.Detail, 0, 950, 1550, fh, target: target);
            string file = Path.Combine(outDir, "eve-half.png");
            img.SavePng(file);
            Console.WriteLine($"  wrote {file}");
        }
        Console.WriteLine("portrait done");
    }
}
