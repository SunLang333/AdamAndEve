using AdamAndEve.Core;
using Godot;
// The core has a Mesh module and Godot has a Mesh resource, and C# won't
// guess. Everything unqualified in this file means Godot's.
using Mesh = global::Godot.Mesh;

namespace AdamAndEve.Godot;

/// <summary>
/// Turns a <see cref="HeadModel"/> from the F# core into Godot
/// resources: one <see cref="ArrayMesh"/> with a surface per part, the
/// expressions as blend shapes, and a <see cref="StandardMaterial3D"/>
/// per surface.
///
/// One mesh rather than a node per part is the important choice.
/// Blend shape weights in Godot belong to a <see cref="MeshInstance3D"/>,
/// so a single mesh means one "smile" weight drives the head, the
/// eyelids and the brows together, which is how the core authored them.
/// The price is that every surface must declare every blend shape, so
/// parts an expression doesn't touch get their neutral positions copied
/// in as that shape. That's a little memory for a much simpler node.
///
/// Three conventions change on the way through, and each one is a
/// classic way to ship an inside-out or upside-down head:
///
/// <list type="bullet">
/// <item>Godot winds front faces clockwise; the core promises
/// counter-clockwise seen from outside, so each triangle is reversed.</item>
/// <item>Godot's UV origin is the top-left of the image, while the core
/// puts v = 1 at the top, so v flips.</item>
/// <item>Godot looks down -Z, while the core's +Z comes out of the face.
/// Coordinates are left alone here, because a head facing +Z is facing
/// a camera placed in front of it; <see cref="ProceduralHead3D"/> can
/// rotate the node if a character controller wants -Z forward.</item>
/// </list>
/// </summary>
public static class HeadModelConverter
{
    public sealed record Options
    {
        /// <summary>Mesh names to leave out, matched as substrings.
        /// Hiding hair this way rebuilds the mesh without that surface,
        /// which is cleaner than a transparent material override.</summary>
        public IReadOnlyList<string> HiddenMeshPatterns { get; init; } = Array.Empty<string>();

        /// <summary>Generate mipmaps for the painted textures. Without
        /// them the stubble and the hair strands shimmer badly as soon as
        /// the camera pulls back.</summary>
        public bool Mipmaps { get; init; } = true;
    }

    /// <summary>Every blend shape name in the model, in first-seen order.
    /// This is the order Godot will know them by.</summary>
    public static string[] BlendShapeNames(HeadModel model)
    {
        var names = new List<string>();
        foreach (var mesh in model.Meshes)
        foreach (var shape in mesh.BlendShapes)
            if (!names.Contains(shape.Name, StringComparer.OrdinalIgnoreCase))
                names.Add(shape.Name);
        return names.ToArray();
    }

    public static ArrayMesh ToArrayMesh(HeadModel model, Options? options = null)
    {
        options ??= new Options();
        var textures = model.Textures.ToDictionary(
            t => t.Name, t => ToImageTexture(t, options.Mipmaps), StringComparer.OrdinalIgnoreCase);
        var shapes = BlendShapeNames(model);

        var arrayMesh = new ArrayMesh();
        // Blend shapes must be declared before the first surface is
        // added, and the mode stays at Godot's default of relative:
        // weights are independent, so a smile and a blink can both be at
        // 1 without one stealing from the other.
        foreach (var shape in shapes) arrayMesh.AddBlendShape(new StringName(shape));

        var surface = 0;
        var bounds = new Aabb();
        var first = true;
        foreach (var mesh in model.Meshes)
        {
            if (mesh.Positions.Length < 9 || mesh.Indices.Length < 3) continue;
            if (options.HiddenMeshPatterns.Any(p =>
                    p.Length > 0 && mesh.Name.Contains(p, StringComparison.OrdinalIgnoreCase)))
                continue;

            var arrays = SurfaceArrays(mesh);
            var blendShapes = new global::Godot.Collections.Array<global::Godot.Collections.Array>();
            foreach (var shape in shapes) blendShapes.Add(BlendShapeArrays(mesh, shape));

            arrayMesh.AddSurfaceFromArrays(
                Mesh.PrimitiveType.Triangles, arrays,
                blendShapes.Count > 0 ? blendShapes : null);
            arrayMesh.SurfaceSetName(surface, mesh.Name);
            arrayMesh.SurfaceSetMaterial(surface, MaterialFor(mesh, textures, model));

            var box = Bounds(mesh);
            bounds = first ? box : bounds.Merge(box);
            first = false;
            surface++;
        }

        if (surface == 0)
            throw new ArgumentException("no meshes left to convert (check the hidden-mesh patterns)");

        // Expressions move vertices a centimetre or so outside the
        // neutral bounds, and a jaw that opens past the AABB gets culled
        // at the edge of the screen. A few centimetres of slack is
        // cheaper than recomputing bounds per shape.
        arrayMesh.CustomAabb = bounds.Grow(0.04f);
        return arrayMesh;
    }

    /// <summary>A ready-to-add mesh instance for the whole head.</summary>
    public static MeshInstance3D ToMeshInstance(HeadModel model, Options? options = null) => new()
    {
        Name = model.Name,
        Mesh = ToArrayMesh(model, options),
    };

    /// <summary>
    /// The painted texture as a Godot texture. The core's buffer starts
    /// with the top row, which is what <see cref="Image"/> expects too,
    /// so the pixels go across untouched; only the UVs flip.
    /// </summary>
    public static ImageTexture ToImageTexture(TextureData texture, bool mipmaps = true)
    {
        var image = Image.CreateFromData(
            texture.Width, texture.Height, false, Image.Format.Rgba8, texture.Rgba);
        if (mipmaps) image.GenerateMipmaps();
        return ImageTexture.CreateFromImage(image);
    }

    // ------------------------------------------------------------------
    // Surfaces
    // ------------------------------------------------------------------

    private static global::Godot.Collections.Array SurfaceArrays(MeshData mesh)
    {
        var count = mesh.Positions.Length / 3;
        var vertices = new Vector3[count];
        var normals = new Vector3[count];
        var uvs = new Vector2[count];
        var colours = new Color[count];

        for (var i = 0; i < count; i++)
        {
            vertices[i] = new Vector3(
                mesh.Positions[i * 3], mesh.Positions[i * 3 + 1], mesh.Positions[i * 3 + 2]);
            normals[i] = i * 3 + 2 < mesh.Normals.Length
                ? new Vector3(mesh.Normals[i * 3], mesh.Normals[i * 3 + 1], mesh.Normals[i * 3 + 2])
                : Vector3.Back;
            // Core v = 1 is the top of the image; Godot's v = 0 is.
            uvs[i] = i * 2 + 1 < mesh.Uvs.Length
                ? new Vector2(mesh.Uvs[i * 2], 1f - mesh.Uvs[i * 2 + 1])
                : Vector2.Zero;
            colours[i] = i * 3 + 2 < mesh.Colors.Length
                ? new Color(mesh.Colors[i * 3], mesh.Colors[i * 3 + 1], mesh.Colors[i * 3 + 2], 1f)
                : Colors.White;
        }

        var arrays = new global::Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = vertices;
        arrays[(int)Mesh.ArrayType.Normal] = normals;
        arrays[(int)Mesh.ArrayType.TexUV] = uvs;
        arrays[(int)Mesh.ArrayType.Color] = colours;
        arrays[(int)Mesh.ArrayType.Index] = ReversedIndices(mesh.Indices);
        return arrays;
    }

    /// <summary>
    /// One blend shape for one surface, as absolute deformed positions
    /// with normals recomputed from them.
    ///
    /// Godot's documentation says only that a blend shape array has the
    /// same structure as the surface arrays, with vertex, normal and
    /// tangent set if and only if the surface sets them. It doesn't say
    /// in so many words whether the vertices are positions or deltas.
    /// Importers hand it positions — the glTF importer adds morph deltas
    /// to the base before building the mesh — so this does the same, and
    /// the conversion is isolated in this one method in case a real
    /// editor proves that wrong. See README.md.
    /// </summary>
    private static global::Godot.Collections.Array BlendShapeArrays(MeshData mesh, string shapeName)
    {
        var count = mesh.Positions.Length / 3;
        var shape = mesh.BlendShapes.FirstOrDefault(
            s => s.Name.Equals(shapeName, StringComparison.OrdinalIgnoreCase));

        var positions = (float[])mesh.Positions.Clone();
        if (shape is not null)
        {
            var limit = Math.Min(positions.Length, shape.Deltas.Length);
            for (var i = 0; i < limit; i++) positions[i] += shape.Deltas[i];
        }
        var normalData = shape is null && mesh.Normals.Length >= positions.Length
            ? mesh.Normals
            : RecomputeNormals(positions, mesh.Indices, mesh.Normals);

        var vertices = new Vector3[count];
        var normals = new Vector3[count];
        for (var i = 0; i < count; i++)
        {
            vertices[i] = new Vector3(positions[i * 3], positions[i * 3 + 1], positions[i * 3 + 2]);
            normals[i] = new Vector3(normalData[i * 3], normalData[i * 3 + 1], normalData[i * 3 + 2]);
        }

        var arrays = new global::Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = vertices;
        arrays[(int)Mesh.ArrayType.Normal] = normals;
        return arrays;
    }

    private static int[] ReversedIndices(int[] indices)
    {
        var reversed = (int[])indices.Clone();
        for (var t = 0; t + 2 < reversed.Length; t += 3)
            (reversed[t + 1], reversed[t + 2]) = (reversed[t + 2], reversed[t + 1]);
        return reversed;
    }

    private static Aabb Bounds(MeshData mesh)
    {
        var min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
        var max = new Vector3(float.MinValue, float.MinValue, float.MinValue);
        for (var i = 0; i + 2 < mesh.Positions.Length; i += 3)
        {
            var point = new Vector3(mesh.Positions[i], mesh.Positions[i + 1], mesh.Positions[i + 2]);
            min = min.Min(point);
            max = max.Max(point);
        }
        return new Aabb(min, max - min);
    }

    /// <summary>Area-weighted vertex normals, matching how the core
    /// computes its own so an expression doesn't change the shading
    /// style as well as the shape.</summary>
    private static float[] RecomputeNormals(float[] positions, int[] indices, float[] fallback)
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
            for (var axis = 0; axis < 3; axis++)
                normals[i + axis] = length < 1e-14
                    ? (i + axis < fallback.Length ? fallback[i + axis] : 0f)
                    : (float)(accumulated[i + axis] / length);
        }
        return normals;
    }

    // ------------------------------------------------------------------
    // Materials
    // ------------------------------------------------------------------

    /// <summary>
    /// A material inferred from the part's name, the same way the
    /// software renderer does it and with the same intent: skin rough,
    /// hair a little glossier, eyes nearly wet so they catch a
    /// highlight. Godot's renderer will make its own decisions about
    /// lighting, but roughness is most of what separates an eyeball from
    /// a painted bead.
    /// </summary>
    private static StandardMaterial3D MaterialFor(
        MeshData mesh, IReadOnlyDictionary<string, ImageTexture> textures, HeadModel model)
    {
        var name = mesh.Name.ToLowerInvariant();
        bool Has(params string[] needles) => needles.Any(n => name.Contains(n));

        var material = new StandardMaterial3D
        {
            ResourceName = mesh.Name,
            Metallic = 0f,
            // The core writes colours a person would pick, which means
            // sRGB. Saying so stops Godot treating skin as linear light
            // and washing everybody out.
            VertexColorUseAsAlbedo = true,
            VertexColorIsSrgb = true,
            AlbedoTextureForceSrgb = true,
        };

        if (Has("eyelid", "lids")) { material.Roughness = 0.62f; material.CullMode = BaseMaterial3D.CullModeEnum.Disabled; }
        else if (Has("lash", "brow")) { material.Roughness = 0.48f; material.CullMode = BaseMaterial3D.CullModeEnum.Disabled; }
        else if (Has("eye", "iris", "cornea", "sclera")) material.Roughness = 0.07f;
        else if (Has("hair", "beard", "moustache", "mustache", "scalp"))
        {
            material.Roughness = 0.42f;
            material.CullMode = BaseMaterial3D.CullModeEnum.Disabled;
        }
        else if (Has("teeth", "tooth")) material.Roughness = 0.24f;
        else if (Has("ear", "nose", "lip", "mouth", "tongue"))
        {
            material.Roughness = 0.62f;
            material.CullMode = BaseMaterial3D.CullModeEnum.Disabled;
        }
        else material.Roughness = 0.62f;

        if (mesh.TextureName.Length > 0 && textures.TryGetValue(mesh.TextureName, out var texture))
        {
            material.AlbedoTexture = texture;
            var source = model.Textures.FirstOrDefault(
                t => t.Name.Equals(mesh.TextureName, StringComparison.OrdinalIgnoreCase));
            if (source is not null && HasTransparency(source))
            {
                // Scissor rather than blended alpha: hair cards want a
                // crisp edge and correct depth, and blended hair sorts
                // against itself into a mess.
                material.Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor;
                material.AlphaScissorThreshold = 0.45f;
            }
        }
        return material;
    }

    private static bool HasTransparency(TextureData texture)
    {
        for (var i = 3; i < texture.Rgba.Length; i += 4)
            if (texture.Rgba[i] < 250) return true;
        return false;
    }
}
