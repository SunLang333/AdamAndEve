namespace MhSpike;

/// <summary>
/// Round-4 driver: same Eve/Adam specs as rounds 2–3, three fixes.
///   1. EYES: the base mesh's helper lash layers are placeholders (their
///      UVs sample plain skin); rounds 2–3 rendered ONLY layer 1 — which
///      the diagnosis in NOTES shows is the LOWER band — as an opaque
///      black solid. Round 4 hides the helpers and fits the real CC0
///      eyelashes01 proxy asset (.mhclo vertex mapping, MhClo.cs) with
///      its alpha lash texture on the cutout path.
///   2. SKIN: Renderer4's full PBR skin (roughness map × region factor,
///      dual-lobe GGX, tiling micro normal with region strength, SSS
///      scattering profile with thickness attenuation, gradient-env
///      diffuse + specular).
///   3. HAIR: groomed sims — Eve side part with descent gate + clumps,
///      Adam directional crop (HairGroom.cs), same SDF/XPBD physics.
/// Outputs renders4/ + the before/after pairs the sheet script composes.
/// Run with argument "round4".
/// </summary>
public static class Round4
{
    public static void Run(string root, string assets)
    {
        TargetLib.Root = assets;
        string outDir = Path.Combine(root, "renders4");
        Directory.CreateDirectory(outDir);
        string derivDir = Path.Combine(outDir, "derived");
        Directory.CreateDirectory(derivDir);

        var mesh = MhMesh.LoadObj(Path.Combine(assets, "mesh", "base.obj"));
        var skinF = PngTexture.Load(Path.Combine(assets, "skins", "textures", "young_lightskinned_female_diffuse.png"));
        var skinM = PngTexture.Load(Path.Combine(assets, "skins", "textures", "young_lightskinned_male_diffuse.png"));
        var normalF = DerivedTextures.NormalFromDiffuse(skinF, Path.Combine(derivDir, "young_lightskinned_female_normal_derived.png"));
        var normalM = DerivedTextures.NormalFromDiffuse(skinM, Path.Combine(derivDir, "young_lightskinned_male_normal_derived.png"));
        var roughF = SkinMaps.RoughnessFromDiffuse(skinF, Path.Combine(derivDir, "young_lightskinned_female_roughness_derived.png"));
        var roughM = SkinMaps.RoughnessFromDiffuse(skinM, Path.Combine(derivDir, "young_lightskinned_male_roughness_derived.png"));
        var microN = SkinMaps.MicroNormal(Path.Combine(derivDir, "skin_micro_normal_derived.png"));
        var hairTex = DerivedTextures.HairCardTexture(Path.Combine(derivDir, "hair-card.png"));
        var lashTex = PngTexture.Load(Path.Combine(assets, "eyelashes", "eyelashes01", "eyelashes01.png"));
        var lashProxy = MhMesh.LoadObj(Path.Combine(assets, "eyelashes", "eyelashes01", "eyelashes01.obj"));
        var lashClo = MhClo.Load(Path.Combine(assets, "eyelashes", "eyelashes01", "eyelashes01.mhclo"));
        var eyeTexCache = new Dictionary<string, PngTexture>();
        PngTexture Eye(string name)
        {
            if (!eyeTexCache.TryGetValue(name, out var t))
                eyeTexCache[name] = t = PngTexture.Load(Path.Combine(assets, "eyes", "materials", $"{name}_eye.png"));
            return t;
        }

        var proxy = MhMesh.LoadObj(Path.Combine(assets, "eyes", "low-poly", "low-poly.obj"));
        var proxyBase = RenderMesh.FromMh(proxy, _ => true);
        RenderMesh FitEyes(HeadFrame fr, float[] pos)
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

        // Round-3 keep (helper lash layer 1, for the "before" renders) and
        // round-4 keep (helpers hidden — the fitted proxy replaces them).
        bool Keep3(string g) =>
            g == "body" || g == "helper-upper-teeth" || g == "helper-lower-teeth" || g == "helper-tongue" ||
            g.EndsWith("eyelashes-1");
        bool Keep4(string g) =>
            g == "body" || g == "helper-upper-teeth" || g == "helper-lower-teeth" || g == "helper-tongue";
        var baseMesh3 = RenderMesh.FromMh(mesh, Keep3);
        var baseMesh4 = RenderMesh.FromMh(mesh, Keep4);
        var thickCache = new Dictionary<string, float[]>();
        var sdfCache = new Dictionary<string, HeadSdf>();
        float[] Thick(CharSpec spec, float[] pos, HeadFrame fr)
        {
            if (!thickCache.TryGetValue(spec.Name, out var t))
                thickCache[spec.Name] = t = ThicknessMap.Compute(mesh, pos, fr);
            return t;
        }

        // ---------- round-3 pipeline render (before images) ----------
        void RenderR3(string fileTag, CharSpec spec, int w, int h, double frameHeight, double az,
            (double X, double Y, double Z) target)
        {
            var pos = OurParams.BuildPositions(mesh, spec);
            var frame = HeadFrame.Compute(mesh, pos);
            bool female = spec.Sex < 0.5;
            var skin = female ? skinF : skinM;
            var skinN = female ? normalF : normalM;
            var eye = Eye(spec.Eye);
            var body = baseMesh3.WithPositions(pos);
            body.VertexScalar = Thick(spec, pos, frame);
            FragMat3 Mat(string g) => g switch
            {
                "proxy-eye" => new FragMat3(eye, (1, 1, 1), Roughness: 0.10, F0: 0.028),
                "helper-upper-teeth" or "helper-lower-teeth" => new FragMat3(null, (0.82, 0.79, 0.72), Roughness: 0.32, F0: 0.03),
                "helper-tongue" => new FragMat3(null, (0.52, 0.20, 22 / 100.0), Roughness: 0.45, F0: 0.03),
                _ when g.Contains("eyelashes") => new FragMat3(null, (0.012, 0.010, 0.010), Roughness: 0.85),
                _ => new FragMat3(skin, (1, 1, 1), Roughness: 0.42, F0: 0.028,
                        Wrap: 0.35, Transmission: 0.55, SssColour: (0.85, 0.22, 0.10),
                        NormalTex: skinN, NormalStrength: 0.5, Detail: true),
            };
            var layers = new List<(RenderMesh, Func<string, FragMat3>)>
            {
                (body, Mat),
                (FitEyes(frame, pos), Mat),
            };
            var img = Renderer3.Render(layers, frame, spec.Detail, az, w, h, frameHeight, target: target);
            string file = Path.Combine(outDir, $"{fileTag}.png");
            img.SavePng(file);
            Console.WriteLine($"  wrote {file}");
        }

        // ---------- round-4 pipeline render ----------
        void RenderR4(string fileTag, CharSpec spec, bool withHair, HairSim? sim,
            int w, int h, double frameHeight, double az,
            (double X, double Y, double Z)? target = null)
        {
            var pos = OurParams.BuildPositions(mesh, spec);
            var frame = HeadFrame.Compute(mesh, pos);
            bool female = spec.Sex < 0.5;
            var skin = female ? skinF : skinM;
            var skinN = female ? normalF : normalM;
            var skinR = female ? roughF : roughM;
            var eye = Eye(spec.Eye);
            var body = baseMesh4.WithPositions(pos);
            body.VertexScalar = Thick(spec, pos, frame);
            var lashes = MhClo.Fit(lashClo, lashProxy, mesh, pos, "eyelashes01");
            FragMat4 Mat(string g) => g switch
            {
                "proxy-eye" => new FragMat4(eye, (1, 1, 1), Roughness: 0.08, F0: 0.03, EnvIntensity: 1.0),
                "eyelashes01" => new FragMat4(lashTex, (1, 1, 1), Roughness: 0.9, F0: 0.02,
                        DoubleSided: true, Alpha: AlphaMode.Cutout, AlphaCutoff: 0.32, EnvIntensity: 0.25),
                "helper-upper-teeth" or "helper-lower-teeth" => new FragMat4(null, (0.82, 0.79, 0.72), Roughness: 0.32, F0: 0.03, EnvIntensity: 0.6),
                "helper-tongue" => new FragMat4(null, (0.52, 0.20, 0.22), Roughness: 0.45, F0: 0.03, EnvIntensity: 0.6),
                _ => new FragMat4(skin, (1, 1, 1), Roughness: 0.42, F0: 0.028,
                        Wrap: 0.38, Transmission: 0.55, SssColour: (0.85, 0.22, 0.10),
                        NormalTex: skinN, NormalStrength: 0.4,
                        RoughnessTex: skinR, MicroNormalTex: microN, MicroTile: 9.0,
                        SkinPbr: true, Detail: true),
            };
            var layers = new List<(RenderMesh, Func<string, FragMat4>)>
            {
                (body, Mat),
                (FitEyes(frame, pos), Mat),
                (lashes, Mat),
            };
            if (withHair && sim is not null && spec.Hair is not null)
            {
                var hp = spec.Hair;
                var cap = OurHair.GenerateCap(mesh, pos, frame, hp);
                var capCol = (hp.Colour.R * 0.7, hp.Colour.G * 0.7, hp.Colour.B * 0.7);
                layers.Add((cap, _ => new FragMat4(null, capCol, Roughness: 0.65, F0: 0.03, DoubleSided: true, Alpha: AlphaMode.Blend, EnvIntensity: 0.4)));
                var eyePos = Renderer4.CameraEye(frame, az, frameHeight, target);
                bool femaleHair = spec.Sex < 0.5;
                var cards = HairSim.BuildCards(sim, eyePos, femaleHair ? 0.070 : 0.072, femaleHair ? 0.018 : 0.016,
                    hairlineAlpha0: femaleHair ? 0.30 : 0.55);
                layers.Add((cards, _ => new FragMat4(hairTex, hp.Colour, Roughness: 0.5, F0: 0.04,
                    TexRaw: true, UseFlatWithTex: true, DoubleSided: true, Alpha: AlphaMode.Cutout, AlphaCutoff: 0.42, HairShading: true, EnvIntensity: 0.0)));
            }
            var img = Renderer4.Render(layers, frame, spec.Detail, az, w, h, frameHeight, target: target);
            string file = Path.Combine(outDir, $"{fileTag}.png");
            img.SavePng(file);
            Console.WriteLine($"  wrote {file}");
        }

        var eve = OurParams.Eve();
        var adam = OurParams.Adam();
        // Groomed Eve runs slightly longer hair (2.05 -> 2.30 dm): the
        // pose-holding sim keeps the combed arc, which consumes length,
        // so at the round-3 length the held style read as a bob.
        var eveG = new CharSpec
        {
            Name = eve.Name, Sex = eve.Sex, Named = eve.Named, Detail = eve.Detail,
            Eye = eve.Eye, Hair = eve.Hair! with { Length = 2.30 },
        };

        // Post-sim groom cleanup (flyaway removal, the digital equivalent
        // of picking strays off a finished style): drop strands that still
        // cross the face zone (HairSim.Diagnose's test) and crown floaters
        // hovering far off the surface. Counts are printed and reported in
        // NOTES — a large count would be a design failure, not a cleanup.
        int CullStrays(HairSim sim, HeadFrame frame, HeadSdf sdf)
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
                    if (y > frame.Centre.Y + 0.10 * frame.Radius && sdf.Sample(x, y, z) > 0.50)
                        return true;
                    // Crown loop: in the upper hemisphere, farther from the
                    // head centre than any root + the layer-offset slack.
                    if (y > frame.Centre.Y)
                    {
                        double dx = x - frame.Centre.X, dy = y - frame.Centre.Y, dz = z - frame.Centre.Z;
                        if (Math.Sqrt(dx * dx + dy * dy + dz * dz) > maxRootDist + 0.32) return true;
                    }
                }
                return false;
            });
            int culled = before - sim.Strands.Count;
            Console.WriteLine($"  [cull] removed {culled} stray strands ({before} -> {sim.Strands.Count})");
            return culled;
        }

        // ---------- groomed hair sims ----------
        HairSim SimFor(CharSpec spec, GroomSpec groom, int guides)
        {
            var pos = OurParams.BuildPositions(mesh, spec);
            var frame = HeadFrame.Compute(mesh, pos);
            if (!sdfCache.TryGetValue(spec.Name, out var sdf))
                sdfCache[spec.Name] = sdf = HeadSdf.Build(mesh, pos, frame);
            return HairSim.Simulate(mesh, pos, frame, sdf, spec.Hair!, guides, true, groom);
        }
        Console.WriteLine("== Eve groomed sim (side part) ==");
        {
            // Probe: blockers in the REST shape alone (0 sim steps) split
            // "the design points at the face" from "the sim drags it there".
            var pos = OurParams.BuildPositions(mesh, eveG);
            var frame = HeadFrame.Compute(mesh, pos);
            if (!sdfCache.TryGetValue(eveG.Name, out var sdf0))
                sdfCache[eveG.Name] = sdf0 = HeadSdf.Build(mesh, pos, frame);
            var rest = HairSim.Simulate(mesh, pos, frame, sdf0, eveG.Hair!, 2400, true, GroomSpec.EveSidePart(), stepsOverride: 0);
            HairSim.Diagnose(rest, frame, "eve-r4-rest-only");
        }
        var eveSim = SimFor(eveG, GroomSpec.EveSidePart(), 2400);
        {
            var pos = OurParams.BuildPositions(mesh, eveG);
            var frame = HeadFrame.Compute(mesh, pos);
            HairSim.Diagnose(eveSim, frame, "eve-r4-groomed-raw");
            CullStrays(eveSim, frame, sdfCache[eveG.Name]);
            HairSim.Diagnose(eveSim, frame, "eve-r4-groomed-final");
        }
        Console.WriteLine("== Adam groomed sim (crop) ==");
        var adamSim = SimFor(adam, GroomSpec.AdamCrop(), 1700);
        {
            var pos = OurParams.BuildPositions(mesh, adam);
            var frame = HeadFrame.Compute(mesh, pos);
            HairSim.Diagnose(adamSim, frame, "adam-r4-groomed-raw");
            CullStrays(adamSim, frame, sdfCache[adam.Name]);
            HairSim.Diagnose(adamSim, frame, "adam-r4-groomed-final");
        }

        // ---------- main renders ----------
        Console.WriteLine("== round-4 main renders ==");
        RenderR4("eve-r4-front", eveG, true, eveSim, 480, 600, 2.9, 0);
        RenderR4("eve-r4-three-quarter", eveG, true, eveSim, 480, 600, 2.9, 35);
        RenderR4("adam-r4-front", adam, true, adamSim, 480, 600, 2.9, 0);
        RenderR4("adam-r4-three-quarter", adam, true, adamSim, 480, 600, 2.9, 35);

        // ---------- eye close-ups: before (R3) / after (R4), same framing ----------
        Console.WriteLine("== eye close-ups ==");
        {
            var pos = OurParams.BuildPositions(mesh, eve);
            var frame = HeadFrame.Compute(mesh, pos);
            var eyeMid = ((frame.EyeL.X + frame.EyeR.X) / 2, frame.EyeY + 0.02, (frame.EyeL.Z + frame.EyeR.Z) / 2);
            RenderR3("eye-before", eve, 760, 520, 1.02, 0, eyeMid);
            RenderR4("eye-after", eve, false, null, 760, 520, 1.02, 0, eyeMid);
        }

        // ---------- material close-ups: before (R3) / after (R4) ----------
        Console.WriteLine("== material close-ups ==");
        {
            var pos = OurParams.BuildPositions(mesh, eve);
            var frame = HeadFrame.Compute(mesh, pos);
            var cheek = (frame.Centre.X + 0.10, frame.EyeY - 0.34, frame.Centre.Z);
            RenderR3("mat-before", eve, 620, 620, 1.55, 20, cheek);
            RenderR4("mat-after", eve, false, null, 620, 620, 1.55, 20, cheek);
        }

        Console.WriteLine("round4 done");
    }
}
