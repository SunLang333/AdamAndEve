namespace MhSpike;

/// <summary>
/// Round-5 driver: the two things round 4 was called out for faking.
///   1. SSS: pre-integrated skin shading (SkinProfile LUT of the
///      measured six-Gaussian diffusion profile) vs round 4's empirical
///      wrap vs plain Lambert+GGX — a three-way comparison on the same
///      framing, same albedo, same (calibrated) specular, so only the
///      SSS model varies.
///   2. Skin maps COMPUTED from a two-layer Kubelka–Munk optics model
///      driven by melanin/haemoglobin parameter fields (SkinOptics),
///      rendered against the MH photographic diffuse under identical
///      shading.
///   3. Specular recalibration: round-4 lobe weights (0.60/0.55, env
///      0.55) vs round-5 (0.32/0.38, env 0.30), F0 stays 0.028.
/// All round-5 renders are bald (material study — hair would occlude
/// the terminator); eyes and fitted lashes are the round-4 setup.
/// Eve only: the deliverable sheets are Eve close-ups.
/// Run with argument "round5".
/// </summary>
public static class Round5
{
    // Round-5 specular calibration (task 3).
    private const double CalBroad = 0.32, CalTight = 0.38, CalEnv = 0.30;
    // Round-4 values, for the "before" renders.
    private const double OldBroad = 0.60, OldTight = 0.55, OldEnv = 0.55;

    public static void Run(string root, string assets)
    {
        TargetLib.Root = assets;
        string outDir = Path.Combine(root, "renders5");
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

        var eve = OurParams.Eve();
        var pos = OurParams.BuildPositions(mesh, eve);
        var frame = HeadFrame.Compute(mesh, pos);

        Console.WriteLine("== skin optics bake (Eve) ==");
        var baked = SkinOptics.Bake(mesh, pos, frame, derivDir);
        var normalC = DerivedTextures.NormalFromDiffuse(baked.Albedo,
            Path.Combine(derivDir, "skin_albedo_computed_normal_derived.png"), strength: 1.0);

        Console.WriteLine("== curvature (Eve) ==");
        var curv = SkinOptics.CurvatureRadiusMm(mesh, pos, frame);

        Console.WriteLine("== SSS profile LUT ==");
        var profile = SkinProfile.Build();

        var thick = ThicknessMap.Compute(mesh, pos, frame);

        bool Keep4(string g) =>
            g == "body" || g == "helper-upper-teeth" || g == "helper-lower-teeth" || g == "helper-tongue";
        var baseMesh = RenderMesh.FromMh(mesh, Keep4);

        // Eye proxy fitting (round-4 code path).
        var proxy = MhMesh.LoadObj(Path.Combine(assets, "eyes", "low-poly", "low-poly.obj"));
        var proxyBase = RenderMesh.FromMh(proxy, _ => true);
        RenderMesh FitEyes()
        {
            (double X, double Y, double Z) Side(bool plus)
            {
                double sx = 0, sy = 0, sz = 0; int n = 0;
                for (int v = 0; v < proxy.VertexCount; v++)
                    if ((proxy.Positions[v * 3] > 0) == plus)
                    { sx += proxy.Positions[v * 3]; sy += proxy.Positions[v * 3 + 1]; sz += proxy.Positions[v * 3 + 2]; n++; }
                return (sx / n, sy / n, sz / n);
            }
            var pl = Side(true); var pr = Side(false);
            double s = Math.Abs(frame.EyeL.X - frame.EyeR.X) / Math.Abs(pl.X - pr.X);
            var pc = ((pl.X + pr.X) / 2, (pl.Y + pr.Y) / 2, (pl.Z + pr.Z) / 2);
            var mc = ((frame.EyeL.X + frame.EyeR.X) / 2, (frame.EyeL.Y + frame.EyeR.Y) / 2, (frame.EyeL.Z + frame.EyeR.Z) / 2);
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
        var eyes = FitEyes();
        var lashes = MhClo.Fit(lashClo, lashProxy, mesh, pos, "eyelashes01");

        RenderMesh Body()
        {
            var body = baseMesh.WithPositions(pos);
            body.VertexScalar = thick;
            body.VertexScalar2 = curv;
            return body;
        }

        // ---------- round-4 pipeline at round-5 framing (sheet column 1) ----------
        void RenderR4(string fileTag, int w, int h, double frameHeight, double az)
        {
            FragMat4 Mat(string g) => g switch
            {
                "proxy-eye" => new FragMat4(eyeTex, (1, 1, 1), Roughness: 0.08, F0: 0.03, EnvIntensity: 1.0),
                "eyelashes01" => new FragMat4(lashTex, (1, 1, 1), Roughness: 0.9, F0: 0.02,
                        DoubleSided: true, Alpha: AlphaMode.Cutout, AlphaCutoff: 0.32, EnvIntensity: 0.25),
                "helper-upper-teeth" or "helper-lower-teeth" => new FragMat4(null, (0.82, 0.79, 0.72), Roughness: 0.32, F0: 0.03, EnvIntensity: 0.6),
                "helper-tongue" => new FragMat4(null, (0.52, 0.20, 0.22), Roughness: 0.45, F0: 0.03, EnvIntensity: 0.6),
                _ => new FragMat4(skinF, (1, 1, 1), Roughness: 0.42, F0: 0.028,
                        Wrap: 0.38, Transmission: 0.55, SssColour: (0.85, 0.22, 0.10),
                        NormalTex: normalF, NormalStrength: 0.4,
                        RoughnessTex: roughF, MicroNormalTex: microN, MicroTile: 9.0,
                        SkinPbr: true, Detail: true),
            };
            var layers = new List<(RenderMesh, Func<string, FragMat4>)> { (Body(), Mat), (eyes, Mat), (lashes, Mat) };
            var img = Renderer4.Render(layers, frame, eve.Detail, az, w, h, frameHeight);
            string file = Path.Combine(outDir, $"{fileTag}.png");
            img.SavePng(file);
            Console.WriteLine($"  wrote {file}");
        }

        // ---------- round-5 pipeline ----------
        void RenderR5(string fileTag, SssMode sss, bool computed, double broadW, double tightW, double envScale,
            int w, int h, double frameHeight, double az,
            (double X, double Y, double Z)? target = null,
            (double X, double Y, double Z)? keyLight = null)
        {
            var albedo = computed ? baked.Albedo : skinF;
            var macroN = computed ? normalC : normalF;
            var roughT = computed ? baked.Roughness : roughF;
            FragMat5 Mat(string g) => g switch
            {
                "proxy-eye" => new FragMat5(eyeTex, (1, 1, 1), Roughness: 0.08, F0: 0.03, EnvIntensity: 1.0),
                "eyelashes01" => new FragMat5(lashTex, (1, 1, 1), Roughness: 0.9, F0: 0.02,
                        DoubleSided: true, Alpha: AlphaMode.Cutout, AlphaCutoff: 0.32, EnvIntensity: 0.25),
                "helper-upper-teeth" or "helper-lower-teeth" => new FragMat5(null, (0.82, 0.79, 0.72), Roughness: 0.32, F0: 0.03, EnvIntensity: 0.6),
                "helper-tongue" => new FragMat5(null, (0.52, 0.20, 0.22), Roughness: 0.45, F0: 0.03, EnvIntensity: 0.6),
                _ => new FragMat5(albedo, (1, 1, 1), Roughness: 0.42, F0: 0.028,
                        Wrap: 0.38, Transmission: 0.55, SssColour: (0.85, 0.22, 0.10),
                        NormalTex: macroN, NormalStrength: 0.4,
                        RoughnessTex: roughT, MicroNormalTex: microN, MicroTile: 9.0,
                        SkinPbr: true, Detail: !computed,
                        Sss: sss, Profile: profile, DeltaTex: baked.DeltaRatio,
                        ComputedMaps: computed,
                        SpecBroadW: broadW, SpecTightW: tightW, EnvSpecScale: envScale),
            };
            var layers = new List<(RenderMesh, Func<string, FragMat5>)> { (Body(), Mat), (eyes, Mat), (lashes, Mat) };
            var img = Renderer5.Render(layers, frame, eve.Detail, az, w, h, frameHeight,
                target: target, keyLight: keyLight);
            string file = Path.Combine(outDir, $"{fileTag}.png");
            img.SavePng(file);
            Console.WriteLine($"  wrote {file}");
        }

        // ---------- main sheet renders ----------
        Console.WriteLine("== main renders (close-up framing, no hair) ==");
        RenderR4("eve-r5-r4-front", 560, 700, 2.2, 0);
        RenderR4("eve-r5-r4-three-quarter", 560, 700, 2.2, 35);
        RenderR5("eve-r5-front", SssMode.PreInt, false, CalBroad, CalTight, CalEnv, 560, 700, 2.2, 0);
        RenderR5("eve-r5-three-quarter", SssMode.PreInt, false, CalBroad, CalTight, CalEnv, 560, 700, 2.2, 35);

        // ---------- SSS three-way: side key so the terminator crosses the cheek ----------
        Console.WriteLine("== SSS three-way ==");
        var cheek = (frame.Centre.X + 0.10, frame.EyeY - 0.34, frame.Centre.Z);
        var sideKey = (0.92, 0.30, 0.55);
        RenderR5("sss-off", SssMode.Off, false, CalBroad, CalTight, CalEnv, 620, 620, 1.55, 20, cheek, sideKey);
        RenderR5("sss-wrap4", SssMode.Wrap4, false, CalBroad, CalTight, CalEnv, 620, 620, 1.55, 20, cheek, sideKey);
        RenderR5("sss-preint", SssMode.PreInt, false, CalBroad, CalTight, CalEnv, 620, 620, 1.55, 20, cheek, sideKey);

        // ---------- computed albedo vs MH diffuse (identical shading) ----------
        Console.WriteLine("== computed-albedo renders ==");
        RenderR5("eve-r5-computed-front", SssMode.PreInt, true, CalBroad, CalTight, CalEnv, 560, 700, 2.2, 0);
        RenderR5("eve-r5-computed-three-quarter", SssMode.PreInt, true, CalBroad, CalTight, CalEnv, 560, 700, 2.2, 35);

        // ---------- specular calibration pair (forehead crop) ----------
        Console.WriteLine("== specular calibration pair ==");
        var forehead = (frame.Centre.X, frame.EyeY + 0.52, frame.Centre.Z + 0.28);
        RenderR5("spec-before", SssMode.PreInt, false, OldBroad, OldTight, OldEnv, 560, 560, 1.30, 10, forehead);
        RenderR5("spec-after", SssMode.PreInt, false, CalBroad, CalTight, CalEnv, 560, 560, 1.30, 10, forehead);

        // ---------- parameter panel bakes ----------
        Console.WriteLine("== parameter panel bakes ==");
        SkinOptics.BakeVertexScalar(mesh, pos, frame, curv,
            r => { double t = Math.Clamp(Math.Log(Math.Max(r, 1.5) / 1.5) / Math.Log(120.0 / 1.5), 0, 1);
                   byte b = (byte)(t * 255); return (b, b, b); },
            Path.Combine(derivDir, "skin_curvature.png"));
        SkinOptics.BakeVertexScalar(mesh, pos, frame, thick,
            t => { byte b = (byte)(Math.Clamp(t, 0, 1) * 255); return (b, b, b); },
            Path.Combine(derivDir, "skin_thickness.png"));
        Console.WriteLine("round5 done");
    }
}
