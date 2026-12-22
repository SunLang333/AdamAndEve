using System.Diagnostics;

namespace MhSpike;

/// <summary>
/// Round-8 driver: soft tissue + cloth, the two things the
/// r/TopologyAI "Jiggle: On" showcase has and we did not.
///   Target 1 (SoftTissue.cs): chest/abdomen surface patch on
///   damped anchor springs + PBD distance constraints + row-volume
///   preservation. Acceptance: (a) neutral regression — sim on, no
///   excitation, deviation must stay ~0; (b) a rigid strap cinching
///   the abdomen — press-in, bulge above/below from the volume
///   redistribution, recovery on release; (c) jiggle tiers — a step
///   drop with soft / mid / stiff spring tiers, each rendered at
///   its own measured peak, with peak overshoot and settle times.
///   Target 2 (ClothSim.cs): an A-line skirt on a turntable move.
///   Acceptance: settle, mid-turn lag, post-stop overshoot flare,
///   settled — with SDF penetration diagnostics per frame.
/// Per-step wall times are measured for both sims (Stopwatch over
/// the Step calls only) and printed for the crowd-budget arithmetic
/// in the notes. Eve only, bald, round-6/7 skin material in Wrap4
/// mode (no detail layer — the subject is the torso, not the face).
/// Run with argument "round8".
/// </summary>
public static class Round8
{
    private const double Dt = 1.0 / 120.0;

    public static void Run(string root, string assets)
    {
        TargetLib.Root = assets;
        string outDir = Path.Combine(root, "renders8");
        Directory.CreateDirectory(outDir);
        string derivDir = Path.Combine(outDir, "derived");
        Directory.CreateDirectory(derivDir);

        var mesh = MhMesh.LoadObj(Path.Combine(assets, "mesh", "base.obj"));
        var skinF = PngTexture.Load(Path.Combine(assets, "skins", "textures", "young_lightskinned_female_diffuse.png"));
        var normalF = DerivedTextures.NormalFromDiffuse(skinF, Path.Combine(derivDir, "young_lightskinned_female_normal_derived.png"));
        var roughF = SkinMaps.RoughnessFromDiffuse(skinF, Path.Combine(derivDir, "young_lightskinned_female_roughness_derived.png"));
        var eve = OurParams.Eve();
        var pos = OurParams.BuildPositions(mesh, eve);
        var frame = HeadFrame.Compute(mesh, pos);

        Console.WriteLine("== SDFs ==");
        var torsoSdf = BodySdf.Build(mesh, pos, (-2.7, 0.1, -2.0), (2.7, 4.5, 2.5), 0.07, 0.42, (0, 2.0, 0.35), "torso");
        var clothSdf = BodySdf.Build(mesh, pos, (-3.0, -3.8, -2.2), (3.0, 1.3, 2.6), 0.08, 0.45, (0, -0.3, 0.35), "hips-legs");

        Console.WriteLine("== soft tissue ==");
        var tissue = SoftTissue.Build(mesh, pos, torsoSdf);
        Console.WriteLine("  " + tissue.Report);
        Console.WriteLine("== cloth ==");
        var cloth = ClothSim.Build(mesh, pos, clothSdf);
        Console.WriteLine("  " + cloth.Report);

        bool Keep(string g) => g == "body";
        var baseMesh = RenderMesh.FromMh(mesh, Keep);

        FragMat6 Mat(string g) => g switch
        {
            "strap" => new FragMat6(null, (0.045, 0.045, 0.055), Roughness: 0.55, F0: 0.04, DoubleSided: true),
            "cloth" => new FragMat6(null, (0.42, 0.07, 0.10), Roughness: 0.88, F0: 0.02, DoubleSided: true, EnvIntensity: 0.8),
            _ => new FragMat6(skinF, (1, 1, 1), Roughness: 0.42, F0: 0.028,
                    Wrap: 0.38, Sss: SssMode.Wrap4,
                    NormalTex: normalF, NormalStrength: 0.4, RoughnessTex: roughF),
        };

        void Render(string tag, float[] posed, RenderMesh? extra, string extraGroup,
            int w, int h, double frameHeight, double az, (double X, double Y, double Z) target)
        {
            var layers = new List<(RenderMesh, Func<string, FragMat6>)> { (baseMesh.WithPositions(posed), Mat) };
            if (extra is not null) layers.Add((extra, Mat));
            var img = Renderer6.Render(layers, frame, eve.Detail, az, w, h, frameHeight, target: target);
            string file = Path.Combine(outDir, $"{tag}.png");
            img.SavePng(file);
            Console.WriteLine($"  wrote {file}");
        }

        // anchors for the tissue at a given whole-body drop offset
        double[] AnchorsAt(double dropY)
        {
            var a = new double[tissue.Count * 3];
            for (int i = 0; i < tissue.Count; i++)
            {
                a[i * 3] = tissue.Rest[i * 3];
                a[i * 3 + 1] = tissue.Rest[i * 3 + 1] + dropY;
                a[i * 3 + 2] = tissue.Rest[i * 3 + 2];
            }
            return a;
        }
        float[] PosedBody(double dropY)
        {
            var p = (float[])pos.Clone();
            for (int v = 0; v < mesh.VertexCount; v++) p[v * 3 + 1] += (float)dropY;
            return p;
        }

        var torsoTarget = (0.0, 2.0, 0.35);
        long tissueTicks = 0; int tissueSteps = 0;
        void TissueStep(double[] a, double[] aPrev, double k, double c)
        {
            var sw = Stopwatch.StartNew();
            tissue.Step(Dt, a, aPrev, k, c, 3);
            sw.Stop(); tissueTicks += sw.ElapsedTicks; tissueSteps++;
        }

        // ---------- neutral regression ----------
        Console.WriteLine("== neutral regression (sim on, no excitation) ==");
        {
            tissue.Reset(); tissue.StrapDepth = 0; tissue.LocalOffsetY = 0;
            var a = AnchorsAt(0);
            for (int s = 0; s < 120; s++) TissueStep(a, a, 310, 5.6);
            double dev = tissue.MaxDeviation(a);
            Console.WriteLine($"  max deviation after 1.0 s idle: {dev:F4} dm");
            var p = PosedBody(0); tissue.WriteInto(p, a);
            Render("neutral-torso", p, null, "", 600, 720, 5.6, 0, torsoTarget);
        }

        // ---------- strap sequence ----------
        Console.WriteLine("== strap sequence ==");
        var strapQuads = StrapQuads(mesh, pos);
        Console.WriteLine($"  strap patch: {strapQuads.Length} body quads");
        {
            tissue.Reset();
            double DepthAt(double t)
            {
                if (t < 0.5) return 0;
                if (t < 1.5) return 0.30 * Quintic((t - 0.5) / 1.0);
                if (t < 2.3) return 0.30;
                if (t < 3.0) return 0.30 * (1 - Quintic((t - 2.3) / 0.7));
                return 0;
            }
            var a = AnchorsAt(0);
            var frames = new (double T, string Tag)[] { (0.45, "strap-before"), (1.0, "strap-mid"), (1.55, "strap-deep"), (3.7, "strap-after") };
            int fi = 0;
            for (double t = 0; t <= 3.8; t += Dt)
            {
                tissue.StrapDepth = DepthAt(t);
                TissueStep(a, a, 267, 4.6);
                while (fi < frames.Length && t >= frames[fi].T - 1e-9)
                {
                    var p = PosedBody(0); tissue.WriteInto(p, a);
                    Render(frames[fi].Tag, p, BuildStrapMesh(strapQuads, mesh, p, pos), "strap", 600, 720, 5.6, 18, torsoTarget);
                    fi++;
                }
            }
            Console.WriteLine($"  strap run done; tissue step avg {MsPerStep(tissueTicks, tissueSteps):F3} ms/step so far");
        }

        // ---------- jiggle tiers ----------
        Console.WriteLine("== jiggle tiers (step drop) ==");
        var tiers = new (string Tag, double Freq, double Zeta)[]
        {
            ("soft", 1.9, 0.05), ("mid", 2.8, 0.16), ("stiff", 4.6, 0.40),
        };
        foreach (var (tag, freq, zeta) in tiers)
        {
            double k = Sq(2 * Math.PI * freq), c = 2 * zeta * Math.Sqrt(k);
            tissue.Reset(); tissue.StrapDepth = 0;
            double DropAt(double t) => t < 0.30 ? 0 : -0.34 * Quintic(Math.Min(1, (t - 0.30) / 0.09));
            double prevDrop = 0;
            double peakChest = 0, peakBelly = 0, peakT = 0, settleT = -1;
            float[]? peakPose = null;
            for (double t = 0; t <= 1.9; t += Dt)
            {
                double d = DropAt(t);
                var a = AnchorsAt(d); var aPrev = AnchorsAt(prevDrop);
                tissue.LocalOffsetY = d;
                TissueStep(a, aPrev, k, c);
                prevDrop = d;
                if (t > 0.40)
                {
                    double dc = tissue.DeviationNear(SoftTissue.ChestCentreY, a);
                    double db = tissue.DeviationNear(SoftTissue.BellyCentreY, a);
                    if (dc > peakChest)
                    {
                        peakChest = dc; peakT = t;
                        // Snapshot the pose at THIS tier's own peak —
                        // a common render instant hides the tier
                        // difference (all tiers pass similar shapes
                        // at similar phases; their peaks do not).
                        var pp = PosedBody(d); tissue.WriteInto(pp, a);
                        peakPose = pp;
                    }
                    peakBelly = Math.Max(peakBelly, db);
                    if (settleT < 0 && peakChest > 0.02 && dc < 0.10 * peakChest && t > peakT + 0.1) settleT = t;
                }
            }
            if (peakPose is not null)
                Render($"jiggle-{tag}", peakPose, null, "", 600, 720, 5.6, 6, torsoTarget);
            Console.WriteLine($"  tier {tag}: k {k:F0} c {c:F2} | peak chest dev {peakChest:F3} dm @ {peakT:F2}s, peak belly {peakBelly:F3} dm, settle {(settleT < 0 ? ">1.9s" : settleT.ToString("F2") + "s")}");
        }
        Console.WriteLine($"  tissue step avg overall: {MsPerStep(tissueTicks, tissueSteps):F3} ms/step ({tissueSteps} steps, dt 1/120, 3 iterations)");

        // ---------- skirt sequence ----------
        Console.WriteLine("== skirt sequence (turntable) ==");
        long clothTicks = 0; int clothSteps = 0;
        void ClothStep()
        {
            var sw = Stopwatch.StartNew();
            cloth.Step(Dt, 10);
            sw.Stop(); clothTicks += sw.ElapsedTicks; clothSteps++;
        }
        float[] PosedTurntable()
        {
            var p = (float[])pos.Clone();
            double cth = Math.Cos(cloth.Theta), sth = Math.Sin(cloth.Theta);
            for (int v = 0; v < mesh.VertexCount; v++)
            {
                double x = pos[v * 3], y = pos[v * 3 + 1], z = pos[v * 3 + 2] - ClothSim.AxisZ;
                p[v * 3] = (float)(cth * x + sth * z + cloth.SwayX);
                p[v * 3 + 1] = (float)y;
                p[v * 3 + 2] = (float)(-sth * x + cth * z + ClothSim.AxisZ);
            }
            return p;
        }
        var skirtTarget = (0.0, -1.0, 0.3);
        cloth.Reset();
        for (double t = 0; t < 0.9; t += Dt) ClothStep();
        Console.WriteLine($"  settled: minSdf {cloth.MinSdf():F3} dm (pinned ring {cloth.MinSdfPinned():F3})");
        Render("skirt-settled", PosedTurntable(), cloth.ToRenderMesh(), "cloth", 600, 760, 7.4, 28, skirtTarget);
        double thetaMax = 55 * Math.PI / 180;
        for (double t = 0; t < 1.15; t += Dt)
        {
            double pr = t / 1.15;
            cloth.Theta = thetaMax * Quintic(pr);
            cloth.SwayX = 0.18 * Math.Sin(Math.PI * pr);
            ClothStep();
            if (Math.Abs(t - 0.63) < Dt / 2)
                Render("skirt-midturn", PosedTurntable(), cloth.ToRenderMesh(), "cloth", 600, 760, 7.4, 28, skirtTarget);
        }
        Console.WriteLine($"  mid/end turn: minSdf {cloth.MinSdf():F3} dm (pinned ring {cloth.MinSdfPinned():F3})");
        for (double t = 0; t < 0.25; t += Dt) { cloth.SwayX = 0; ClothStep(); }
        Render("skirt-overshoot", PosedTurntable(), cloth.ToRenderMesh(), "cloth", 600, 760, 7.4, 28, skirtTarget);
        for (double t = 0; t < 1.15; t += Dt) ClothStep();
        Render("skirt-final", PosedTurntable(), cloth.ToRenderMesh(), "cloth", 600, 760, 7.4, 28, skirtTarget);
        Console.WriteLine($"  final: minSdf {cloth.MinSdf():F3} dm (pinned ring {cloth.MinSdfPinned():F3})");
        Console.WriteLine($"  cloth step avg: {MsPerStep(clothTicks, clothSteps):F3} ms/step ({clothSteps} steps, dt 1/120, 10 iterations)");
        Console.WriteLine("round8 done");
    }

    private static double MsPerStep(long ticks, int steps) =>
        steps == 0 ? 0 : (double)ticks / Stopwatch.Frequency * 1000.0 / steps;

    private static double Sq(double x) => x * x;

    private static double Quintic(double t)
    {
        t = Math.Clamp(t, 0, 1);
        return t * t * t * (t * (t * 6 - 15) + 10);
    }

    /// <summary>Body-quad indices forming the strap patch: quads
    /// whose four rest heights all fall inside the strap's visual
    /// band. The strap renders FROM the posed body itself (below),
    /// so it is the surface and cannot be pierced by it. Round 8's
    /// first cut built the strap from a measured radius table
    /// (13 heights × 48 angle bins); bin quantisation left the band
    /// inside the real surface in patches and skin poked through in
    /// islands — that table is deleted, not patched.</summary>
    private static int[] StrapQuads(MhMesh mesh, float[] pos)
    {
        var list = new List<int>();
        for (int q = 0; q < mesh.QuadCount; q++)
        {
            if (mesh.QuadGroups[q] != "body") continue;
            bool ok = true;
            for (int k = 0; k < 4; k++)
            {
                double y = pos[mesh.QuadIndices[q * 4 + k] * 3 + 1];
                if (y < SoftTissue.StrapCentreY - 0.42 || y > SoftTissue.StrapCentreY + 0.42) { ok = false; break; }
            }
            if (ok) list.Add(q);
        }
        return list.ToArray();
    }

    /// <summary>Vertex normals of a posed position buffer, accumulated
    /// from body-quad face normals (double-precision twin of
    /// HeadFrame.VertexNormals). MH winding points them inward, so
    /// each torso vertex's normal is re-oriented against the radial
    /// direction from the body axis before use.</summary>
    private static double[] PosedVertexNormals(MhMesh mesh, float[] pos)
    {
        var n = new double[mesh.VertexCount * 3];
        void Accum(int a, int b, int c)
        {
            double ux = pos[b * 3] - pos[a * 3], uy = pos[b * 3 + 1] - pos[a * 3 + 1], uz = pos[b * 3 + 2] - pos[a * 3 + 2];
            double vx = pos[c * 3] - pos[a * 3], vy = pos[c * 3 + 1] - pos[a * 3 + 1], vz = pos[c * 3 + 2] - pos[a * 3 + 2];
            double nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx;
            n[a * 3] += nx; n[a * 3 + 1] += ny; n[a * 3 + 2] += nz;
            n[b * 3] += nx; n[b * 3 + 1] += ny; n[b * 3 + 2] += nz;
            n[c * 3] += nx; n[c * 3 + 1] += ny; n[c * 3 + 2] += nz;
        }
        for (int q = 0; q < mesh.QuadCount; q++)
        {
            if (mesh.QuadGroups[q] != "body") continue;
            int a = mesh.QuadIndices[q * 4], b = mesh.QuadIndices[q * 4 + 1], c = mesh.QuadIndices[q * 4 + 2], d = mesh.QuadIndices[q * 4 + 3];
            Accum(a, b, c); Accum(a, c, d);
        }
        for (int v = 0; v < mesh.VertexCount; v++)
        {
            double l = Math.Sqrt(n[v * 3] * n[v * 3] + n[v * 3 + 1] * n[v * 3 + 1] + n[v * 3 + 2] * n[v * 3 + 2]);
            if (l < 1e-9) continue;
            n[v * 3] /= l; n[v * 3 + 1] /= l; n[v * 3 + 2] /= l;
            double rx = pos[v * 3], rz = pos[v * 3 + 2] - 0.3;
            if (n[v * 3] * rx + n[v * 3 + 2] * rz < 0) { n[v * 3] = -n[v * 3]; n[v * 3 + 1] = -n[v * 3 + 1]; n[v * 3 + 2] = -n[v * 3 + 2]; }
        }
        return n;
    }

    /// <summary>The strap as a render mesh: the strap patch's own
    /// quads, taken from the posed (post-tissue) body positions and
    /// offset 0.02 dm along the posed vertex normals. Where the
    /// tissue is cinched, the strap follows it in; where flesh
    /// bulges over the edge, the bulge is body surface outside the
    /// patch and renders over the strap — the spill reads correctly
    /// because both meshes share the same deformed surface.</summary>
    private static RenderMesh BuildStrapMesh(int[] strapQuads, MhMesh mesh, float[] posed, float[] rest)
    {
        var vn = PosedVertexNormals(mesh, posed);
        var p = new float[mesh.VertexCount * 3];
        for (int v = 0; v < mesh.VertexCount; v++)
        {
            p[v * 3] = (float)(posed[v * 3] + vn[v * 3] * 0.02);
            // y locked to the rest height: the strap follows the
            // cinch radially (x/z from the posed surface) but its
            // rows stay level — tissue drift in y otherwise tears
            // the band's edge into teeth (seen in iteration 2).
            p[v * 3 + 1] = rest[v * 3 + 1];
            p[v * 3 + 2] = (float)(posed[v * 3 + 2] + vn[v * 3 + 2] * 0.02);
        }
        var quads = new List<int>(); var groups = new List<string>();
        foreach (int q in strapQuads)
        {
            for (int k = 0; k < 4; k++) quads.Add(mesh.QuadIndices[q * 4 + k]);
            groups.Add("strap");
        }
        var uv = new float[mesh.VertexCount * 2];
        Array.Copy(mesh.Uvs, uv, uv.Length);
        return new RenderMesh { Positions = p, Uvs = uv, Quads = quads.ToArray(), Groups = groups.ToArray() };
    }
}
