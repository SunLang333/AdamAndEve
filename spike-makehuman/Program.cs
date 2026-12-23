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
if (args.Length > 0 && args[0] == "diag6")
{
    var m = MhMesh.LoadObj(Path.Combine(repoRoot, "assets", "makehuman", "mesh", "base.obj"));
    var pp = OurParams.BuildPositions(m, OurParams.Eve());
    var ff = HeadFrame.Compute(m, pp);
    Console.WriteLine($"frame EyeL {ff.EyeL} EyeR {ff.EyeR} EyeY {ff.EyeY:F3} Mouth {ff.Mouth}");
    var body = EyeFit.GroupVerts(m, "body");
    foreach (var grp in new[] { "helper-l-eye", "helper-r-eye" })
    {
        var hv = EyeFit.GroupVerts(m, grp);
        var c = EyeFit.Centroid(pp, hv);
        double rMean = hv.Average(v => Math.Sqrt((pp[v*3]-c.X)*(pp[v*3]-c.X) + (pp[v*3+1]-c.Y)*(pp[v*3+1]-c.Y) + (pp[v*3+2]-c.Z)*(pp[v*3+2]-c.Z)));
        Console.WriteLine($"{grp}: centre {c}, mean radius {rMean * 100:F1} mm");
        // lid-margin verts: body verts hugging the helper ball, front hemisphere
        var marg = body.Where(v =>
        {
            double d = Math.Sqrt((pp[v*3]-c.X)*(pp[v*3]-c.X) + (pp[v*3+1]-c.Y)*(pp[v*3+1]-c.Y) + (pp[v*3+2]-c.Z)*(pp[v*3+2]-c.Z));
            return Math.Abs(d - rMean) < 0.015 && pp[v * 3 + 2] > c.Z + 0.02;
        }).ToList();
        if (marg.Count > 0)
        {
            double x0 = marg.Min(v => pp[v * 3]), x1 = marg.Max(v => pp[v * 3]);
            double y0 = marg.Min(v => pp[v * 3 + 1]), y1 = marg.Max(v => pp[v * 3 + 1]);
            double z1 = marg.Max(v => pp[v * 3 + 2]);
            Console.WriteLine($"  margin verts {marg.Count}: fissure {(x1 - x0) * 100:F1} x {(y1 - y0) * 100:F1} mm, front z {z1:F3} (centre z {c.Z:F3}, apex of helper {c.Z + rMean:F3})");
        }
    }
    // colour-classified iris size on the proxy
    var pr = MhMesh.LoadObj(Path.Combine(repoRoot, "assets", "makehuman", "eyes", "low-poly", "low-poly.obj"));
    var tex = PngTexture.Load(Path.Combine(repoRoot, "assets", "makehuman", "eyes", "materials", "green_eye.png"));
    foreach (bool plus in new[] { true, false })
    {
        var side = Enumerable.Range(0, pr.VertexCount).Where(v => (pr.Positions[v * 3] > 0) == plus).ToList();
        var cc = EyeFit.Centroid(pr.Positions, side);
        var iris = side.Where(v =>
        {
            var t = tex.SampleRaw(pr.Uvs[v * 2], pr.Uvs[v * 2 + 1]);
            double mx = Math.Max(t.R, Math.Max(t.G, t.B)), mn = Math.Min(t.R, Math.Min(t.G, t.B));
            return mx > 0.05 && (mx - mn) / mx > 0.30;
        }).ToList();
        var ic = EyeFit.Centroid(pr.Positions, iris);
        var n = (X: ic.X - cc.X, Y: ic.Y - cc.Y, Z: ic.Z - cc.Z);
        double nl = Math.Sqrt(n.X * n.X + n.Y * n.Y + n.Z * n.Z); n = (n.X / nl, n.Y / nl, n.Z / nl);
        double rad = iris.Average(v =>
        {
            double dx = pr.Positions[v * 3] - cc.X, dy = pr.Positions[v * 3 + 1] - cc.Y, dz = pr.Positions[v * 3 + 2] - cc.Z;
            double ax = dx * n.X + dy * n.Y + dz * n.Z;
            return Math.Sqrt(Math.Max(0, dx * dx + dy * dy + dz * dz - ax * ax));
        });
        Console.WriteLine($"proxy {(plus ? "L" : "R")}: iris verts {iris.Count}/{side.Count}, iris centre {ic}, iris radius {rad * 100:F1} mm (proxy units), ball centre {cc}");
    }
    return;
}
if (args.Length > 0 && args[0] == "dbg6")
{
    Debug6.Run(root, Path.Combine(repoRoot, "assets", "makehuman"));
    return;
}
if (args.Length > 0 && args[0] == "diag7d")
{
    Diag7d.Run(root, Path.Combine(repoRoot, "assets", "makehuman"));
    return;
}
if (args.Length > 0 && args[0] == "diag7c")
{
    Diag7c.Run(root, Path.Combine(repoRoot, "assets", "makehuman"));
    return;
}
if (args.Length > 0 && args[0] == "diag7b")
{
    Diag7b.Run(root, Path.Combine(repoRoot, "assets", "makehuman"));
    return;
}
if (args.Length > 0 && args[0] == "diag7m")
{
    Diag7m.Run(root, Path.Combine(repoRoot, "assets", "makehuman"));
    return;
}
if (args.Length > 0 && args[0] == "diag7l")
{
    Diag7l.Run(root, Path.Combine(repoRoot, "assets", "makehuman"));
    return;
}
if (args.Length > 0 && args[0] == "diag7k")
{
    Diag7k.Run(root, Path.Combine(repoRoot, "assets", "makehuman"));
    return;
}
if (args.Length > 0 && args[0] == "diag7j")
{
    Diag7j.Run(root, Path.Combine(repoRoot, "assets", "makehuman"));
    return;
}
if (args.Length > 0 && args[0] == "diag7i")
{
    Diag7i.Run(root, Path.Combine(repoRoot, "assets", "makehuman"));
    return;
}
if (args.Length > 0 && args[0] == "diag7h")
{
    Diag7h.Run(root, Path.Combine(repoRoot, "assets", "makehuman"));
    return;
}
if (args.Length > 0 && args[0] == "diag7g")
{
    Diag7g.Run(root, Path.Combine(repoRoot, "assets", "makehuman"));
    return;
}
if (args.Length > 0 && args[0] == "diag7f")
{
    Diag7f.Run(root, Path.Combine(repoRoot, "assets", "makehuman"));
    return;
}
if (args.Length > 0 && args[0] == "diag7e")
{
    Diag7e.Run(root, Path.Combine(repoRoot, "assets", "makehuman"));
    return;
}
if (args.Length > 0 && args[0] == "diag8d")
{
    Diag8d.Run(root, Path.Combine(repoRoot, "assets", "makehuman"));
    return;
}
if (args.Length > 0 && args[0] == "round9")
{
    Round9.Run(root, Path.Combine(repoRoot, "assets", "makehuman"));
    return;
}
if (args.Length > 0 && args[0] == "diag9e")
{
    Diag9e.Run(root, Path.Combine(repoRoot, "assets", "makehuman"));
    return;
}
if (args.Length > 0 && args[0] == "diag9d")
{
    Diag9d.Run(root, Path.Combine(repoRoot, "assets", "makehuman"));
    return;
}
if (args.Length > 0 && args[0] == "diag9b")
{
    Diag9b.Run(root, Path.Combine(repoRoot, "assets", "makehuman"));
    return;
}
if (args.Length > 0 && args[0] == "diag9")
{
    Diag9.Run(root, Path.Combine(repoRoot, "assets", "makehuman"));
    return;
}
if (args.Length > 0 && args[0] == "portrait")
{
    Portrait.Run(root, Path.Combine(repoRoot, "assets", "makehuman"));
    return;
}
if (args.Length > 0 && args[0] == "round8")
{
    Round8.Run(root, Path.Combine(repoRoot, "assets", "makehuman"));
    return;
}
if (args.Length > 0 && args[0] == "diag8c")
{
    Diag8c.Run(root, Path.Combine(repoRoot, "assets", "makehuman"));
    return;
}
if (args.Length > 0 && args[0] == "diag8b")
{
    Diag8b.Run(root, Path.Combine(repoRoot, "assets", "makehuman"));
    return;
}
if (args.Length > 0 && args[0] == "diag8")
{
    Diag8.Run(root, Path.Combine(repoRoot, "assets", "makehuman"));
    return;
}
if (args.Length > 0 && args[0] == "round7")
{
    Round7.Run(root, Path.Combine(repoRoot, "assets", "makehuman"));
    return;
}
if (args.Length > 0 && args[0] == "diag7")
{
    Diag7.Run(root, Path.Combine(repoRoot, "assets", "makehuman"));
    return;
}
if (args.Length > 0 && args[0] == "round6")
{
    Round6.Run(root, Path.Combine(repoRoot, "assets", "makehuman"));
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

var mesh = MhMesh.LoadObj(Path.Combine(repoRoot, "assets", "makehuman", "mesh", "base.obj"));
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
