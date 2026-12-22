namespace MhSpike;

/// <summary>
/// Round-3 driver: same Eve/Adam specs as round 2 (so the sheets compare
/// like with like), but hair is simulated strands with SDF volume
/// collision (HairSim + HeadSdf) rendered as alpha cards, and the skin
/// material is the full Renderer3 model (GGX specular, wrapped diffuse,
/// thickness-driven transmission, derived normal map). Outputs renders3/
/// plus the data the sheet script needs. Run with argument "round3".
/// </summary>
public static class Round3
{
    public static void Run(string root, string assets)
    {
        TargetLib.Root = assets;
        string outDir = Path.Combine(root, "renders3");
        Directory.CreateDirectory(outDir);
        string derivDir = Path.Combine(outDir, "derived");
        Directory.CreateDirectory(derivDir);

        var mesh = MhMesh.LoadObj(Path.Combine(assets, "mesh", "base.obj"));
        var skinF = PngTexture.Load(Path.Combine(assets, "skins", "textures", "young_lightskinned_female_diffuse.png"));
        var skinM = PngTexture.Load(Path.Combine(assets, "skins", "textures", "young_lightskinned_male_diffuse.png"));
        var normalF = DerivedTextures.NormalFromDiffuse(skinF, Path.Combine(derivDir, "young_lightskinned_female_normal_derived.png"));
        var normalM = DerivedTextures.NormalFromDiffuse(skinM, Path.Combine(derivDir, "young_lightskinned_male_normal_derived.png"));
        var hairTex = DerivedTextures.HairCardTexture(Path.Combine(derivDir, "hair-card.png"));
        var eyeTexCache = new Dictionary<string, PngTexture>();
        PngTexture Eye(string name)
        {
            if (!eyeTexCache.TryGetValue(name, out var t))
                eyeTexCache[name] = t = PngTexture.Load(Path.Combine(assets, "eyes", "materials", $"{name}_eye.png"));
            return t;
        }

        var proxy = MhMesh.LoadObj(Path.Combine(assets, "eyes", "low-poly", "low-poly.obj"));
        var proxyBase = RenderMesh.FromMh(proxy, _ => true);
        RenderMesh FitEyes(HeadFrame fr)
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
            double s = Math.Abs(fr.EyeL.X - fr.EyeR.X) / Math.Abs(pl.X - pr.X);
            var pc = ((pl.X + pr.X) / 2, (pl.Y + pr.Y) / 2, (pl.Z + pr.Z) / 2);
            var mc = ((fr.EyeL.X + fr.EyeR.X) / 2, (fr.EyeL.Y + fr.EyeR.Y) / 2, (fr.EyeL.Z + fr.EyeR.Z) / 2);
            var pos = new float[proxy.Positions.Length];
            for (int v = 0; v < proxy.VertexCount; v++)
            {
                pos[v * 3] = (float)(mc.Item1 + (proxy.Positions[v * 3] - pc.Item1) * s);
                pos[v * 3 + 1] = (float)(mc.Item2 + (proxy.Positions[v * 3 + 1] - pc.Item2) * s);
                pos[v * 3 + 2] = (float)(mc.Item3 + (proxy.Positions[v * 3 + 2] - pc.Item3) * s);
            }
            var groups = new string[proxyBase.QuadCount];
            Array.Fill(groups, "proxy-eye");
            return new RenderMesh { Positions = pos, Uvs = proxyBase.Uvs, Quads = proxyBase.Quads, Groups = groups };
        }

        bool Keep(string g) =>
            g == "body" ||
            g == "helper-upper-teeth" || g == "helper-lower-teeth" || g == "helper-tongue" ||
            g.EndsWith("eyelashes-1");
        var baseMesh = RenderMesh.FromMh(mesh, Keep);
        var thickCache = new Dictionary<string, float[]>();
        var sdfCache = new Dictionary<string, HeadSdf>();

        // Renders one character in one configuration. Returns nothing; files land in renders3/.
        void RenderChar(string fileTag, CharSpec spec, bool withHair, HairSim? sim,
            double wrap, double transmission, double normalStrength,
            int w, int h, double frameHeight, params double[] azs)
        {
            var pos = OurParams.BuildPositions(mesh, spec);
            var frame = HeadFrame.Compute(mesh, pos);
            bool female = spec.Sex < 0.5;
            var skin = female ? skinF : skinM;
            var skinN = female ? normalF : normalM;
            var eye = Eye(spec.Eye);
            if (!thickCache.TryGetValue(spec.Name, out var thick))
                thickCache[spec.Name] = thick = ThicknessMap.Compute(mesh, pos, frame);
            var body = baseMesh.WithPositions(pos);
            body.VertexScalar = thick;

            FragMat3 Mat(string g) => g switch
            {
                "proxy-eye" => new FragMat3(eye, (1, 1, 1), Roughness: 0.10, F0: 0.028),
                "helper-upper-teeth" or "helper-lower-teeth" => new FragMat3(null, (0.82, 0.79, 0.72), Roughness: 0.32, F0: 0.03),
                "helper-tongue" => new FragMat3(null, (0.52, 0.20, 0.22), Roughness: 0.45, F0: 0.03),
                _ when g.Contains("eyelashes") => new FragMat3(null, (0.012, 0.010, 0.010), Roughness: 0.85),
                _ => new FragMat3(skin, (1, 1, 1), Roughness: 0.42, F0: 0.028,
                        Wrap: wrap, Transmission: transmission, SssColour: (0.85, 0.22, 0.10),
                        NormalTex: skinN, NormalStrength: normalStrength, Detail: true),
            };
            var detail = spec.Detail;
            foreach (double az in azs)
            {
                var layers = new List<(RenderMesh, Func<string, FragMat3>)>
                {
                    (body, Mat),
                    (FitEyes(frame), Mat),
                };
                if (withHair && sim is not null && spec.Hair is not null)
                {
                    var hp = spec.Hair;
                    var cap = OurHair.GenerateCap(mesh, pos, frame, hp);
                    var capCol = (hp.Colour.R * 0.7, hp.Colour.G * 0.7, hp.Colour.B * 0.7);
                    layers.Add((cap, _ => new FragMat3(null, capCol, Roughness: 0.65, F0: 0.03, DoubleSided: true, Alpha: AlphaMode.Blend)));
                    var eyePos = Renderer3.CameraEye(frame, az, frameHeight);
                    bool femaleHair = spec.Sex < 0.5;
                    var cards = HairSim.BuildCards(sim, eyePos, femaleHair ? 0.070 : 0.072, femaleHair ? 0.018 : 0.016,
                        hairlineAlpha0: femaleHair ? 0.30 : 0.55);
                    layers.Add((cards, _ => new FragMat3(hairTex, hp.Colour, Roughness: 0.5, F0: 0.04,
                        TexRaw: true, UseFlatWithTex: true, DoubleSided: true, Alpha: AlphaMode.Cutout, AlphaCutoff: 0.42, HairShading: true)));
                }
                string view = az == 0 ? "front" : az == 90 ? "profile" : "three-quarter";
                var img = Renderer3.Render(layers, frame, detail, az, w, h, frameHeight);
                string file = Path.Combine(outDir, $"{fileTag}-{view}.png");
                img.SavePng(file);
                Console.WriteLine($"  wrote {file}");
            }
        }

        var eve = OurParams.Eve();
        var adam = OurParams.Adam();

        // --- Hair sims (same seed/params; collision on vs off is the only difference). ---
        HairSim SimFor(CharSpec spec, bool collide, int guides)
        {
            var pos = OurParams.BuildPositions(mesh, spec);
            var frame = HeadFrame.Compute(mesh, pos);
            if (!sdfCache.TryGetValue(spec.Name, out var sdf))
                sdfCache[spec.Name] = sdf = HeadSdf.Build(mesh, pos, frame);
            return HairSim.Simulate(mesh, pos, frame, sdf, spec.Hair!, guides, collide);
        }

        Console.WriteLine("== Eve sims ==");
        var eveSimOn = SimFor(eve, true, 2400);
        var eveSimOff = SimFor(eve, false, 2400);
        {
            var pos = OurParams.BuildPositions(mesh, eve);
            HairSim.Diagnose(eveSimOn, HeadFrame.Compute(mesh, pos), "eve-collide-on");
        }
        Console.WriteLine("== Adam sims ==");
        var adamSimOn = SimFor(adam, true, 1700);
        var adamSimOff = SimFor(adam, false, 1700);

        // --- Main round-3 renders (collision on) + collision-off controls. ---
        Console.WriteLine("== renders: collision on ==");
        RenderChar("eve-r3", eve, true, eveSimOn, wrap: 0.35, transmission: 0.55, normalStrength: 0.5, 480, 600, 2.9, 0, 35);
        RenderChar("adam-r3", adam, true, adamSimOn, wrap: 0.35, transmission: 0.55, normalStrength: 0.5, 480, 600, 2.9, 0, 35);
        Console.WriteLine("== renders: collision off (control) ==");
        RenderChar("eve-r3-nocoll", eve, true, eveSimOff, wrap: 0.35, transmission: 0.55, normalStrength: 0.5, 480, 600, 2.9, 0, 35);
        RenderChar("adam-r3-nocoll", adam, true, adamSimOff, wrap: 0.35, transmission: 0.55, normalStrength: 0.5, 480, 600, 2.9, 0);

        // --- SSS pair: Eve, no hair, three-quarter (ears visible), back light does the work. ---
        Console.WriteLine("== SSS pair ==");
        RenderChar("eve-sss3-off", eve, false, null, wrap: 0.0, transmission: 0.0, normalStrength: 0.5, 560, 700, 2.9, 35);
        RenderChar("eve-sss3-on", eve, false, null, wrap: 0.5, transmission: 1.0, normalStrength: 0.5, 560, 700, 2.9, 35);

        // --- Normal-map pair: Eve, no hair, tight front crop. ---
        Console.WriteLine("== normal pair ==");
        RenderChar("eve-normal-off", eve, false, null, wrap: 0.35, transmission: 0.55, normalStrength: 0.0, 560, 700, 2.35, 0);
        RenderChar("eve-normal-on", eve, false, null, wrap: 0.35, transmission: 0.55, normalStrength: 0.5, 560, 700, 2.35, 0);

        Console.WriteLine("round3 done");
    }
}
