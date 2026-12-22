using System.Diagnostics;
using AdamAndEve.Core;
using AdamAndEve.Rendering;

namespace AdamAndEve.Cli;

/// <summary>
/// The command line for Adam and Eve: render a portrait, compose a
/// contact sheet, export a person for another tool, or ask what a
/// person is made of.
///
/// The F# core decides what someone looks like; nothing here second-
/// guesses it. This layer's whole job is to show the result fairly and
/// get it out of the building intact.
/// </summary>
internal static class Program
{
    private static readonly string[] RenderValues =
    {
        "size", "width", "height", "expression", "hide", "azimuth", "elevation",
        "fov", "supersampling", "background", "framing", "exposure",
    };

    private static readonly string[] RenderFlags =
    {
        "no-hair", "no-shadows", "double-sided", "linear-albedo", "clay",
    };

    private static int Main(string[] args)
    {
        try
        {
            if (args.Length == 0 || args[0] is "--help" or "-h" or "help")
            {
                Console.WriteLine(Help.Text);
                return args.Length == 0 ? 2 : 0;
            }
            var rest = args[1..];
            if (rest.Any(a => a is "--help" or "-h"))
            {
                Console.WriteLine(Help.For(args[0]));
                return 0;
            }
            return args[0].ToLowerInvariant() switch
            {
                "render" => Render(rest),
                "sheet" => Sheet(rest),
                "export" => Export(rest),
                "info" => Info(rest),
                "expressions" => ExpressionsCommand(),
                _ => throw new UsageException(
                    $"unknown command '{args[0]}'. Commands are render, sheet, export, info and expressions."),
            };
        }
        catch (UsageException error)
        {
            Console.Error.WriteLine($"adamandeve: {error.Message}");
            Console.Error.WriteLine("Run 'adamandeve --help' for usage.");
            return 2;
        }
        catch (Exception error) when (error is ArgumentException or IOException or InvalidOperationException)
        {
            Console.Error.WriteLine($"adamandeve: {error.Message}");
            return 1;
        }
    }

    // ------------------------------------------------------------------
    // render
    // ------------------------------------------------------------------

    private static int Render(string[] args)
    {
        var line = CommandLine.Parse(args,
            RenderValues.Concat(new[] { "person", "view", "out", "name" }),
            RenderFlags);
        var person = Casting.Parse(line.Get("person") ?? "adam");
        var view = Views.Parse(line.Get("view") ?? "front");
        var output = line.Require("out", "--out adam.png");

        var stopwatch = Stopwatch.StartNew();
        var model = person.Generate(line.Get("name"));
        WarnAboutWinding(model);
        var generated = stopwatch.ElapsedMilliseconds;

        var options = RenderSettings(line, view);
        var image = HeadRenderer.Render(model, options);
        image.SavePng(output);

        Console.WriteLine(
            $"{person.Title} ({person.Description}) - {Views.Name(view)}" +
            (options.Expressions.Count > 0
                ? ", " + string.Join(" + ", options.Expressions.Select(e => $"{e.Name} {e.Weight:0.##}"))
                : ""));
        Console.WriteLine(
            $"  {output}  {image.Width}x{image.Height}  " +
            $"(generated {generated:N0} ms, rendered {stopwatch.ElapsedMilliseconds - generated:N0} ms)");
        return 0;
    }

    // ------------------------------------------------------------------
    // sheet
    // ------------------------------------------------------------------

    private static int Sheet(string[] args)
    {
        var line = CommandLine.Parse(args,
            RenderValues.Concat(new[]
                { "out", "people", "seeds", "views", "columns", "tile-width", "title", "subtitle" }),
            RenderFlags.Concat(new[] { "light-paper", "no-title" }));
        var output = line.Require("out", "--out contact-sheet.png");

        List<Casting.Person> people;
        if (line.Get("people") is { } listed)
        {
            people = listed.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(Casting.Parse).ToList();
        }
        else
        {
            var seeds = (line.Get("seeds") ?? "1,7,42,123")
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            people = new List<Casting.Person> { Casting.Parse("adam"), Casting.Parse("eve") };
            people.AddRange(seeds.Select(seed => Casting.Parse("seed:" + seed)));
        }
        if (people.Count == 0) throw new UsageException("the sheet needs at least one person");

        var views = (line.Get("views") ?? "front,three-quarter")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(Views.Parse).ToArray();

        var stopwatch = Stopwatch.StartNew();
        Console.WriteLine($"Generating {people.Count} people...");
        var entries = new SheetEntry[people.Count];
        // Generation is a pure function of the parameters, so people can
        // be built at the same time. Each one paints its own textures and
        // that is most of the wait.
        Parallel.For(0, people.Count, i =>
        {
            entries[i] = new SheetEntry(people[i].Title, people[i].Description, people[i].Generate());
        });
        WarnAboutWinding(entries[0].Model);
        Console.WriteLine($"Rendering {people.Count * views.Length} portraits...");

        var sheet = ContactSheet.Compose(entries, new ContactSheetOptions
        {
            Views = views,
            Columns = line.GetInt("columns", 2),
            TileWidth = line.GetInt("tile-width", line.GetInt("size", 340)),
            TileHeight = line.GetIntOrNull("height"),
            Title = line.Has("no-title") ? "" : line.Get("title") ?? "Adam and Eve",
            Subtitle = line.Get("subtitle") ??
                       $"{people.Count} people, {string.Join(" and ", views.Select(Views.Name))}, " +
                       "one camera for everybody",
            Render = RenderSettings(line, views[0]),
            DarkPaper = !line.Has("light-paper"),
        }, progress: Console.WriteLine);

        sheet.SavePng(output);
        Console.WriteLine(
            $"  {output}  {sheet.Width}x{sheet.Height}  ({stopwatch.Elapsed.TotalSeconds:0.0} s)");
        return 0;
    }

    // ------------------------------------------------------------------
    // export
    // ------------------------------------------------------------------

    private static int Export(string[] args)
    {
        var line = CommandLine.Parse(args,
            new[] { "person", "out", "name", "expression" },
            new[] { "no-blendshapes", "deltas-json" });
        var person = Casting.Parse(line.Get("person") ?? "adam");
        var directory = line.Require("out", "--out exports/adam/");

        var stopwatch = Stopwatch.StartNew();
        var model = person.Generate(line.Get("name"));
        WarnAboutWinding(model);
        var written = ObjExporter.Export(model, directory, new ExportOptions
        {
            BlendShapeTargets = !line.Has("no-blendshapes"),
            BlendShapeDeltasJson = line.Has("deltas-json"),
            Expressions = ExpressionsFrom(line),
        });

        Console.WriteLine($"{person.Title} ({person.Description}) -> {directory}");
        foreach (var path in written.OrderBy(p => p, StringComparer.Ordinal))
        {
            var relative = Path.GetRelativePath(Path.GetFullPath(directory), Path.GetFullPath(path));
            Console.WriteLine($"  {relative,-34} {new FileInfo(path).Length / 1024.0,9:N0} KB");
        }
        Console.WriteLine($"  ({stopwatch.Elapsed.TotalSeconds:0.0} s)");
        return 0;
    }

    // ------------------------------------------------------------------
    // info
    // ------------------------------------------------------------------

    private static int Info(string[] args)
    {
        var line = CommandLine.Parse(args, new[] { "person", "name" }, new[] { "parameters" });
        var person = Casting.Parse(line.Get("person") ?? "adam");
        var model = person.Generate(line.Get("name"));
        WarnAboutWinding(model);

        Console.WriteLine($"{person.Title} - {person.Description}");
        Console.WriteLine();
        Console.WriteLine($"  {"mesh",-18} {"vertices",10} {"triangles",11}  {"texture",-10} blend shapes");
        foreach (var mesh in model.Meshes)
            Console.WriteLine(
                $"  {mesh.Name,-18} {mesh.Positions.Length / 3,10:N0} {mesh.Indices.Length / 3,11:N0}  " +
                $"{(mesh.TextureName.Length > 0 ? mesh.TextureName : "-"),-10} " +
                string.Join(", ", mesh.BlendShapes.Select(s => s.Name)));
        Console.WriteLine(
            $"  {"total",-18} {model.Meshes.Sum(m => m.Positions.Length / 3),10:N0} " +
            $"{model.Meshes.Sum(m => m.Indices.Length / 3),11:N0}");
        Console.WriteLine();
        foreach (var texture in model.Textures)
            Console.WriteLine($"  texture {texture.Name,-10} {texture.Width}x{texture.Height}");

        var positions = model.Meshes.SelectMany(m => m.Positions.Chunk(3)).ToArray();
        if (positions.Length > 0)
        {
            string Span(int axis) =>
                $"{positions.Min(p => p[axis]):0.000} to {positions.Max(p => p[axis]):0.000} m " +
                $"({(positions.Max(p => p[axis]) - positions.Min(p => p[axis])) * 1000:0} mm)";
            Console.WriteLine();
            Console.WriteLine($"  width  x  {Span(0)}");
            Console.WriteLine($"  height y  {Span(1)}");
            Console.WriteLine($"  depth  z  {Span(2)}   (+Z out of the face)");
        }

        var shapes = BlendShapes.AvailableNames(model);
        Console.WriteLine();
        Console.WriteLine("  expressions: " + (shapes.Length > 0 ? string.Join(", ", shapes) : "none"));
        if (line.Has("parameters"))
        {
            Console.WriteLine();
            Console.WriteLine(model.ParametersJson);
        }
        return 0;
    }

    private static int ExpressionsCommand()
    {
        Console.WriteLine("Expressions the core can produce:");
        foreach (var name in Expressions.names) Console.WriteLine($"  {name}");
        Console.WriteLine();
        Console.WriteLine("Use them with --expression smile, or --expression smile=0.6 for a");
        Console.WriteLine("partial weight. The flag repeats, so shapes can be combined.");
        return 0;
    }

    private static void WarnAboutWinding(HeadModel model)
    {
        if (ModelDiagnostics.WindingWarning(model) is { } warning)
            Console.Error.WriteLine(warning);
    }

    // ------------------------------------------------------------------
    // Shared settings
    // ------------------------------------------------------------------

    private static List<ExpressionWeight> ExpressionsFrom(CommandLine line)
    {
        var result = new List<ExpressionWeight>();
        foreach (var text in line.GetAll("expression"))
        foreach (var part in text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var equals = part.IndexOf('=');
            if (equals < 0)
            {
                result.Add(new ExpressionWeight(part));
                continue;
            }
            var name = part[..equals];
            if (!double.TryParse(part[(equals + 1)..],
                    System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var weight))
                throw new UsageException($"'{part}' isn't an expression weight; try {name}=0.6");
            result.Add(new ExpressionWeight(name, weight));
        }
        return result;
    }

    private static RenderOptions RenderSettings(CommandLine line, ViewKind view)
    {
        var width = line.GetInt("width", line.GetInt("size", 720));
        var hidden = new List<string>();
        if (line.Has("no-hair")) hidden.Add("hair");
        foreach (var text in line.GetAll("hide"))
            hidden.AddRange(text.Split(',',
                StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

        var backdrop = (line.Get("background") ?? "studio").ToLowerInvariant() switch
        {
            "studio" => Backdrop.Studio,
            "light" => Backdrop.Light,
            "dark" => Backdrop.Dark,
            "transparent" or "none" or "alpha" => Backdrop.Transparent,
            var other => throw new UsageException(
                $"unknown background '{other}' (use studio, light, dark or transparent)"),
        };
        var framing = (line.Get("framing") ?? "canonical").ToLowerInvariant() switch
        {
            "canonical" or "fixed" or "studio" => FramingMode.Canonical,
            "fit" or "auto" or "bounds" => FramingMode.FitBounds,
            var other => throw new UsageException($"unknown framing '{other}' (use canonical or fit)"),
        };

        return new RenderOptions
        {
            Width = width,
            Height = line.GetIntOrNull("height") ?? (int)Math.Round(width * 1.25),
            AzimuthDegrees = line.GetDoubleOrNull("azimuth") ?? Views.AzimuthDegrees(view),
            ElevationDegrees = line.GetDouble("elevation", 5.0),
            FieldOfViewDegrees = line.GetDouble("fov", 20.0),
            Supersampling = line.GetInt("supersampling", 2),
            Backdrop = backdrop,
            Framing = framing,
            Expressions = ExpressionsFrom(line),
            HiddenMeshPatterns = hidden,
            ForceDoubleSided = line.Has("double-sided"),
            Shadows = !line.Has("no-shadows"),
            Exposure = line.GetDouble("exposure", 1.0),
            AlbedoIsLinear = line.Has("linear-albedo"),
            Clay = line.Has("clay"),
        };
    }
}
