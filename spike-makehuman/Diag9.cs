namespace MhSpike;

/// <summary>
/// Round-9 diagnostic: the pale stepped band at both ankles in the
/// current full-body portrait. A/B renders of one foot under material
/// variants (full / SSS off / no delta tex / no derived normal /
/// flat white) plus per-vertex data at the ankle (curvature radius,
/// thickness, UV, sampled diffuse, sampled delta ratio), so the fix
/// targets the term that actually produces the band.
/// Run with argument "diag9".
/// </summary>
public static class Diag9
{
    public static void Run(string root, string assets)
    {
        TargetLib.Root = assets;
        string outDir = Path.Combine(root, "renders9", "diag");
        Directory.CreateDirectory(outDir);
        string derivDir = Path.Combine(outDir, "derived");
        Directory.CreateDirectory(derivDir);

        var mesh = MhMesh.LoadObj(Path.Combine(assets, "mesh", "base.obj"));
        var skin = PngTexture.Load(Path.Combine(assets, "skins", "textures", "young_lightskinned_male_diffuse.png"));
        var normal = DerivedTextures.NormalFromDiffuse(skin, Path.Combine(derivDir, "normal_derived.png"));
        var rough = SkinMaps.RoughnessFromDiffuse(skin, Path.Combine(derivDir, "roughness_derived.png"));

        var spec = OurParams.Adam();
        var pos = OurParams.BuildPositions(mesh, spec);
        var frame = HeadFrame.Compute(mesh, pos);
        var baked = SkinOptics.Bake(mesh, pos, frame, derivDir);
        var curv = SkinOptics.CurvatureRadiusMm(mesh, pos, frame);
        var thick = ThicknessMap.Compute(mesh, pos, frame);
        var profile = SkinProfile.Build();
        var detail = TileableDetail.Generate(derivDir);

        bool Keep(string g) => g == "body";
        var body = RenderMesh.FromMh(mesh, Keep).WithPositions(pos);
        body.VertexScalar = thick; body.VertexScalar2 = curv;

        // ---- ankle vertex data ----
        // Ankle band: body verts with y in [0.55, 1.25] dm (feet at 0).
        var ankle = new List<int>();
        var vg = EyeFit.VertexGroups(mesh);
        for (int v = 0; v < mesh.VertexCount; v++)
        {
            if (vg[v] != "body") continue;
            double y = pos[v * 3 + 1];
            if (y > -8.9 && y < -6.9 && Math.Abs(pos[v * 3]) < 1.7) ankle.Add(v);
        }
        Console.WriteLine($"ankle verts: {ankle.Count}");
        double cMin = ankle.Min(v => (double)curv[v]), cMax = ankle.Max(v => (double)curv[v]);
        double tMin = ankle.Min(v => (double)thick[v]), tMax = ankle.Max(v => (double)thick[v]);
        Console.WriteLine($"  curvature radius mm: min {cMin:F1} max {cMax:F1}");
        Console.WriteLine($"  thickness: min {tMin:F3} max {tMax:F3}");
        double uMin = ankle.Min(v => (double)mesh.Uvs[v * 2]), uMax = ankle.Max(v => (double)mesh.Uvs[v * 2]);
        double vMin = ankle.Min(v => (double)mesh.Uvs[v * 2 + 1]), vMax = ankle.Max(v => (double)mesh.Uvs[v * 2 + 1]);
        Console.WriteLine($"  UV bbox: u [{uMin:F3},{uMax:F3}] v [{vMin:F3},{vMax:F3}]");
        foreach (int v in ankle.Take(6))
        {
            var s = skin.SampleRaw(mesh.Uvs[v * 2], mesh.Uvs[v * 2 + 1]);
            var d = baked.DeltaRatio.SampleRaw(mesh.Uvs[v * 2], mesh.Uvs[v * 2 + 1]);
            Console.WriteLine($"  v{v}: pos ({pos[v * 3]:F2},{pos[v * 3 + 1]:F2},{pos[v * 3 + 2]:F2}) uv ({mesh.Uvs[v * 2]:F3},{mesh.Uvs[v * 2 + 1]:F3}) " +
                              $"diffuse ({s.R:F2},{s.G:F2},{s.B:F2}) delta ({d.R:F2},{d.G:F2},{d.B:F2}) curv {curv[v]:F1} thick {thick[v]:F2}");
        }
        // Compare with a shin vertex band (y 2.2..2.8) for contrast.
        var shin = new List<int>();
        for (int v = 0; v < mesh.VertexCount; v++)
        {
            if (vg[v] != "body") continue;
            double y = pos[v * 3 + 1];
            if (y > -6.2 && y < -5.4) shin.Add(v);
        }
        if (shin.Count > 0)
        {
            double sc = shin.Average(v => (double)curv[v]);
            var s0 = shin[0];
            var ss = skin.SampleRaw(mesh.Uvs[s0 * 2], mesh.Uvs[s0 * 2 + 1]);
            var sd = baked.DeltaRatio.SampleRaw(mesh.Uvs[s0 * 2], mesh.Uvs[s0 * 2 + 1]);
            Console.WriteLine($"shin verts: {shin.Count}, mean curv {sc:F1} mm; sample diffuse ({ss.R:F2},{ss.G:F2},{ss.B:F2}) delta ({sd.R:F2},{sd.G:F2},{sd.B:F2})");
        }

        // ---- A/B renders of the right foot/ankle ----
        var target = (1.62, -7.75, 0.55);
        Console.WriteLine($"foot target: {target}");
        FragMat6 MatFull(string g) => new FragMat6(skin, (1, 1, 1), Roughness: 0.42, F0: 0.028,
            Wrap: 0.38, Transmission: 0.55, SssColour: (0.85, 0.22, 0.10),
            NormalTex: normal, NormalStrength: 0.4,
            RoughnessTex: rough, MicroNormalTex: null, MicroTile: 9.0,
            SkinPbr: true, Detail: true,
            Sss: SssMode.PreInt, Profile: profile, DeltaTex: baked.DeltaRatio,
            SpecBroadW: 0.32, SpecTightW: 0.38, EnvSpecScale: 0.30,
            DetailNormalTex: detail.Normal, DetailRoughTex: detail.Rough, DetailAlbedoTex: detail.Albedo,
            DetailTile: 26.0, DetailStrength: 0.6);
        var variants = new (string Tag, Func<string, FragMat6> Mat)[]
        {
            ("full", MatFull),
            ("sssoff", g => MatFull(g) with { Sss = SssMode.Off, Transmission = 0 }),
            ("nodelta", g => MatFull(g) with { DeltaTex = null }),
            ("nonormal", g => MatFull(g) with { NormalTex = null, NormalStrength = 0 }),
            ("flat", g => new FragMat6(null, (0.72, 0.55, 0.45), Roughness: 0.6, F0: 0.028, Sss: SssMode.Off)),
            ("albedo", g => new FragMat6(skin, (1, 1, 1), Roughness: 0.9, F0: 0.0, Sss: SssMode.Off, EnvIntensity: 0.0)),
        };
        foreach (var (tag, mat) in variants)
        {
            var layers = new List<(RenderMesh, Func<string, FragMat6>)> { (body, mat) };
            var img = Renderer6.Render(layers, frame, spec.Detail, 0, 520, 640, 1.9, target: target);
            string file = Path.Combine(outDir, $"foot-{tag}.png");
            img.SavePng(file);
            Console.WriteLine($"  wrote {file}");
        }
        Console.WriteLine("diag9 done");
    }
}
