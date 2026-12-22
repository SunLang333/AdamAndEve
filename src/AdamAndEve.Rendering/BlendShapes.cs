using AdamAndEve.Core;

namespace AdamAndEve.Rendering;

/// <summary>One expression at one weight. Weight 1 is the expression as
/// the generator authored it; values outside 0..1 are allowed because
/// over-driving a shape is a legitimate way to inspect it.</summary>
public readonly record struct ExpressionWeight(string Name, double Weight = 1.0);

/// <summary>
/// Applying expressions to a model. This lives in the application layer
/// rather than the core because a blend shape is already a complete
/// description of the deformation — the core's job ends at producing
/// honest deltas.
/// </summary>
public static class BlendShapes
{
    /// <summary>Every blend shape name present anywhere in the model, in
    /// first-seen order.</summary>
    public static string[] AvailableNames(HeadModel model)
    {
        var names = new List<string>();
        foreach (var mesh in model.Meshes)
        foreach (var shape in mesh.BlendShapes)
            if (!names.Contains(shape.Name, StringComparer.OrdinalIgnoreCase))
                names.Add(shape.Name);
        return names.ToArray();
    }

    public static bool IsNeutral(string name) =>
        name.Equals("neutral", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("none", StringComparison.OrdinalIgnoreCase) ||
        name.Length == 0;

    /// <summary>
    /// Check requested expressions against what the model actually
    /// carries. A typo should be an error listing the real names, not a
    /// silently neutral portrait that someone then judges as a smile.
    /// </summary>
    public static void Validate(HeadModel model, IEnumerable<ExpressionWeight> expressions)
    {
        var available = AvailableNames(model);
        foreach (var expression in expressions)
        {
            if (IsNeutral(expression.Name)) continue;
            if (available.Any(n => n.Equals(expression.Name, StringComparison.OrdinalIgnoreCase)))
                continue;
            var listing = available.Length == 0
                ? "this model carries no blend shapes at all"
                : "available: " + string.Join(", ", available);
            throw new ArgumentException(
                $"unknown expression '{expression.Name}' ({listing})");
        }
    }

    /// <summary>
    /// Return a copy of <paramref name="mesh"/> with the expressions
    /// applied. Meshes the expressions do not touch come back unchanged
    /// (the same instance), which keeps hair and eyes bit-identical
    /// between a neutral and a smiling render.
    /// </summary>
    public static MeshData Apply(MeshData mesh, IReadOnlyList<ExpressionWeight> expressions)
    {
        var relevant = new List<(BlendShape Shape, double Weight)>();
        foreach (var expression in expressions)
        {
            if (IsNeutral(expression.Name) || expression.Weight == 0) continue;
            var shape = mesh.BlendShapes.FirstOrDefault(
                s => s.Name.Equals(expression.Name, StringComparison.OrdinalIgnoreCase));
            if (shape is not null) relevant.Add((shape, expression.Weight));
        }
        if (relevant.Count == 0) return mesh;

        var positions = (float[])mesh.Positions.Clone();
        var moved = false;
        foreach (var (shape, weight) in relevant)
        {
            var deltas = shape.Deltas;
            var count = Math.Min(deltas.Length, positions.Length);
            for (var i = 0; i < count; i++)
            {
                if (deltas[i] == 0f) continue;
                positions[i] += (float)(deltas[i] * weight);
                moved = true;
            }
        }
        if (!moved) return mesh;

        // The core's normals describe the neutral face. Reusing them on
        // a smile would light the raised cheeks as if they had never
        // moved, so the deformed mesh gets fresh normals computed the
        // same way the core computes its own: area-weighted, per vertex
        // index, which preserves whatever seams the topology has.
        var normals = RecomputeNormals(positions, mesh.Indices, mesh.Normals);
        return new MeshData(
            mesh.Name, positions, normals, mesh.Uvs, mesh.Colors,
            mesh.Indices, mesh.TextureName, mesh.BlendShapes);
    }

    public static HeadModel Apply(HeadModel model, IReadOnlyList<ExpressionWeight> expressions)
    {
        if (expressions.Count == 0) return model;
        Validate(model, expressions);
        return new HeadModel(
            model.Name,
            model.Meshes.Select(m => Apply(m, expressions)).ToArray(),
            model.Textures,
            model.ParametersJson);
    }

    /// <summary>
    /// Area-weighted vertex normals. Vertices that no triangle uses, or
    /// whose triangles have all collapsed, keep their previous normal
    /// rather than becoming a black hole in the shading.
    /// </summary>
    public static float[] RecomputeNormals(float[] positions, int[] indices, float[]? fallback = null)
    {
        var accumulated = new double[positions.Length];
        for (var t = 0; t + 2 < indices.Length; t += 3)
        {
            int a = indices[t] * 3, b = indices[t + 1] * 3, c = indices[t + 2] * 3;
            if (a < 0 || b < 0 || c < 0 ||
                a + 2 >= positions.Length || b + 2 >= positions.Length || c + 2 >= positions.Length)
                continue;
            double abx = positions[b] - positions[a];
            double aby = positions[b + 1] - positions[a + 1];
            double abz = positions[b + 2] - positions[a + 2];
            double acx = positions[c] - positions[a];
            double acy = positions[c + 1] - positions[a + 1];
            double acz = positions[c + 2] - positions[a + 2];
            var nx = aby * acz - abz * acy;
            var ny = abz * acx - abx * acz;
            var nz = abx * acy - aby * acx;
            foreach (var i in new[] { a, b, c })
            {
                accumulated[i] += nx;
                accumulated[i + 1] += ny;
                accumulated[i + 2] += nz;
            }
        }

        var normals = new float[positions.Length];
        for (var i = 0; i < positions.Length; i += 3)
        {
            var length = Math.Sqrt(
                accumulated[i] * accumulated[i] +
                accumulated[i + 1] * accumulated[i + 1] +
                accumulated[i + 2] * accumulated[i + 2]);
            if (length < 1e-14)
            {
                normals[i] = fallback is { Length: > 0 } && i < fallback.Length ? fallback[i] : 0f;
                normals[i + 1] = fallback is not null && i + 1 < fallback.Length ? fallback[i + 1] : 0f;
                normals[i + 2] = fallback is not null && i + 2 < fallback.Length ? fallback[i + 2] : 1f;
            }
            else
            {
                normals[i] = (float)(accumulated[i] / length);
                normals[i + 1] = (float)(accumulated[i + 1] / length);
                normals[i + 2] = (float)(accumulated[i + 2] / length);
            }
        }
        return normals;
    }
}
