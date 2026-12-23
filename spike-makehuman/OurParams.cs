namespace MhSpike;

/// <summary>
/// OUR parameter layer — the mapping that turns AdamAndEve-style named
/// parameters (the same names the F# PersonParameters uses: EyeSize,
/// NoseWidth, LipFullness, CheekBones, Freckles, Stubble...) into a stack of
/// three layers:
///   1. MakeHuman macro targets (sex/age/ethnicity — CC0 data),
///   2. MakeHuman detail targets (the hundreds of per-feature .target files —
///      CC0 data, driven by *our* mapping table below),
///   3. OUR OWN procedural offsets (Gaussian bumps along vertex normals at
///      head-frame anchors, plus a noise asymmetry field) and OUR procedural
///      skin detail parameters — these exist in no MH file.
/// A character is therefore not an MH preset: it is our parameter vector,
/// only two of whose three layers happen to be stored as MH target data.
/// </summary>
public sealed class CharSpec
{
    public required string Name;
    public double Sex; // 0 = female macro, 1 = male macro, blended
    public Dictionary<string, double> Named = new();
    public DetailParams Detail = DetailParams.Off;
    public HairParams? Hair;
    public string Eye = "brown";
    public double Get(string key) => Named.TryGetValue(key, out var v) ? v : 0;
}

public static class TargetLib
{
    private static readonly Dictionary<string, Dictionary<int, (float X, float Y, float Z)>> Cache = new();
    public static string Root = "";

    public static Dictionary<int, (float X, float Y, float Z)> Get(string relPath)
    {
        if (!Cache.TryGetValue(relPath, out var t))
        {
            string file = Path.Combine(Root, "targets", relPath + ".target");
            t = File.Exists(file) ? MhMesh.LoadTarget(file) : new Dictionary<int, (float, float, float)>();
            if (t.Count == 0) Console.WriteLine($"  [warn] target missing/empty: {relPath}");
            Cache[relPath] = t;
        }
        return t;
    }
}

public static class OurParams
{
    // Named parameter -> symmetric detail-target stems (value > 0 uses -incr, < 0 uses -decr).
    private static readonly Dictionary<string, string[]> IncrDecr = new()
    {
        ["EyeSize"] = new[] { "eyes/l-eye-scale", "eyes/r-eye-scale" },
        ["EyeHeight"] = new[] { "eyes/l-eye-height2", "eyes/r-eye-height2" },
        ["EyeBag"] = new[] { "eyes/l-eye-bag", "eyes/r-eye-bag" },
        ["NoseWidth"] = new[] { "nose/nose-width2" },
        ["NoseLength"] = new[] { "nose/nose-scale-vert" },
        ["NoseProjection"] = new[] { "nose/nose-scale-depth" },
        ["MouthWidth"] = new[] { "mouth/mouth-scale-horiz" },
        ["LipFullness"] = new[] { "mouth/mouth-upperlip-volume", "mouth/mouth-lowerlip-volume" },
        ["CheekBones"] = new[] { "cheek/l-cheek-bones", "cheek/r-cheek-bones" },
        ["CheekVolume"] = new[] { "cheek/l-cheek-volume", "cheek/r-cheek-volume" },
        ["JawWidth"] = new[] { "chin/chin-width" },
        ["ChinProminent"] = new[] { "chin/chin-prominent" },
        ["ChinHeight"] = new[] { "chin/chin-height" },
        ["ForeheadVert"] = new[] { "forehead/forehead-scale-vert" },
        ["Temple"] = new[] { "forehead/forehead-temple" },
        ["HeadFat"] = new[] { "head/head-fat" },
        ["EarSize"] = new[] { "ears/l-ear-scale", "ears/r-ear-scale" },
        // Round 9: identity vocabulary (stems verified against the
        // shipped target files 2026-12-23).
        ["NoseHump"] = new[] { "nose/nose-hump" },
        ["NoseBaseWidth"] = new[] { "nose/nose-width3" },
        ["NoseVolume"] = new[] { "nose/nose-volume" },
        ["ChinCleft"] = new[] { "chin/chin-cleft" },
        ["ChinBones"] = new[] { "chin/chin-bones" },
        ["JawDrop"] = new[] { "chin/chin-jaw-drop" },
        ["CheekInner"] = new[] { "cheek/l-cheek-inner", "cheek/r-cheek-inner" },
        ["CupidBow"] = new[] { "mouth/mouth-cupidsbow" },
        ["Philtrum"] = new[] { "mouth/mouth-philtrum-volume" },
        ["ForeheadNubian"] = new[] { "forehead/forehead-nubian" },
    };

    public static float[] BuildPositions(MhMesh mesh, CharSpec spec)
    {
        var list = new List<(Dictionary<int, (float X, float Y, float Z)>, double)>
        {
            (TargetLib.Get("macrodetails/caucasian-female-young"), 1.0 - spec.Sex),
            (TargetLib.Get("macrodetails/caucasian-male-young"), spec.Sex),
        };
        foreach (var (key, stems) in IncrDecr)
        {
            double v = spec.Get(key);
            if (Math.Abs(v) < 0.01) continue;
            string suffix = v > 0 ? "-incr" : "-decr";
            foreach (string stem in stems) list.Add((TargetLib.Get(stem + suffix), Math.Abs(v)));
        }
        // Directional (up/down) parameters.
        AddDirectional(list, spec.Get("NosePoint"), "nose/nose-point-up", "nose/nose-point-down");
        AddDirectional(list, spec.Get("MouthCorners"), "mouth/mouth-angles-up", "mouth/mouth-angles-down");
        AddDirectional(list, spec.Get("BrowShift"), "eyebrows/eyebrows-trans-up", "eyebrows/eyebrows-trans-down");
        // Round 9 directional additions.
        AddDirectionalMulti(list, spec.Get("EyeDist"),
            new[] { "eyes/l-eye-trans-out", "eyes/r-eye-trans-out" },
            new[] { "eyes/l-eye-trans-in", "eyes/r-eye-trans-in" });
        AddDirectional(list, spec.Get("NoseCurve"), "nose/nose-curve-convex", "nose/nose-curve-concave");
        AddDirectional(list, spec.Get("ForeheadSlope"), "forehead/forehead-trans-backward", "forehead/forehead-trans-forward");
        // Head shape is categorical in MH: positive = round, negative = rectangular.
        double hs = spec.Get("HeadShape");
        if (hs > 0.01) list.Add((TargetLib.Get("head/head-round"), hs));
        else if (hs < -0.01) list.Add((TargetLib.Get("head/head-rectangular"), -hs));
        // Round 9 categorical head shapes (positive-only targets).
        double ho = spec.Get("HeadOval");
        if (ho > 0.01) list.Add((TargetLib.Get("head/head-oval"), ho));
        double hd = spec.Get("HeadDiamond");
        if (hd > 0.01) list.Add((TargetLib.Get("head/head-diamond"), hd));
        double ht = spec.Get("HeadTriangular");
        if (ht > 0.01) list.Add((TargetLib.Get("head/head-invertedtriangular"), ht));

        var pos = mesh.ApplyTargets(list.ToArray());
        ApplyOwnOffsets(mesh, pos, spec);
        return pos;
    }

    private static void AddDirectional(List<(Dictionary<int, (float X, float Y, float Z)>, double)> list,
        double v, string posPath, string negPath)
    {
        if (v > 0.01) list.Add((TargetLib.Get(posPath), v));
        else if (v < -0.01) list.Add((TargetLib.Get(negPath), -v));
    }

    private static void AddDirectionalMulti(List<(Dictionary<int, (float X, float Y, float Z)>, double)> list,
        double v, string[] posPaths, string[] negPaths)
    {
        if (v > 0.01) foreach (string p in posPaths) list.Add((TargetLib.Get(p), v));
        else if (v < -0.01) foreach (string p in negPaths) list.Add((TargetLib.Get(p), -v));
    }

    /// <summary>
    /// Layer 3 — our own geometry: Gaussian bumps along vertex normals at
    /// head-frame anchors, plus a low-frequency noise asymmetry field.
    /// Nothing here comes from a .target file.
    /// </summary>
    private static void ApplyOwnOffsets(MhMesh mesh, float[] pos, CharSpec spec)
    {
        double cheekApple = spec.Get("CheekApple"), brow = spec.Get("BrowRidgeOwn"),
               bridge = spec.Get("BridgeOwn"), chinF = spec.Get("ChinForward"), asym = spec.Get("Asymmetry");
        if (Math.Abs(cheekApple) < 0.01 && Math.Abs(brow) < 0.01 && Math.Abs(bridge) < 0.01 &&
            Math.Abs(chinF) < 0.01 && Math.Abs(asym) < 0.01) return;

        var frame = HeadFrame.Compute(mesh, pos);
        var normals = HeadFrame.VertexNormals(mesh, pos, bodyOnly: true);
        var bumps = new List<((double X, double Y, double Z) Anchor, double Sigma, double Amp)>();
        if (Math.Abs(cheekApple) > 0.01)
        {
            bumps.Add(((frame.Centre.X - 0.46, frame.EyeY - 0.27, frame.Centre.Z + 0.44), 0.20, cheekApple * 0.038));
            bumps.Add(((frame.Centre.X + 0.46, frame.EyeY - 0.27, frame.Centre.Z + 0.44), 0.20, cheekApple * 0.038));
        }
        if (Math.Abs(brow) > 0.01)
            bumps.Add(((frame.Centre.X, frame.EyeY + 0.24, frame.Centre.Z + 0.55), 0.24, brow * 0.030));
        if (Math.Abs(bridge) > 0.01)
            bumps.Add(((frame.Centre.X, frame.EyeY - 0.16, frame.NoseTip.Z - 0.12), 0.11, bridge * 0.026));
        if (Math.Abs(chinF) > 0.01)
            bumps.Add(((frame.Mouth.X, frame.Chin.Y + 0.06, frame.Chin.Z), 0.16, chinF * 0.032));

        var bodyVerts = new HashSet<int>();
        for (int q = 0; q < mesh.QuadCount; q++)
            if (mesh.QuadGroups[q] == "body")
                for (int k = 0; k < 4; k++) bodyVerts.Add(mesh.QuadIndices[q * 4 + k]);

        int seed = spec.Detail.Seed;
        foreach (int v in bodyVerts)
        {
            double x = pos[v * 3], y = pos[v * 3 + 1], z = pos[v * 3 + 2];
            double amp = 0;
            foreach (var (anchor, sigma, a) in bumps)
            {
                double dx = x - anchor.X, dy = y - anchor.Y, dz = z - anchor.Z;
                amp += a * Math.Exp(-(dx * dx + dy * dy + dz * dz) / (2 * sigma * sigma));
            }
            if (Math.Abs(asym) > 0.01 && y > frame.Chin.Y - 0.1)
                amp += asym * 0.011 * (Noise.Fbm3(x * 3.1, y * 3.1, z * 3.1, seed + 55) - 0.5) * 2;
            if (amp == 0) continue;
            pos[v * 3] += (float)(normals[v * 3] * amp);
            pos[v * 3 + 1] += (float)(normals[v * 3 + 1] * amp);
            pos[v * 3 + 2] += (float)(normals[v * 3 + 2] * amp);
        }
    }

    // ---------- Authored Adam / Eve equivalents ----------

    public static CharSpec Adam() => new()
    {
        Name = "adam-ours", Sex = 1.0, Eye = "brown",
        Named = new()
        {
            ["EyeSize"] = 0.10, ["NoseWidth"] = 0.15, ["NoseProjection"] = 0.20,
            ["CheekBones"] = 0.35, ["JawWidth"] = 0.30, ["ChinProminent"] = 0.25,
            ["BrowRidgeOwn"] = 0.50, ["CheekApple"] = 0.10, ["BridgeOwn"] = 0.20,
            ["Asymmetry"] = 0.7,
        },
        Detail = new DetailParams(0.7, 0.6, 0.12, 0.75, 0.2, 101),
        Hair = HairParams.ShortDark(101),
    };

    public static CharSpec Eve() => new()
    {
        Name = "eve-ours", Sex = 0.0, Eye = "green",
        Named = new()
        {
            ["EyeSize"] = 0.25, ["LipFullness"] = 0.45, ["CheekBones"] = 0.30,
            ["CheekApple"] = 0.55, ["MouthWidth"] = -0.10, ["NoseWidth"] = -0.20,
            ["BridgeOwn"] = 0.30, ["ChinProminent"] = -0.10, ["Asymmetry"] = 0.7,
        },
        Detail = new DetailParams(0.55, 0.55, 0.60, 0.0, 0.35, 202),
        Hair = HairParams.LongDark(202),
    };

    // ---------- Round 9: identity faces ----------
    // Rounds 2–8 Adam/Eve sat within ±0.35 of the MH average on almost
    // every axis and read as "the average face". These two are authored
    // as specific people, in opposite directions on the bone axes:
    //   Adam9 — rectangular head, wide bony jaw, strong brow ridge,
    //           longer humped nose, wide-set eyes, hollow bony cheeks,
    //           thin lips, prominent chin.
    //   Eve9  — oval head, high cheekbones with full apples, narrow
    //           jaw, small recessed chin, closer-set larger eyes,
    //           short narrow upturned nose, full lips, taller forehead.
    // Neither leans on the "beautified average" axes (symmetry is kept
    // imperfect via the own-noise asymmetry field in both).

    public static CharSpec Adam9() => new()
    {
        Name = "adam9-ours", Sex = 1.0, Eye = "brown",
        Named = new()
        {
            ["HeadShape"] = -0.55, ["JawWidth"] = 0.55, ["ChinBones"] = 0.40,
            ["ChinProminent"] = 0.35, ["ChinForward"] = 0.30, ["JawDrop"] = 0.15,
            ["BrowRidgeOwn"] = 0.70, ["BrowShift"] = -0.08,
            ["EyeSize"] = 0.25, ["EyeDist"] = 0.18, ["EyeBag"] = 0.05, ["EyeHeight"] = 0.30,
            ["NoseLength"] = 0.30, ["NoseProjection"] = 0.30, ["NoseWidth"] = 0.10,
            ["NoseHump"] = 0.22, ["BridgeOwn"] = 0.25, ["NoseVolume"] = 0.15,
            ["CheekBones"] = 0.50, ["CheekVolume"] = -0.25, ["CheekApple"] = 0.05,
            ["LipFullness"] = -0.30, ["MouthWidth"] = 0.10, ["MouthCorners"] = -0.10,
            ["ForeheadVert"] = -0.10, ["Temple"] = -0.20, ["EarSize"] = 0.10,
            ["Asymmetry"] = 0.8,
        },
        Detail = new DetailParams(0.7, 0.6, 0.12, 0.75, 0.2, 101),
        Hair = HairParams.ShortDark(101),
    };

    public static CharSpec Eve9() => new()
    {
        Name = "eve9-ours", Sex = 0.0, Eye = "green",
        Named = new()
        {
            ["HeadShape"] = 0.35, ["HeadOval"] = 0.40,
            ["CheekBones"] = 0.60, ["CheekApple"] = 0.65, ["CheekVolume"] = 0.10,
            ["JawWidth"] = -0.45, ["ChinHeight"] = -0.25, ["ChinProminent"] = -0.25,
            ["ChinForward"] = -0.10,
            ["EyeSize"] = 0.30, ["EyeDist"] = -0.12, ["EyeHeight"] = 0.15,
            ["NoseWidth"] = -0.30, ["NoseBaseWidth"] = -0.25, ["NosePoint"] = 0.35,
            ["NoseLength"] = -0.15, ["BridgeOwn"] = 0.15, ["NoseProjection"] = 0.05,
            ["LipFullness"] = 0.40, ["CupidBow"] = 0.30, ["MouthWidth"] = -0.05,
            ["MouthCorners"] = 0.08,
            ["ForeheadVert"] = 0.15, ["Temple"] = 0.10, ["BrowShift"] = 0.15,
            ["Asymmetry"] = 0.65,
        },
        Detail = new DetailParams(0.55, 0.55, 0.60, 0.0, 0.35, 202),
        Hair = HairParams.LongDark(202),
    };

    // ---------- Seed sampler ----------

    private static readonly string[] SampledKeys =
    {
        "EyeSize", "EyeHeight", "NoseWidth", "NoseLength", "NoseProjection", "NosePoint",
        "MouthWidth", "LipFullness", "MouthCorners", "CheekBones", "CheekVolume", "JawWidth",
        "ChinProminent", "ChinHeight", "ForeheadVert", "Temple", "HeadFat", "HeadShape",
        "EarSize", "BrowShift", "CheekApple", "BrowRidgeOwn", "BridgeOwn", "ChinForward",
    };

    public static CharSpec FromSeed(int seed)
    {
        var rng = new Noise.Rng(seed);
        double sex = rng.Unit() < 0.5 ? 0.0 : 1.0;
        var spec = new CharSpec { Name = $"seed{seed}", Sex = sex };
        foreach (string k in SampledKeys) spec.Named[k] = Math.Clamp(rng.Gauss(0.40), -0.9, 0.9);
        spec.Named["Asymmetry"] = rng.Range(0.3, 1.0);
        bool female = sex < 0.5;
        spec.Detail = new DetailParams(
            Pores: rng.Range(0.45, 0.9),
            Tone: rng.Range(0.35, 0.8),
            Freckles: female ? rng.Range(0.0, 0.9) : rng.Range(0.0, 0.35),
            Stubble: female ? 0.0 : rng.Range(0.15, 0.85),
            Warmth: rng.Range(-0.4, 0.6),
            Seed: seed * 7 + 1);
        double shade = rng.Range(0.8, 3.0); // hair colour variety: near-black to mid brown
        var col = (0.035 * shade, 0.022 * shade, 0.013 * shade);
        spec.Hair = female
            ? new HairParams(rng.Range(1.6, 2.4), 0.045, col, 0.0, seed)
            : new HairParams(rng.Range(0.15, 0.35), 0.035, col, 0.0, seed); // no bangs on short styles: the bangs strip on a near-bald cap renders as a torn zigzag band (seen in seed renders)
        spec.Eye = new[] { "brown", "brown", "green", "blue" }[(int)(rng.Unit() * 4) % 4];
        return spec;
    }
}
