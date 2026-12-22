using MhSpike;

// Spike driver: load MakeHuman CC0 base mesh + macro targets with our own
// parsers, drive one male and one female from the target system, and render
// head close-ups (front / three-quarter / profile) in clay and skin material.

string spikeDir = AppContext.BaseDirectory;
string FindUp(string marker)
{
    var dir = new DirectoryInfo(spikeDir);
    while (dir is not null && !File.Exists(Path.Combine(dir.FullName, marker))) dir = dir.Parent;
    return dir?.FullName ?? throw new FileNotFoundException(marker);
}
string root = FindUp("Spike.csproj");
string repoRoot = FindUp(Path.Combine("assets", "makehuman", "mesh", "base.obj"));
if (args.Length > 0 && args[0] == "round2")
{
    Round2.Run(root, Path.Combine(repoRoot, "assets", "makehuman"));
    return;
}
if (args.Length > 0 && args[0] == "round3")
{
    Round3.Run(root, Path.Combine(repoRoot, "assets", "makehuman"));
    return;
}
if (args.Length > 0 && args[0] == "round4")
{
    Round4.Run(root, Path.Combine(repoRoot, "assets", "makehuman"));
    return;
}
if (args.Length > 0 && args[0] == "round5")
{
    Round5.Run(root, Path.Combine(repoRoot, "assets", "makehuman"));
    return;
}
string assets = Path.Combine(repoRoot, "assets", "makehuman");
string outDir = Path.Combine(root, "renders");
Directory.CreateDirectory(outDir);

var mesh = MhMesh.LoadObj(Path.Combine(assets, "mesh", "base.obj"));
Console.WriteLine($"base.obj: {mesh.VertexCount} vertices, {mesh.QuadCount} quads");
var groupCounts = mesh.QuadGroups.GroupBy(g => g).OrderByDescending(g => g.Count());
foreach (var g in groupCounts.Take(8)) Console.WriteLine($"  group {g.Key}: {g.Count()} quads");

var maleYoung = MhMesh.LoadTarget(Path.Combine(assets, "targets", "macrodetails", "caucasian-male-young.target"));
var femaleYoung = MhMesh.LoadTarget(Path.Combine(assets, "targets", "macrodetails", "caucasian-female-young.target"));
var maleAvg = MhMesh.LoadTarget(Path.Combine(assets, "targets", "macrodetails", "universal-male-young-averagemuscle-averageweight.target"));
var femaleAvg = MhMesh.LoadTarget(Path.Combine(assets, "targets", "macrodetails", "universal-female-young-averagemuscle-averageweight.target"));
Console.WriteLine($"targets: caucasian-male-young {maleYoung.Count} offsets, caucasian-female-young {femaleYoung.Count} offsets, " +
                  $"universal averages {maleAvg.Count}/{femaleAvg.Count} offsets (empty = average muscle/weight is the base itself)");

// Head framing from body vertices above the neck (MakeHuman units: decimetres, +Y up).
(double X, double Y, double Z) HeadCentre(float[] pos)
{
    double sx = 0, sy = 0, sz = 0; int n = 0;
    var bodyVerts = new HashSet<int>();
    for (int q = 0; q < mesh.QuadCount; q++)
        if (mesh.QuadGroups[q] == "body")
            for (int k = 0; k < 4; k++) bodyVerts.Add(mesh.QuadIndices[q * 4 + k]);
    foreach (int v in bodyVerts)
    {
        double y = pos[v * 3 + 1];
        if (y > 6.55) { sx += pos[v * 3]; sy += y; sz += pos[v * 3 + 2]; n++; }
    }
    return (sx / n, sy / n, sz / n);
}

bool Keep(string g) =>
    g == "body" || g == "helper-l-eye" || g == "helper-r-eye" ||
    g == "helper-upper-teeth" || g == "helper-lower-teeth" || g == "helper-tongue" ||
    g.Contains("eyelashes");

var characters = new (string Name, float[] Pos, bool Female)[]
{
    ("base", mesh.Positions, false),
    ("male", mesh.ApplyTargets((maleYoung, 1.0), (maleAvg, 1.0)), false),
    ("female", mesh.ApplyTargets((femaleYoung, 1.0), (femaleAvg, 1.0)), true),
};
var views = new (string Name, double Az)[] { ("front", 0), ("three-quarter", 35), ("profile", 90) };

foreach (var (name, pos, female) in characters)
{
    var centre = HeadCentre(pos);
    Console.WriteLine($"{name}: head centre {centre}");
    foreach (var (viewName, az) in views)
    foreach (var clay in new[] { true, false })
    {
        var img = SpikeRenderer.Render(mesh, pos, Keep,
            g => SpikeRenderer.MaterialFor(g, clay, female),
            centre, frameHeight: 2.9, az, width: 480, height: 600);
        string file = Path.Combine(outDir, $"{name}-{viewName}-{(clay ? "clay" : "skin")}.png");
        img.SavePng(file);
        Console.WriteLine($"  wrote {file}");
    }
}
Console.WriteLine("done");
