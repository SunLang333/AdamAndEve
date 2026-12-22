namespace MhSpike;

/// <summary>
/// Round-2 driver: MH CC0 foundation (release-package skin/eye textures +
/// detail targets) + our own layers (parameter mapping, procedural offsets,
/// procedural skin detail, parametric hair), plus the Humanoid joint map.
/// Run with argument "round2". Round-1 behaviour is unchanged without it.
/// </summary>
public static class Round2
{
    public static void Run(string root, string assets)
    {
        TargetLib.Root = assets;
        string outDir = Path.Combine(root, "renders2");
        Directory.CreateDirectory(outDir);

        var mesh = MhMesh.LoadObj(Path.Combine(assets, "mesh", "base.obj"));
        var skinF = PngTexture.Load(Path.Combine(assets, "skins", "textures", "young_lightskinned_female_diffuse.png"));
        var skinM = PngTexture.Load(Path.Combine(assets, "skins", "textures", "young_lightskinned_male_diffuse.png"));
        var eyeTex = new Dictionary<string, PngTexture>();
        PngTexture Eye(string name)
        {
            if (!eyeTex.TryGetValue(name, out var t))
                eyeTex[name] = t = PngTexture.Load(Path.Combine(assets, "eyes", "materials", $"{name}_eye.png"));
            return t;
        }

        // The base mesh's helper eyeballs are placeholders whose UVs point at a
        // plain patch of the skin atlas — in MakeHuman they are replaced by an
        // eye proxy. We do the same: the CC0 low-poly eye proxy (own UVs, made
        // for the *_eye.png textures), fitted onto each morph by aligning its
        // eyeball centres to the morphed helper-eye centres (uniform scale +
        // translation — our fitting code, the .mhpxy mapping is not used).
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
            double dProxy = Math.Abs(pl.X - pr.X);
            double dMorph = Math.Abs(fr.EyeL.X - fr.EyeR.X);
            double s = dMorph / dProxy;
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
            // Only lash layer 1: the shells are alpha-textured in MH and we have
            // no alpha path, so both layers render as thick black bands; one
            // layer reads as a lash line, two read as goggles.
            g.EndsWith("eyelashes-1");
        var baseMesh = RenderMesh.FromMh(mesh, Keep);

        void RenderChar(string name, CharSpec spec, bool plain, bool withHair, int w, int h, params double[] azs)
            => RenderCharW(name, spec, plain, withHair, plain ? 0.0 : 0.35, w, h, azs);

        void RenderCharW(string name, CharSpec spec, bool plain, bool withHair, double skinWrap, int w, int h, params double[] azs)
        {
            var pos = OurParams.BuildPositions(mesh, spec);
            var frame = HeadFrame.Compute(mesh, pos);
            Console.WriteLine($"{name}: centre {Fmt(frame.Centre)} eyeY {frame.EyeY:F2} nose {Fmt(frame.NoseTip)} mouth {Fmt(frame.Mouth)} chin {Fmt(frame.Chin)} R {frame.Radius:F2}");
            bool female = spec.Sex < 0.5;
            var skin = female ? skinF : skinM;
            var eye = Eye(spec.Eye);
            FragMat Mat(string g) => g switch
            {
                "proxy-eye" => new FragMat(eye, (1, 1, 1), 0.40, 70, false),
                "helper-upper-teeth" or "helper-lower-teeth" => new FragMat(null, (0.82, 0.79, 0.72), 0.10, 30, false),
                "helper-tongue" => new FragMat(null, (0.52, 0.20, 0.22), 0.20, 24, false),
                _ when g.Contains("eyelashes") => new FragMat(null, (0.012, 0.010, 0.010), 0.0, 8, false),
                _ => new FragMat(skin, (1, 1, 1), 0.10, 28, Detail: !plain, Wrap: skinWrap),
            };
            var layers = new List<(RenderMesh, Func<string, FragMat>)>
            {
                (baseMesh.WithPositions(pos), Mat),
                (FitEyes(frame), Mat),
            };
            if (withHair && spec.Hair is not null)
            {
                var hair = OurHair.Generate(mesh, pos, frame, spec.Hair);
                var hc = spec.Hair.Colour;
                layers.Add((hair, _ => new FragMat(null, hc, 0.22, 18, false, DoubleSided: true)));
                Console.WriteLine($"  hair: {hair.QuadCount} quads");
            }
            var detail = plain ? DetailParams.Off : spec.Detail;
            foreach (double az in azs)
            {
                string view = az == 0 ? "front" : az == 90 ? "profile" : "three-quarter";
                var img = Renderer2.Render(layers, frame, detail, az, w, h);
                string file = Path.Combine(outDir, $"{name}-{view}.png");
                img.SavePng(file);
                Console.WriteLine($"  wrote {file}");
            }
        }

        // 1) MH as-shipped: macro + release textures, nothing of ours.
        RenderChar("mh-female", new CharSpec { Name = "mh-female", Sex = 0.0 }, plain: true, withHair: false, 480, 600, 0, 35, 90);
        RenderChar("mh-male", new CharSpec { Name = "mh-male", Sex = 1.0 }, plain: true, withHair: false, 480, 600, 0, 35, 90);

        // 2) MH + ours: authored Adam/Eve through our parameter stack.
        RenderChar("eve-ours", OurParams.Eve(), plain: false, withHair: true, 480, 600, 0, 35, 90);
        RenderChar("adam-ours", OurParams.Adam(), plain: false, withHair: true, 480, 600, 0, 35, 90);

        // 3) Detail layer proof: Eve's geometry, detail off vs on, no hair (skin only).
        var eve = OurParams.Eve();
        var eveNoDetail = new CharSpec { Name = "eve-detail-off", Sex = 0.0, Eye = eve.Eye, Named = eve.Named, Detail = DetailParams.Off };
        RenderChar("eve-detail-off", eveNoDetail, plain: true, withHair: false, 560, 700, 0);
        var eveDetail = new CharSpec { Name = "eve-detail-on", Sex = 0.0, Eye = eve.Eye, Named = eve.Named, Detail = eve.Detail };
        RenderChar("eve-detail-on", eveDetail, plain: false, withHair: false, 560, 700, 0);
        var adamNoDetail = new CharSpec { Name = "adam-detail-off", Sex = 1.0, Eye = "brown", Named = OurParams.Adam().Named, Detail = DetailParams.Off };
        RenderChar("adam-detail-off", adamNoDetail, plain: true, withHair: false, 560, 700, 0);
        var adamDetail = new CharSpec { Name = "adam-detail-on", Sex = 1.0, Eye = "brown", Named = OurParams.Adam().Named, Detail = OurParams.Adam().Detail };
        RenderChar("adam-detail-on", adamDetail, plain: false, withHair: false, 560, 700, 0);

        // 3b) SSS approximation proof: Eve, wrap lighting off vs on.
        var eveSss = new CharSpec { Name = "eve-sss", Sex = 0.0, Eye = eve.Eye, Named = eve.Named, Detail = eve.Detail };
        RenderCharW("eve-sss-off", eveSss, plain: false, withHair: false, skinWrap: 0.0, 560, 700, 0, 35);
        RenderCharW("eve-sss-on", eveSss, plain: false, withHair: false, skinWrap: 0.5, 560, 700, 0, 35);

        // 4) Population: four seeds through the full stack.
        foreach (int seed in new[] { 3, 17, 42, 88 })
        {
            var spec = OurParams.FromSeed(seed);
            spec.Name = $"pop-seed{seed}";
            Console.WriteLine($"seed {seed}: sex {spec.Sex} eye {spec.Eye} freckles {spec.Detail.Freckles:F2} stubble {spec.Detail.Stubble:F2}");
            RenderChar(spec.Name, spec, plain: false, withHair: true, 400, 500, 0);
        }

        // 5) Humanoid joint map.
        Joints.ExportMap(mesh, Path.Combine(root, "humanoid-joint-map.csv"));
        Console.WriteLine("round2 done");
    }

    private static string Fmt((double X, double Y, double Z) p) => $"({p.X:F2},{p.Y:F2},{p.Z:F2})";
}
