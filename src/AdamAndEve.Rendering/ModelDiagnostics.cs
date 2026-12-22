using AdamAndEve.Core;

namespace AdamAndEve.Rendering;

/// <summary>
/// Checks that catch a broken model before someone spends an evening
/// blaming the lighting.
///
/// This exists because of a real incident. The core's lofted meshes
/// wound clockwise seen from outside, against its own documented
/// convention, and the symptom in a portrait was not "the winding is
/// backwards" — it was a head in uniform dark brown with its skin
/// texture apparently blurred to a flat colour. Correct backface
/// culling had removed the face, so the camera was looking at the
/// inside of the back of the skull: the shadow map quite correctly put
/// that surface in the shadow of the face in front of it, and the back
/// of a head has no lips or stubble to show. Both bugs were reported
/// against the renderer before anyone measured a signed volume.
///
/// The renderer deliberately does not repair winding on its own.
/// Silently flipping meshes would make the portrait look right while
/// the OBJ export and the Godot adapter stayed inside out, which is a
/// worse place to be than an ugly render and a clear warning.
/// </summary>
public static class ModelDiagnostics
{
    /// <summary>
    /// Meshes that are almost certainly inside out: their signed volume
    /// is negative, and large enough relative to their bounding box that
    /// they're closed solids rather than open shells, for which signed
    /// volume means very little.
    /// </summary>
    public static IReadOnlyList<string> InsideOutMeshes(HeadModel model)
    {
        var insideOut = new List<string>();
        foreach (var mesh in model.Meshes)
        {
            var volume = SignedVolume(mesh);
            if (volume >= 0) continue;
            var box = BoundingBoxVolume(mesh);
            if (box > 0 && Math.Abs(volume) > 0.08 * box)
                insideOut.Add(mesh.Name);
        }
        return insideOut;
    }

    /// <summary>A warning worth printing, or null when the model is
    /// wound the way the core promises.</summary>
    public static string? WindingWarning(HeadModel model)
    {
        var insideOut = InsideOutMeshes(model);
        if (insideOut.Count == 0) return null;
        return $"warning: {string.Join(", ", insideOut)} " +
               $"{(insideOut.Count == 1 ? "is" : "are")} wound inside out " +
               "(negative signed volume). The core promises counter-clockwise " +
               "triangles seen from outside, so correct culling will show the " +
               "inside of the far surface - dark, and without the face's texture " +
               "detail. Fix the winding in the core; --double-sided is a " +
               "workaround for looking at the geometry in the meantime.";
    }

    /// <summary>
    /// Signed volume enclosed by a mesh. Positive when triangles wind
    /// counter-clockwise seen from outside, which is the convention the
    /// core documents and the renderer culls against.
    /// </summary>
    public static double SignedVolume(MeshData mesh)
    {
        var p = mesh.Positions;
        var volume = 0.0;
        for (var t = 0; t + 2 < mesh.Indices.Length; t += 3)
        {
            int a = mesh.Indices[t] * 3, b = mesh.Indices[t + 1] * 3, c = mesh.Indices[t + 2] * 3;
            if (a < 0 || b < 0 || c < 0 ||
                a + 2 >= p.Length || b + 2 >= p.Length || c + 2 >= p.Length)
                continue;
            volume += (p[a] * (p[b + 1] * p[c + 2] - p[b + 2] * p[c + 1]) -
                       p[a + 1] * (p[b] * p[c + 2] - p[b + 2] * p[c]) +
                       p[a + 2] * (p[b] * p[c + 1] - p[b + 1] * p[c])) / 6.0;
        }
        return volume;
    }

    private static double BoundingBoxVolume(MeshData mesh)
    {
        var volume = 1.0;
        for (var axis = 0; axis < 3; axis++)
        {
            double min = double.MaxValue, max = double.MinValue;
            for (var i = axis; i < mesh.Positions.Length; i += 3)
            {
                min = Math.Min(min, mesh.Positions[i]);
                max = Math.Max(max, mesh.Positions[i]);
            }
            volume *= Math.Max(max - min, 0);
        }
        return volume;
    }
}
