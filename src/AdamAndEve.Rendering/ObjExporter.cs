using System.Globalization;
using System.Text;
using AdamAndEve.Core;

namespace AdamAndEve.Rendering;

public sealed record ExportOptions
{
    /// <summary>Write one full-model OBJ per blend shape, with that shape
    /// applied at weight 1 and vertex order identical to the base.</summary>
    public bool BlendShapeTargets { get; init; } = true;

    /// <summary>Also write the raw deltas as JSON. Off by default because
    /// it is tens of megabytes of mostly zeroes; the target OBJs carry
    /// the same information in a form tools already understand.</summary>
    public bool BlendShapeDeltasJson { get; init; }

    /// <summary>Poses to bake into the base OBJ. Usually empty, since a
    /// neutral base plus targets is what a pipeline wants.</summary>
    public IReadOnlyList<ExpressionWeight> Expressions { get; init; } = Array.Empty<ExpressionWeight>();
}

/// <summary>
/// Writes a person to a directory as Wavefront OBJ, MTL, PNG textures
/// and JSON.
///
/// OBJ is an old format with no idea what a blend shape is, so the
/// expressions ship as morph target files: one complete model per
/// shape, same meshes, same vertex order, same indices, with the shape
/// applied. That is exactly what Blender's "join as shapes", Maya's
/// blend shape import and most glTF converters expect, and it needs no
/// custom reader. A README in the export directory says all of this
/// where whoever opens the folder will actually find it.
///
/// Coordinates stay in the core's convention — metres, Y up, +Z out of
/// the face — because OBJ has no standard of its own and silently
/// converting would only move the surprise downstream. The README
/// states the convention instead.
/// </summary>
public static class ObjExporter
{
    public static IReadOnlyList<string> Export(
        HeadModel model, string directory, ExportOptions? options = null)
    {
        options ??= new ExportOptions();
        Directory.CreateDirectory(directory);
        var written = new List<string>();

        var textureFiles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var texture in model.Textures)
        {
            var fileName = SafeName(texture.Name) + ".png";
            var path = Path.Combine(directory, "textures", fileName);
            new RgbaImage(texture.Width, texture.Height, texture.Rgba).SavePng(path);
            textureFiles[texture.Name] = "textures/" + fileName;
            written.Add(path);
        }

        var materialsPath = Path.Combine(directory, "materials.mtl");
        File.WriteAllText(materialsPath, Materials(model, textureFiles));
        written.Add(materialsPath);

        var baseModel = BlendShapes.Apply(model, options.Expressions);
        var modelPath = Path.Combine(directory, "model.obj");
        File.WriteAllText(modelPath, Obj(baseModel, "materials.mtl",
            options.Expressions.Count == 0
                ? "Neutral pose."
                : "Posed with " + string.Join(", ",
                    options.Expressions.Select(e => $"{e.Name} at {e.Weight:0.###}")) + "."));
        written.Add(modelPath);

        var parametersPath = Path.Combine(directory, "parameters.json");
        File.WriteAllText(parametersPath, model.ParametersJson);
        written.Add(parametersPath);

        var shapes = BlendShapes.AvailableNames(model);
        if (options.BlendShapeTargets)
        {
            foreach (var shape in shapes)
            {
                var posed = BlendShapes.Apply(model, new[] { new ExpressionWeight(shape) });
                var path = Path.Combine(directory, "blendshapes", SafeName(shape) + ".obj");
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, Obj(posed, "../materials.mtl",
                    $"Morph target '{shape}' at weight 1. Vertex order and indices match model.obj exactly."));
                written.Add(path);
            }
        }

        if (options.BlendShapeDeltasJson && shapes.Length > 0)
        {
            var path = Path.Combine(directory, "blendshapes", "deltas.json");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, DeltasJson(model));
            written.Add(path);
        }

        var readmePath = Path.Combine(directory, "README.md");
        File.WriteAllText(readmePath, Readme(model, shapes, options));
        written.Add(readmePath);
        return written;
    }

    internal static string SafeName(string name)
    {
        var cleaned = new string(name.Select(c =>
            char.IsLetterOrDigit(c) || c is '-' or '_' or '.' ? c : '-').ToArray()).Trim('-', '.');
        return cleaned.Length == 0 ? "unnamed" : cleaned;
    }

    private static string Number(double value) =>
        value.ToString("0.######", CultureInfo.InvariantCulture);

    /// <summary>
    /// One OBJ for a whole model. Each mesh becomes a named object with
    /// its own material, and vertex colours ride along as the widely
    /// supported "v x y z r g b" extension — Blender, MeshLab and assimp
    /// all read it, and readers that do not simply ignore the extra
    /// numbers.
    /// </summary>
    public static string Obj(HeadModel model, string materialLibrary, string note)
    {
        var text = new StringBuilder();
        text.AppendLine($"# {model.Name} - generated by Adam and Eve");
        text.AppendLine($"# {note}");
        text.AppendLine("# Metres, Y up, +Z out of the face, origin near the chin.");
        text.AppendLine("# Triangles wind counter-clockwise seen from outside.");
        text.AppendLine($"mtllib {materialLibrary}");
        text.AppendLine();

        int vertexOffset = 0, uvOffset = 0, normalOffset = 0;
        foreach (var mesh in model.Meshes)
        {
            var vertexCount = mesh.Positions.Length / 3;
            var hasUvs = mesh.Uvs.Length >= vertexCount * 2;
            var normals = mesh.Normals.Length >= mesh.Positions.Length
                ? mesh.Normals
                : BlendShapes.RecomputeNormals(mesh.Positions, mesh.Indices);

            text.AppendLine($"o {SafeName(mesh.Name)}");
            text.AppendLine($"g {SafeName(mesh.Name)}");
            text.AppendLine($"usemtl {SafeName(mesh.Name)}");

            for (var i = 0; i < vertexCount; i++)
            {
                text.Append("v ")
                    .Append(Number(mesh.Positions[i * 3])).Append(' ')
                    .Append(Number(mesh.Positions[i * 3 + 1])).Append(' ')
                    .Append(Number(mesh.Positions[i * 3 + 2]));
                if (i * 3 + 2 < mesh.Colors.Length)
                    text.Append(' ').Append(Number(mesh.Colors[i * 3]))
                        .Append(' ').Append(Number(mesh.Colors[i * 3 + 1]))
                        .Append(' ').Append(Number(mesh.Colors[i * 3 + 2]));
                text.AppendLine();
            }

            if (hasUvs)
                for (var i = 0; i < vertexCount; i++)
                    text.AppendLine($"vt {Number(mesh.Uvs[i * 2])} {Number(mesh.Uvs[i * 2 + 1])}");

            for (var i = 0; i < vertexCount; i++)
                text.AppendLine(
                    $"vn {Number(normals[i * 3])} {Number(normals[i * 3 + 1])} {Number(normals[i * 3 + 2])}");

            for (var t = 0; t + 2 < mesh.Indices.Length; t += 3)
            {
                text.Append('f');
                for (var corner = 0; corner < 3; corner++)
                {
                    var index = mesh.Indices[t + corner];
                    text.Append(' ').Append(index + 1 + vertexOffset);
                    if (hasUvs) text.Append('/').Append(index + 1 + uvOffset);
                    else text.Append('/');
                    text.Append('/').Append(index + 1 + normalOffset);
                }
                text.AppendLine();
            }
            text.AppendLine();

            vertexOffset += vertexCount;
            if (hasUvs) uvOffset += vertexCount;
            normalOffset += vertexCount;
        }
        return text.ToString();
    }

    private static string Materials(HeadModel model, IReadOnlyDictionary<string, string> textureFiles)
    {
        var text = new StringBuilder();
        text.AppendLine("# Materials for model.obj. OBJ's lighting model is crude, so");
        text.AppendLine("# these are sensible starting points rather than a look:");
        text.AppendLine("# skin is rough, hair a little glossier, eyes nearly wet.");
        text.AppendLine();
        foreach (var mesh in model.Meshes)
        {
            var material = SurfaceMaterial.ForMeshName(mesh.Name);
            text.AppendLine($"newmtl {SafeName(mesh.Name)}");
            text.AppendLine("Ka 1.000 1.000 1.000");
            text.AppendLine("Kd 1.000 1.000 1.000");
            var specular = Math.Clamp(material.SpecularStrength, 0, 1);
            text.AppendLine($"Ks {Number(specular)} {Number(specular)} {Number(specular)}");
            text.AppendLine($"Ns {Number(material.SpecularExponent)}");
            text.AppendLine("d 1.000");
            text.AppendLine("illum 2");
            if (mesh.TextureName.Length > 0 && textureFiles.TryGetValue(mesh.TextureName, out var file))
                text.AppendLine($"map_Kd {file}");
            text.AppendLine();
        }
        return text.ToString();
    }

    private static string DeltasJson(HeadModel model)
    {
        var text = new StringBuilder();
        text.AppendLine("{");
        text.AppendLine("  \"units\": \"metres\",");
        text.AppendLine("  \"layout\": \"xyz per vertex, in the vertex order of the named mesh in model.obj\",");
        text.AppendLine("  \"meshes\": {");
        var meshes = model.Meshes.Where(m => m.BlendShapes.Length > 0).ToArray();
        for (var i = 0; i < meshes.Length; i++)
        {
            text.AppendLine($"    {Quote(meshes[i].Name)}: {{");
            for (var s = 0; s < meshes[i].BlendShapes.Length; s++)
            {
                var shape = meshes[i].BlendShapes[s];
                text.Append($"      {Quote(shape.Name)}: [");
                text.Append(string.Join(",", shape.Deltas.Select(d =>
                    d.ToString("0.######", CultureInfo.InvariantCulture))));
                text.AppendLine(s == meshes[i].BlendShapes.Length - 1 ? "]" : "],");
            }
            text.AppendLine(i == meshes.Length - 1 ? "    }" : "    },");
        }
        text.AppendLine("  }");
        text.AppendLine("}");
        return text.ToString();
    }

    private static string Quote(string value) =>
        "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

    private static string Readme(HeadModel model, string[] shapes, ExportOptions options)
    {
        var text = new StringBuilder();
        text.AppendLine($"# {model.Name}");
        text.AppendLine();
        text.AppendLine("A procedural head from Adam and Eve, exported as Wavefront OBJ.");
        text.AppendLine();
        text.AppendLine("## What's here");
        text.AppendLine();
        text.AppendLine("| File | Contents |");
        text.AppendLine("| --- | --- |");
        text.AppendLine("| `model.obj` | The head, one named object per part, with UVs, normals and vertex colours |");
        text.AppendLine("| `materials.mtl` | One material per part, pointing at the textures |");
        text.AppendLine("| `textures/*.png` | Painted textures, sRGB, top row first |");
        text.AppendLine("| `parameters.json` | Every parameter that produced this person |");
        if (options.BlendShapeTargets && shapes.Length > 0)
            text.AppendLine("| `blendshapes/*.obj` | One morph target per expression |");
        if (options.BlendShapeDeltasJson)
            text.AppendLine("| `blendshapes/deltas.json` | The raw per-vertex deltas, in metres |");
        text.AppendLine();
        text.AppendLine("## Coordinates");
        text.AppendLine();
        text.AppendLine("Metres, Y up, +Z out of the face, with the origin near the chin and the");
        text.AppendLine("head centre around y = 0.10 m. Triangles wind counter-clockwise seen from");
        text.AppendLine("outside. UV v = 1 is the top of the texture image, which is OBJ's own");
        text.AppendLine("convention, so nothing needs flipping on import. Vertex colours multiply");
        text.AppendLine("the texture; parts without a texture (ears, eyelids) are coloured by");
        text.AppendLine("vertex colour alone, so a reader that ignores the `v x y z r g b`");
        text.AppendLine("extension will show those parts white.");
        text.AppendLine();
        text.AppendLine("## Parts");
        text.AppendLine();
        text.AppendLine("| Object | Vertices | Triangles | Texture | Blend shapes |");
        text.AppendLine("| --- | ---: | ---: | --- | --- |");
        foreach (var mesh in model.Meshes)
            text.AppendLine(
                $"| `{mesh.Name}` | {mesh.Positions.Length / 3:N0} | {mesh.Indices.Length / 3:N0} | " +
                $"{(mesh.TextureName.Length > 0 ? mesh.TextureName : "—")} | " +
                $"{(mesh.BlendShapes.Length > 0 ? string.Join(", ", mesh.BlendShapes.Select(s => s.Name)) : "—")} |");
        text.AppendLine();
        if (shapes.Length > 0)
        {
            text.AppendLine("## Expressions");
            text.AppendLine();
            text.AppendLine("OBJ has no blend shapes, so each expression is a separate file holding the");
            text.AppendLine("*whole* model with that shape applied at weight 1: same objects, same vertex");
            text.AppendLine("order, same indices, only positions (and the normals recomputed from them)");
            text.AppendLine("differ. That is what Blender's \"Join as Shapes\" and most other pipelines");
            text.AppendLine("expect from a morph target. Parts an expression doesn't touch are copied");
            text.AppendLine("through unchanged, so the files stay vertex-compatible with `model.obj`.");
            text.AppendLine();
            foreach (var shape in shapes)
                text.AppendLine($"- `{shape}` — `blendshapes/{SafeName(shape)}.obj`");
            text.AppendLine();
        }
        return text.ToString();
    }
}
