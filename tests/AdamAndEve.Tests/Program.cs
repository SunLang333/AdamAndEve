using System.Diagnostics;
using System.Text.Json;
using AdamAndEve.Core;
using AdamAndEve.Rendering;

namespace AdamAndEve.Tests;

/// <summary>
/// The test suite, as a plain console program.
///
/// It covers three different kinds of wrong. The core can be wrong about
/// people (a seed that isn't reproducible, a head 300 mm wide, normals
/// pointing into the skull). The renderer can be wrong about pictures
/// (backwards culling, an upside-down texture, a PNG no reader accepts).
/// And the export can be wrong about files. Each section says which kind
/// it's hunting, and the renderer checks run on geometry with a known
/// answer so the two can't hide behind each other.
///
/// Usage: dotnet run --project tests/AdamAndEve.Tests -c Release
///        [--quick] [--seeds 200] [--skip-distribution]
/// </summary>
internal static class Program
{
    private static int Main(string[] args)
    {
        var seeds = 200;
        var distribution = true;
        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--quick": seeds = Math.Min(seeds, 24); break;
                case "--skip-distribution": distribution = false; break;
                case "--seeds" when i + 1 < args.Length: seeds = int.Parse(args[++i]); break;
                case "--help" or "-h":
                    Console.WriteLine(
                        "usage: AdamAndEve.Tests [--quick] [--seeds N] [--skip-distribution]");
                    return 0;
                default:
                    Console.Error.WriteLine($"unknown option {args[i]}");
                    return 2;
            }
        }

        var stopwatch = Stopwatch.StartNew();
        Console.WriteLine("Adam and Eve tests");
        Console.WriteLine("Generating the reference people (textures take a few seconds each)...");

        // Five people, generated at once. Generation is pure, so this is
        // safe, and it's the difference between five seconds and twenty.
        var jobs = new Func<HeadModel>[]
        {
            () => Generator.generate("Adam", People.adam),
            () => Generator.generate("Eve", People.eve),
            () => Generator.generate("Seed 42", People.sample(42)),
            () => Generator.generate("Seed 42", People.sample(42)),
            () => Generator.generate("Seed 43", People.sample(43)),
        };
        var models = new HeadModel[jobs.Length];
        Parallel.For(0, jobs.Length, i => models[i] = jobs[i]());
        var (adam, eve, seed42, seed42Again, seed43) =
            (models[0], models[1], models[2], models[3], models[4]);

        CoreChecks(adam, eve, seed42, seed42Again, seed43);
        ExpressionChecks(adam);
        RendererChecks(adam);
        FileChecks(adam);
        if (distribution) DistributionChecks(seeds);

        return Check.Summarise(stopwatch.Elapsed);
    }

    // ------------------------------------------------------------------
    // The core, about people
    // ------------------------------------------------------------------

    private static void CoreChecks(
        HeadModel adam, HeadModel eve, HeadModel seed42, HeadModel seed42Again, HeadModel seed43)
    {
        Check.Section("Core: reproducibility and topology");

        Check.Run("the same seed gives identical vertices", () =>
        {
            var worst = 0f;
            for (var m = 0; m < seed42.Meshes.Length; m++)
            {
                var a = seed42.Meshes[m].Positions;
                var b = seed42Again.Meshes[m].Positions;
                if (a.Length != b.Length) return (false, $"{seed42.Meshes[m].Name} changed vertex count");
                for (var i = 0; i < a.Length; i++) worst = Math.Max(worst, Math.Abs(a[i] - b[i]));
            }
            return (worst == 0f, worst == 0f ? "bit-identical" : $"largest difference {worst * 1000:0.###} mm");
        });

        Check.Run("the same seed gives identical textures", () =>
        {
            var same = seed42.Textures.Length == seed42Again.Textures.Length &&
                       seed42.Textures.Zip(seed42Again.Textures)
                           .All(pair => pair.First.Rgba.SequenceEqual(pair.Second.Rgba));
            return (same, string.Join(", ", seed42.Textures.Select(t => t.Name)));
        });

        Check.Run("topology is fixed across people", () =>
        {
            foreach (var other in new[] { eve, seed42, seed43 })
            {
                if (other.Meshes.Length != adam.Meshes.Length)
                    return (false, $"{other.Name} has {other.Meshes.Length} meshes, Adam has {adam.Meshes.Length}");
                for (var m = 0; m < adam.Meshes.Length; m++)
                {
                    var a = adam.Meshes[m];
                    var b = other.Meshes[m];
                    if (a.Name != b.Name) return (false, $"mesh {m} is {a.Name} for Adam, {b.Name} for {other.Name}");
                    if (a.Positions.Length != b.Positions.Length)
                        return (false, $"{a.Name}: {a.Positions.Length / 3} vs {b.Positions.Length / 3} vertices");
                    if (!a.Indices.SequenceEqual(b.Indices))
                        return (false, $"{a.Name} indices differ between Adam and {other.Name}");
                    if (!a.BlendShapes.Select(s => s.Name).SequenceEqual(b.BlendShapes.Select(s => s.Name)))
                        return (false, $"{a.Name} blend shapes differ");
                }
            }
            return (true, $"{adam.Meshes.Length} meshes, " +
                          $"{adam.Meshes.Sum(m => m.Positions.Length / 3):N0} vertices each");
        });

        Check.Section("Core: geometry that a renderer can trust");

        foreach (var model in new[] { adam, eve, seed42 })
        {
            Check.Run($"{model.Name}: every vertex, normal, UV and colour is finite", () =>
            {
                var bad = model.Meshes.Sum(m =>
                    m.Positions.Count(f => !float.IsFinite(f)) +
                    m.Normals.Count(f => !float.IsFinite(f)) +
                    m.Uvs.Count(f => !float.IsFinite(f)) +
                    m.Colors.Count(f => !float.IsFinite(f)) +
                    m.BlendShapes.Sum(s => s.Deltas.Count(f => !float.IsFinite(f))));
                return (bad == 0, bad == 0 ? "" : $"{bad} non-finite values");
            });

            Check.Run($"{model.Name}: indices are in range and form triangles", () =>
            {
                foreach (var mesh in model.Meshes)
                {
                    if (mesh.Indices.Length % 3 != 0)
                        return (false, $"{mesh.Name} has {mesh.Indices.Length} indices");
                    var count = mesh.Positions.Length / 3;
                    if (mesh.Indices.Any(i => i < 0 || i >= count))
                        return (false, $"{mesh.Name} indexes outside 0..{count - 1}");
                    var degenerate = 0;
                    for (var t = 0; t < mesh.Indices.Length; t += 3)
                        if (mesh.Indices[t] == mesh.Indices[t + 1] ||
                            mesh.Indices[t + 1] == mesh.Indices[t + 2] ||
                            mesh.Indices[t] == mesh.Indices[t + 2])
                            degenerate++;
                    if (degenerate > mesh.Indices.Length / 300)
                        return (false, $"{mesh.Name} has {degenerate} degenerate triangles");
                }
                return (true, $"{model.Meshes.Sum(m => m.Indices.Length / 3):N0} triangles");
            });

            Check.Run($"{model.Name}: normals are unit length", () =>
            {
                var worst = 0.0;
                var where = "";
                foreach (var mesh in model.Meshes)
                for (var i = 0; i + 2 < mesh.Normals.Length; i += 3)
                {
                    var length = Math.Sqrt(
                        Math.Pow(mesh.Normals[i], 2) + Math.Pow(mesh.Normals[i + 1], 2) +
                        Math.Pow(mesh.Normals[i + 2], 2));
                    if (Math.Abs(length - 1) > worst) { worst = Math.Abs(length - 1); where = mesh.Name; }
                }
                return (worst < 0.02, $"worst deviation {worst:0.0000} in {where}");
            });

            // This one earns its place. Inward normals and reversed
            // winding are invisible in a vertex dump and catastrophic in
            // a picture: correct culling removes the face and shows the
            // inside of the back of the skull, which looks like a lighting
            // bug until you measure it.
            Check.Run($"{model.Name}: closed meshes wind counter-clockwise from outside", () =>
            {
                var problems = new List<string>();
                var details = new List<string>();
                foreach (var mesh in model.Meshes.Where(m =>
                             m.Name.Contains("head") || m.Name.Contains("eye-")))
                {
                    var volume = SignedVolume(mesh);
                    var outward = OutwardFraction(mesh);
                    details.Add($"{mesh.Name} {outward:P0} outward");
                    if (volume <= 0 || outward < 0.7) problems.Add(mesh.Name);
                }
                return (problems.Count == 0,
                    problems.Count == 0
                        ? string.Join(", ", details)
                        : $"inside out: {string.Join(", ", problems)} ({string.Join(", ", details)})");
            });

            Check.Run($"{model.Name}: buffers line up with the vertex count", () =>
            {
                foreach (var mesh in model.Meshes)
                {
                    var count = mesh.Positions.Length / 3;
                    if (mesh.Positions.Length % 3 != 0) return (false, $"{mesh.Name} positions");
                    if (mesh.Normals.Length != count * 3) return (false, $"{mesh.Name} normals");
                    if (mesh.Uvs.Length != count * 2) return (false, $"{mesh.Name} uvs");
                    if (mesh.Colors.Length != count * 3) return (false, $"{mesh.Name} colours");
                    foreach (var shape in mesh.BlendShapes)
                        if (shape.Deltas.Length != count * 3)
                            return (false, $"{mesh.Name}/{shape.Name} deltas");
                }
                return (true, "");
            });

            Check.Run($"{model.Name}: textures are whole and referenced textures exist", () =>
            {
                foreach (var texture in model.Textures)
                    if (texture.Rgba.Length != texture.Width * texture.Height * 4)
                        return (false, $"{texture.Name} is {texture.Width}x{texture.Height} " +
                                       $"with {texture.Rgba.Length} bytes");
                var missing = model.Meshes
                    .Where(m => m.TextureName.Length > 0)
                    .Where(m => model.Textures.All(t => t.Name != m.TextureName))
                    .Select(m => $"{m.Name}->{m.TextureName}").ToArray();
                return (missing.Length == 0, string.Join(", ", missing));
            });

            Check.Run($"{model.Name}: parameters are valid JSON", () =>
            {
                using var document = JsonDocument.Parse(model.ParametersJson);
                return (document.RootElement.ValueKind == JsonValueKind.Object,
                    $"{model.ParametersJson.Length:N0} characters");
            });
        }

        Check.Section("Core: different people are actually different");

        Check.Run("Adam and Eve differ", () =>
        {
            var difference = MeanVertexDifference(adam, eve, "head");
            return (difference > 0.0015, $"head vertices move {difference * 1000:0.0} mm on average");
        });

        Check.Run("neighbouring seeds differ", () =>
        {
            var difference = MeanVertexDifference(seed42, seed43, "head");
            return (difference > 0.0015, $"seed 42 to 43 moves {difference * 1000:0.0} mm on average");
        });

        Check.Run("descriptions say something", () =>
        {
            var descriptions = new[]
                { People.describe(People.adam), People.describe(People.eve), People.describe(People.sample(42)) };
            return (descriptions.All(d => d.Length > 4) && descriptions.Distinct().Count() == 3,
                string.Join(" | ", descriptions));
        });
    }

    private static void ExpressionChecks(HeadModel adam)
    {
        Check.Section("Expressions");
        var names = BlendShapes.AvailableNames(adam);
        Check.That("the model carries the expressions the core advertises",
            Expressions.names.All(n => names.Contains(n, StringComparer.OrdinalIgnoreCase)),
            $"core: {string.Join(", ", Expressions.names)}");

        foreach (var name in names)
        {
            Check.Run($"'{name}' moves something, but not by a metre", () =>
            {
                var posed = BlendShapes.Apply(adam, new[] { new ExpressionWeight(name) });
                var largest = 0.0;
                var moved = 0;
                for (var m = 0; m < adam.Meshes.Length; m++)
                for (var i = 0; i < adam.Meshes[m].Positions.Length; i += 3)
                {
                    var distance = Math.Sqrt(Enumerable.Range(0, 3).Sum(axis =>
                        Math.Pow(posed.Meshes[m].Positions[i + axis] -
                                 adam.Meshes[m].Positions[i + axis], 2)));
                    largest = Math.Max(largest, distance);
                    if (distance > 0.0002) moved++;
                }
                return (moved > 20 && largest is > 0.001 and < 0.09,
                    $"{moved:N0} vertices, furthest {largest * 1000:0.0} mm");
            });
        }

        Check.Run("a partial weight lands between neutral and full", () =>
        {
            if (names.Length == 0) return (false, "no expressions");
            var half = BlendShapes.Apply(adam, new[] { new ExpressionWeight(names[0], 0.5) });
            var full = BlendShapes.Apply(adam, new[] { new ExpressionWeight(names[0], 1.0) });
            double Travel(HeadModel posed) => adam.Meshes.Zip(posed.Meshes).Sum(pair =>
                pair.First.Positions.Zip(pair.Second.Positions).Sum(p => Math.Abs(p.First - p.Second)));
            var ratio = Travel(half) / Math.Max(Travel(full), 1e-9);
            return (Math.Abs(ratio - 0.5) < 0.01, $"half weight travels {ratio:P1} of full");
        });

        Check.Run("untouched meshes come back unchanged", () =>
        {
            var posed = BlendShapes.Apply(adam, new[] { new ExpressionWeight(names[0]) });
            var untouched = adam.Meshes.Zip(posed.Meshes)
                .Where(pair => pair.First.BlendShapes.All(s => s.Name != names[0]))
                .ToArray();
            return (untouched.All(pair => ReferenceEquals(pair.First, pair.Second)),
                $"{untouched.Length} meshes have no {names[0]} shape");
        });

        Check.Run("an unknown expression is an error, not a neutral face", () =>
        {
            try
            {
                BlendShapes.Apply(adam, new[] { new ExpressionWeight("smirk") });
                return (false, "it was accepted");
            }
            catch (ArgumentException error)
            {
                return (error.Message.Contains(names[0]), error.Message);
            }
        });
    }

    // ------------------------------------------------------------------
    // The renderer, about pictures
    // ------------------------------------------------------------------

    private static void RendererChecks(HeadModel adam)
    {
        Check.Section("Renderer: geometry with a known answer");

        var transparent = new RenderOptions
        {
            Width = 200, Height = 250, Backdrop = Backdrop.Transparent, Shadows = false,
        };

        Check.Run("a triangle wound counter-clockwise from the front is visible", () =>
        {
            var image = HeadRenderer.Render(TestGeometry.Triangle(true), transparent);
            var coverage = Coverage(image);
            return (coverage > 0.08, $"{coverage:P1} of the frame covered");
        });

        Check.Run("the same triangle reversed is culled", () =>
        {
            var image = HeadRenderer.Render(TestGeometry.Triangle(false), transparent);
            var coverage = Coverage(image);
            return (coverage == 0, $"{coverage:P2} covered");
        });

        Check.Run("--double-sided brings the reversed triangle back", () =>
        {
            var image = HeadRenderer.Render(TestGeometry.Triangle(false),
                transparent with { ForceDoubleSided = true });
            return (Coverage(image) > 0.08, $"{Coverage(image):P1} covered");
        });

        Check.Run("the texture's top row lands on the crown", () =>
        {
            var image = HeadRenderer.Render(TestGeometry.Ellipsoid(),
                new RenderOptions { Width = 240, Height = 300 });
            // The test texture is warm above the middle and cool below.
            var crown = Average(image, 105, 55, 30, 30);
            var jaw = Average(image, 105, 215, 30, 30);
            return (crown.R > crown.B && jaw.B > jaw.R,
                $"crown rgb({crown.R:0},{crown.G:0},{crown.B:0}), " +
                $"below rgb({jaw.R:0},{jaw.G:0},{jaw.B:0})");
        });

        Check.Run("the key light models the form instead of flattening it", () =>
        {
            var image = HeadRenderer.Render(TestGeometry.Ellipsoid(),
                new RenderOptions { Width = 240, Height = 300, Backdrop = Backdrop.Transparent });
            var lit = Average(image, 70, 110, 24, 24);      // upper left of the face
            var shadowSide = Average(image, 160, 170, 24, 24);
            var centre = Average(image, 108, 130, 24, 24);
            var range = Math.Max(lit.Luma, centre.Luma) - shadowSide.Luma;
            return (range > 12, $"lit {lit.Luma:0}, centre {centre.Luma:0}, shadow side {shadowSide.Luma:0}");
        });

        Check.Run("the shadow map changes the picture", () =>
        {
            var with = HeadRenderer.Render(TestGeometry.Ellipsoid(),
                new RenderOptions { Width = 240, Height = 300 });
            var without = HeadRenderer.Render(TestGeometry.Ellipsoid(),
                new RenderOptions { Width = 240, Height = 300, Shadows = false });
            var differing = 0;
            var darkest = 0;
            for (var i = 0; i < with.Pixels.Length; i += 4)
            {
                var difference = without.Pixels[i] - with.Pixels[i];
                if (Math.Abs(difference) > 4) differing++;
                darkest = Math.Max(darkest, difference);
            }
            return (differing > 200 && darkest > 10,
                $"{differing:N0} pixels shaded, deepest {darkest} levels");
        });

        Check.Run("a transparent backdrop carries real coverage", () =>
        {
            var image = HeadRenderer.Render(TestGeometry.Ellipsoid(),
                new RenderOptions { Width = 200, Height = 250, Backdrop = Backdrop.Transparent });
            var partial = 0;
            for (var i = 3; i < image.Pixels.Length; i += 4)
                if (image.Pixels[i] is > 8 and < 247) partial++;
            return (Coverage(image) is > 0.15 and < 0.75 && partial > 50,
                $"{Coverage(image):P0} covered, {partial} antialiased edge pixels");
        });

        Check.Section("Renderer: a real head");

        // Double-sided here on purpose: these checks are about the
        // renderer, and the winding check above already reports an
        // inside-out model with evidence. Letting one core bug fail six
        // renderer checks as well would only bury the real signal.
        var portrait = new RenderOptions { Width = 220, Height = 275, ForceDoubleSided = true };
        Check.Run("Adam renders as a head, not a blank or a smear", () =>
        {
            var image = HeadRenderer.Render(adam, portrait with { Backdrop = Backdrop.Transparent });
            var coverage = Coverage(image);
            var colours = new HashSet<int>();
            for (var i = 0; i < image.Pixels.Length; i += 4)
                if (image.Pixels[i + 3] > 200)
                    colours.Add((image.Pixels[i] << 16) | (image.Pixels[i + 1] << 8) | image.Pixels[i + 2]);
            return (coverage is > 0.12 and < 0.80 && colours.Count > 800,
                $"{coverage:P0} of the frame, {colours.Count:N0} distinct colours");
        });

        Check.Run("rendering twice gives the same pixels", () =>
        {
            var first = HeadRenderer.Render(adam, portrait);
            var second = HeadRenderer.Render(adam, portrait);
            return (first.Pixels.SequenceEqual(second.Pixels),
                "parallel bands must not race");
        });

        Check.Run("front, three-quarter and profile are different pictures", () =>
        {
            var images = new[] { ViewKind.Front, ViewKind.ThreeQuarter, ViewKind.Profile }
                .Select(view => HeadRenderer.Render(adam,
                    portrait with { AzimuthDegrees = Views.AzimuthDegrees(view) }))
                .ToArray();
            double Difference(RgbaImage a, RgbaImage b) =>
                a.Pixels.Zip(b.Pixels).Average(p => Math.Abs(p.First - p.Second));
            return (Difference(images[0], images[1]) > 3 && Difference(images[1], images[2]) > 3,
                $"mean channel difference {Difference(images[0], images[2]):0.0} front to profile");
        });

        Check.Run("an expression and a haircut both show up", () =>
        {
            var neutral = HeadRenderer.Render(adam, portrait);
            var names = BlendShapes.AvailableNames(adam);
            var posed = HeadRenderer.Render(adam,
                portrait with { Expressions = new[] { new ExpressionWeight(names[0]) } });
            var shaved = HeadRenderer.Render(adam,
                portrait with { HiddenMeshPatterns = new[] { "hair" } });
            int Changed(RgbaImage other)
            {
                var count = 0;
                for (var i = 0; i < neutral.Pixels.Length; i += 4)
                    if (Math.Abs(neutral.Pixels[i] - other.Pixels[i]) > 6) count++;
                return count;
            }
            return (Changed(posed) > 100 && Changed(shaved) > 500,
                $"{names[0]} changes {Changed(posed):N0} pixels, removing hair {Changed(shaved):N0}");
        });

        Check.Run("the head stays in frame with headroom", () =>
        {
            var image = HeadRenderer.Render(adam,
                portrait with { Backdrop = Backdrop.Transparent });
            int top = image.Height, left = image.Width, right = 0;
            for (var y = 0; y < image.Height; y++)
            for (var x = 0; x < image.Width; x++)
                if (image.Pixels[(y * image.Width + x) * 4 + 3] > 128)
                {
                    top = Math.Min(top, y);
                    left = Math.Min(left, x);
                    right = Math.Max(right, x);
                }
            return (top > image.Height * 0.03 && top < image.Height * 0.30 &&
                    left > 2 && right < image.Width - 3,
                $"crown at {100.0 * top / image.Height:0}% of the height, " +
                $"sides at {left} and {right} of {image.Width}");
        });
    }

    // ------------------------------------------------------------------
    // Files
    // ------------------------------------------------------------------

    private static void FileChecks(HeadModel adam)
    {
        Check.Section("PNG and OBJ");

        Check.Run("a PNG round-trips through an independent decoder", () =>
        {
            // A gradient with noise and alpha, so every row filter gets a
            // chance to be chosen and to be wrong.
            var image = new RgbaImage(173, 131);
            var random = new Random(7);
            for (var y = 0; y < image.Height; y++)
            for (var x = 0; x < image.Width; x++)
            {
                var i = (y * image.Width + x) * 4;
                image.Pixels[i] = (byte)(x * 255 / image.Width);
                image.Pixels[i + 1] = (byte)(y * 255 / image.Height);
                image.Pixels[i + 2] = (byte)((x + y) % 256);
                image.Pixels[i + 3] = (byte)(x < 20 ? x * 12 : 255);
                if ((x + y) % 37 == 0) image.Pixels[i] = (byte)random.Next(256);
            }
            var encoded = PngEncoder.Encode(image);
            var decoded = PngDecoder.Decode(encoded);
            return (decoded.Width == 173 && decoded.Height == 131 &&
                    decoded.Pixels.SequenceEqual(image.Pixels),
                $"{encoded.Length:N0} bytes for 173x131");
        });

        Check.Run("a rendered portrait is a valid PNG of the size asked for", () =>
        {
            var image = HeadRenderer.Render(adam,
                new RenderOptions { Width = 180, Height = 225, ForceDoubleSided = true });
            var bytes = PngEncoder.Encode(image);
            var decoded = PngDecoder.Decode(bytes);
            return (bytes.Take(8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }) &&
                    decoded.Width == 180 && decoded.Height == 225 &&
                    decoded.Pixels.SequenceEqual(image.Pixels),
                $"{bytes.Length / 1024} KB");
        });

        var directory = Path.Combine(Path.GetTempPath(), "adamandeve-tests-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            var written = ObjExporter.Export(adam, directory);
            Check.That("the export writes a model, materials, textures, parameters and targets",
                File.Exists(Path.Combine(directory, "model.obj")) &&
                File.Exists(Path.Combine(directory, "materials.mtl")) &&
                File.Exists(Path.Combine(directory, "parameters.json")) &&
                File.Exists(Path.Combine(directory, "README.md")) &&
                Directory.GetFiles(Path.Combine(directory, "textures"), "*.png").Length == adam.Textures.Length,
                $"{written.Count} files");

            Check.Run("model.obj re-parses with the same geometry", () =>
            {
                var parsed = ParseObj(Path.Combine(directory, "model.obj"));
                var expectedVertices = adam.Meshes.Sum(m => m.Positions.Length / 3);
                var expectedTriangles = adam.Meshes.Sum(m => m.Indices.Length / 3);
                if (parsed.Vertices.Count != expectedVertices)
                    return (false, $"{parsed.Vertices.Count:N0} vertices, expected {expectedVertices:N0}");
                if (parsed.Faces.Count != expectedTriangles)
                    return (false, $"{parsed.Faces.Count:N0} faces, expected {expectedTriangles:N0}");
                if (parsed.Normals != expectedVertices || parsed.Uvs != expectedVertices)
                    return (false, $"{parsed.Normals:N0} normals, {parsed.Uvs:N0} uvs");
                if (parsed.Faces.Any(f => f.Any(i => i < 1 || i > expectedVertices)))
                    return (false, "a face indexes outside the vertex list");
                if (!parsed.Objects.SequenceEqual(adam.Meshes.Select(m => m.Name)))
                    return (false, "objects: " + string.Join(", ", parsed.Objects));

                // Positions must survive the text round trip to well under
                // a tenth of a millimetre.
                var worst = 0.0;
                var index = 0;
                foreach (var mesh in adam.Meshes)
                for (var i = 0; i < mesh.Positions.Length / 3; i++, index++)
                for (var axis = 0; axis < 3; axis++)
                    worst = Math.Max(worst,
                        Math.Abs(parsed.Vertices[index][axis] - mesh.Positions[i * 3 + axis]));
                return (worst < 0.00005, $"worst position error {worst * 1000:0.000} mm");
            });

            Check.Run("every morph target is vertex-compatible with the base", () =>
            {
                var shapes = BlendShapes.AvailableNames(adam);
                var baseVertices = adam.Meshes.Sum(m => m.Positions.Length / 3);
                foreach (var shape in shapes)
                {
                    var path = Path.Combine(directory, "blendshapes",
                        shape.Replace(' ', '-') + ".obj");
                    if (!File.Exists(path)) return (false, $"missing {shape}.obj");
                    var parsed = ParseObj(path);
                    if (parsed.Vertices.Count != baseVertices)
                        return (false, $"{shape} has {parsed.Vertices.Count:N0} vertices");
                    if (parsed.Faces.Count != adam.Meshes.Sum(m => m.Indices.Length / 3))
                        return (false, $"{shape} face count differs");
                }
                return (true, $"{shapes.Length} targets");
            });

            Check.Run("exported textures decode to the core's pixels", () =>
            {
                foreach (var texture in adam.Textures)
                {
                    var path = Path.Combine(directory, "textures", texture.Name + ".png");
                    var decoded = PngDecoder.Decode(File.ReadAllBytes(path));
                    if (decoded.Width != texture.Width || decoded.Height != texture.Height ||
                        !decoded.Pixels.SequenceEqual(texture.Rgba))
                        return (false, texture.Name);
                }
                return (true, string.Join(", ", adam.Textures.Select(t => $"{t.Name} {t.Width}x{t.Height}")));
            });

            Check.Run("the contact sheet composes and labels", () =>
            {
                var sheet = ContactSheet.Compose(
                    new[] { new SheetEntry("Adam", People.describe(People.adam), adam) },
                    new ContactSheetOptions
                    {
                        Columns = 1,
                        TileWidth = 160,
                        Render = new RenderOptions { ForceDoubleSided = true, Supersampling = 1 },
                    });
                // Paper is dark and flat; a sheet with portraits and text
                // on it has plenty of both bright and mid pixels.
                var bright = 0;
                for (var i = 0; i < sheet.Pixels.Length; i += 4)
                    if (sheet.Pixels[i] > 180) bright++;
                return (sheet.Width > 320 && sheet.Height > 250 && bright > 500,
                    $"{sheet.Width}x{sheet.Height}, {bright:N0} bright pixels");
            });
        }
        finally
        {
            try { Directory.Delete(directory, recursive: true); } catch (IOException) { }
        }
    }

    private sealed record ParsedObj(
        List<double[]> Vertices, int Uvs, int Normals, List<int[]> Faces, List<string> Objects);

    private static ParsedObj ParseObj(string path)
    {
        var vertices = new List<double[]>();
        var faces = new List<int[]>();
        var objects = new List<string>();
        int uvs = 0, normals = 0;
        foreach (var line in File.ReadLines(path))
        {
            if (line.StartsWith("v ", StringComparison.Ordinal))
            {
                var parts = line[2..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
                vertices.Add(parts.Take(3)
                    .Select(p => double.Parse(p, System.Globalization.CultureInfo.InvariantCulture))
                    .ToArray());
            }
            else if (line.StartsWith("vt ", StringComparison.Ordinal)) uvs++;
            else if (line.StartsWith("vn ", StringComparison.Ordinal)) normals++;
            else if (line.StartsWith("o ", StringComparison.Ordinal)) objects.Add(line[2..].Trim());
            else if (line.StartsWith("f ", StringComparison.Ordinal))
            {
                faces.Add(line[2..].Split(' ', StringSplitOptions.RemoveEmptyEntries)
                    .Select(corner => int.Parse(corner.Split('/')[0])).ToArray());
            }
        }
        return new ParsedObj(vertices, uvs, normals, faces, objects);
    }

    // ------------------------------------------------------------------
    // The population
    // ------------------------------------------------------------------

    private sealed record Measurements(
        int Seed, double Width, double Height, double Depth,
        double EyeSeparation, double Crown, double Neck, bool Finite, string Description);

    private static void DistributionChecks(int seeds)
    {
        Check.Section($"Population: {seeds} seeds");
        Console.WriteLine("  generating (this is the slow part - every person paints their own skin)...");

        var results = new Measurements[seeds];
        var done = 0;
        var stopwatch = Stopwatch.StartNew();
        Parallel.For(0, seeds, new ParallelOptions
        {
            MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount),
        }, i =>
        {
            var seed = i * 37 + 1;      // spread out, not a run of neighbours
            var parameters = People.sample(seed);
            var model = Generator.generate($"Seed {seed}", parameters);
            var head = model.Meshes.FirstOrDefault(m => m.Name.Contains("head")) ?? model.Meshes[0];

            double Span(MeshData mesh, int axis)
            {
                double min = double.MaxValue, max = double.MinValue;
                for (var v = axis; v < mesh.Positions.Length; v += 3)
                {
                    min = Math.Min(min, mesh.Positions[v]);
                    max = Math.Max(max, mesh.Positions[v]);
                }
                return max - min;
            }
            double Extreme(MeshData mesh, int axis, bool maximum)
            {
                var value = maximum ? double.MinValue : double.MaxValue;
                for (var v = axis; v < mesh.Positions.Length; v += 3)
                    value = maximum ? Math.Max(value, mesh.Positions[v]) : Math.Min(value, mesh.Positions[v]);
                return value;
            }
            double Centre(MeshData mesh, int axis) =>
                (Extreme(mesh, axis, true) + Extreme(mesh, axis, false)) / 2;

            // Width above the chin only: the mesh now flares into
            // shoulders, and measuring those as a head would be a lie.
            double HeadSpan(int axis)
            {
                double min = double.MaxValue, max = double.MinValue;
                for (var v = 0; v + 2 < head.Positions.Length; v += 3)
                {
                    if (head.Positions[v + 1] < 0.0) continue;
                    min = Math.Min(min, head.Positions[v + axis]);
                    max = Math.Max(max, head.Positions[v + axis]);
                }
                return max - min;
            }
            var eyes = model.Meshes.Where(m => m.Name.Contains("eye-")).ToArray();
            results[i] = new Measurements(
                seed,
                HeadSpan(0), Span(head, 1), HeadSpan(2),
                eyes.Length == 2 ? Math.Abs(Centre(eyes[0], 0) - Centre(eyes[1], 0)) : double.NaN,
                Extreme(head, 1, true), Extreme(head, 1, false),
                model.Meshes.All(m => m.Positions.All(float.IsFinite)),
                People.describe(parameters));

            var count = Interlocked.Increment(ref done);
            if (count % 50 == 0)
                Console.WriteLine($"  {count}/{seeds} ({stopwatch.Elapsed.TotalSeconds:0} s)");
        });

        void Range(string name, Func<Measurements, double> pick, double low, double high)
        {
            var values = results.Select(r => (r.Seed, Value: pick(r))).Where(v => double.IsFinite(v.Value)).ToArray();
            if (values.Length == 0) { Check.That(name, false, "nothing to measure"); return; }
            var smallest = values.MinBy(v => v.Value);
            var largest = values.MaxBy(v => v.Value);
            var mean = values.Average(v => v.Value);
            var deviation = Math.Sqrt(values.Average(v => Math.Pow(v.Value - mean, 2)));
            Check.That(name,
                smallest.Value >= low && largest.Value <= high,
                $"{smallest.Value * 1000:0} mm (seed {smallest.Seed}) to " +
                $"{largest.Value * 1000:0} mm (seed {largest.Seed}), " +
                $"mean {mean * 1000:0}, sd {deviation * 1000:0.0}");
        }

        Check.That("nobody has non-finite geometry", results.All(r => r.Finite),
            string.Join(", ", results.Where(r => !r.Finite).Select(r => r.Seed).Take(5)));

        // These bounds are anthropometry with generous margins, not a
        // specification of the generator. A head outside them isn't a
        // stylistic choice, it's a bug in the sampling.
        Range("head width is human", r => r.Width, 0.115, 0.215);
        Range("head and neck height is human", r => r.Height, 0.230, 0.430);
        Range("head depth is human", r => r.Depth, 0.140, 0.290);
        Range("eyes sit a human distance apart", r => r.EyeSeparation, 0.042, 0.090);
        Range("the crown stays above the chin origin", r => r.Crown, 0.170, 0.310);
        Range("the neck ends below it", r => -r.Neck, 0.020, 0.180);

        Check.Run("the population actually varies", () =>
        {
            double Spread(Func<Measurements, double> pick) =>
                results.Max(pick) - results.Min(pick);
            var width = Spread(r => r.Width);
            var height = Spread(r => r.Height);
            var depth = Spread(r => r.Depth);
            return (width > 0.008 && height > 0.012 && depth > 0.008,
                $"spread: width {width * 1000:0} mm, height {height * 1000:0} mm, depth {depth * 1000:0} mm");
        });

        Check.Run("no two seeds produced the same head", () =>
        {
            var signatures = results
                .Select(r => $"{r.Width:0.0000}/{r.Height:0.0000}/{r.Depth:0.0000}/{r.EyeSeparation:0.0000}")
                .ToArray();
            return (signatures.Distinct().Count() == signatures.Length,
                $"{signatures.Distinct().Count()} distinct of {signatures.Length}");
        });

        Check.Run("proportions stay in a human ratio", () =>
        {
            var ratios = results.Select(r => (r.Seed, Ratio: r.Width / r.Depth)).ToArray();
            var worst = ratios.Where(r => r.Ratio is < 0.62 or > 1.02).ToArray();
            return (worst.Length == 0,
                $"width/depth {ratios.Min(r => r.Ratio):0.00} to {ratios.Max(r => r.Ratio):0.00}" +
                (worst.Length > 0 ? $", out of range: {string.Join(", ", worst.Take(4).Select(w => w.Seed))}" : ""));
        });

        var descriptions = results.Select(r => r.Description).Distinct().Count();
        Check.That("descriptions vary with the people", descriptions > seeds / 3,
            $"{descriptions} distinct descriptions for {seeds} seeds");
    }

    // ------------------------------------------------------------------
    // Measurements
    // ------------------------------------------------------------------

    private static double SignedVolume(MeshData mesh)
    {
        var p = mesh.Positions;
        var volume = 0.0;
        for (var t = 0; t + 2 < mesh.Indices.Length; t += 3)
        {
            int a = mesh.Indices[t] * 3, b = mesh.Indices[t + 1] * 3, c = mesh.Indices[t + 2] * 3;
            volume += (p[a] * (p[b + 1] * p[c + 2] - p[b + 2] * p[c + 1]) -
                       p[a + 1] * (p[b] * p[c + 2] - p[b + 2] * p[c]) +
                       p[a + 2] * (p[b] * p[c + 1] - p[b + 1] * p[c])) / 6.0;
        }
        return volume;
    }

    private static double OutwardFraction(MeshData mesh)
    {
        var count = mesh.Positions.Length / 3;
        var centre = new double[3];
        for (var i = 0; i < count; i++)
        for (var axis = 0; axis < 3; axis++)
            centre[axis] += mesh.Positions[i * 3 + axis] / count;
        var outward = 0;
        for (var i = 0; i < count; i++)
        {
            var dot = Enumerable.Range(0, 3).Sum(axis =>
                (mesh.Positions[i * 3 + axis] - centre[axis]) * mesh.Normals[i * 3 + axis]);
            if (dot > 0) outward++;
        }
        return (double)outward / count;
    }

    private static double MeanVertexDifference(HeadModel a, HeadModel b, string meshName)
    {
        var first = a.Meshes.First(m => m.Name.Contains(meshName));
        var second = b.Meshes.First(m => m.Name.Contains(meshName));
        var total = 0.0;
        var count = Math.Min(first.Positions.Length, second.Positions.Length) / 3;
        for (var i = 0; i < count; i++)
            total += Math.Sqrt(Enumerable.Range(0, 3).Sum(axis =>
                Math.Pow(first.Positions[i * 3 + axis] - second.Positions[i * 3 + axis], 2)));
        return total / count;
    }

    private static double Coverage(RgbaImage image)
    {
        var covered = 0;
        for (var i = 3; i < image.Pixels.Length; i += 4)
            if (image.Pixels[i] > 128) covered++;
        return (double)covered / (image.Width * image.Height);
    }

    private static (double R, double G, double B, double Luma) Average(
        RgbaImage image, int x, int y, int width, int height)
    {
        double r = 0, g = 0, b = 0;
        var count = 0;
        for (var py = y; py < Math.Min(y + height, image.Height); py++)
        for (var px = x; px < Math.Min(x + width, image.Width); px++)
        {
            var i = (py * image.Width + px) * 4;
            r += image.Pixels[i];
            g += image.Pixels[i + 1];
            b += image.Pixels[i + 2];
            count++;
        }
        r /= count; g /= count; b /= count;
        return (r, g, b, 0.2126 * r + 0.7152 * g + 0.0722 * b);
    }
}
