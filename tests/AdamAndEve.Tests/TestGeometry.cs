using AdamAndEve.Core;

namespace AdamAndEve.Tests;

/// <summary>
/// Geometry whose correct answer is known before the renderer touches
/// it. These exist so a renderer bug and a generator bug can't cancel
/// each other out: if the triangle facing the camera disappears, the
/// culling is backwards, whatever the heads happen to look like today.
/// </summary>
internal static class TestGeometry
{
    /// <summary>
    /// One big triangle in the z = 0 plane, centred where the canonical
    /// camera aims. With <paramref name="counterClockwiseFromFront"/>
    /// set it follows the core's convention and must be visible from the
    /// front; reversed, correct backface culling must remove it entirely.
    /// </summary>
    public static HeadModel Triangle(bool counterClockwiseFromFront)
    {
        var positions = new float[]
        {
            -0.09f, 0.00f, 0f,
             0.09f, 0.00f, 0f,
             0.00f, 0.19f, 0f,
        };
        var indices = counterClockwiseFromFront
            ? new[] { 0, 1, 2 }   // counter-clockwise seen from +Z
            : new[] { 0, 2, 1 };
        var normal = counterClockwiseFromFront ? 1f : -1f;
        var mesh = new MeshData(
            "head", positions,
            new[] { 0f, 0f, normal, 0f, 0f, normal, 0f, 0f, normal },
            new[] { 0f, 0f, 1f, 0f, 0.5f, 1f },
            new[] { 0.8f, 0.3f, 0.2f, 0.8f, 0.3f, 0.2f, 0.8f, 0.3f, 0.2f },
            indices, "", Array.Empty<BlendShape>());
        return new HeadModel("triangle", new[] { mesh }, Array.Empty<TextureData>(), "{}");
    }

    /// <summary>
    /// A textured ellipsoid about the size of a head, with a bump where a
    /// nose would be so the key light has something to cast a shadow
    /// from. The texture is a checker of two known colours, which makes
    /// UV orientation checkable: v = 1 is the top row of the image, so
    /// the colour painted in the top half must appear on the crown.
    /// </summary>
    public static HeadModel Ellipsoid()
    {
        const int rings = 64, columns = 96;
        var positions = new List<float>();
        var normals = new List<float>();
        var uvs = new List<float>();
        var colours = new List<float>();

        for (var ring = 0; ring <= rings; ring++)
        {
            var v = ring / (double)rings;
            var theta = v * Math.PI;                    // 0 at the crown
            for (var column = 0; column <= columns; column++)
            {
                var u = column / (double)columns;
                var phi = (u - 0.5) * 2 * Math.PI;      // 0 facing the camera
                var x = 0.078 * Math.Sin(theta) * Math.Sin(phi);
                var y = 0.095 + 0.125 * Math.Cos(theta);
                var z = 0.095 * Math.Sin(theta) * Math.Cos(phi);

                // A nose-ish bump on the front, a little below centre.
                var bump = 0.028 * Math.Exp(
                    -(Math.Pow(phi / 0.22, 2) + Math.Pow((y - 0.075) / 0.035, 2)));
                z += bump * Math.Max(Math.Cos(phi), 0);

                positions.AddRange(new[] { (float)x, (float)y, (float)z });
                normals.AddRange(new float[] { 0, 0, 1 });   // replaced below
                uvs.AddRange(new[] { (float)u, (float)(1 - v) });
                colours.AddRange(new float[] { 1, 1, 1 });
            }
        }

        var indices = new List<int>();
        for (var ring = 0; ring < rings; ring++)
        for (var column = 0; column < columns; column++)
        {
            var a = ring * (columns + 1) + column;
            var b = a + 1;
            var c = a + columns + 1;
            var d = c + 1;
            // Counter-clockwise seen from outside.
            indices.AddRange(new[] { a, c, b, b, c, d });
        }

        var positionArray = positions.ToArray();
        var indexArray = indices.ToArray();
        var mesh = new MeshData(
            "head", positionArray,
            AdamAndEve.Rendering.BlendShapes.RecomputeNormals(positionArray, indexArray),
            uvs.ToArray(), colours.ToArray(), indexArray, "checker",
            Array.Empty<BlendShape>());

        const int size = 256;
        var rgba = new byte[size * size * 4];
        for (var y = 0; y < size; y++)
        for (var x = 0; x < size; x++)
        {
            var i = (y * size + x) * 4;
            var top = y < size / 2;
            var check = (x / 16 + y / 16) % 2 == 0;
            var scale = check ? 1.0 : 0.82;
            // Warm above, cool below, so an upside-down texture is
            // unmistakable in a pixel sample.
            rgba[i] = (byte)((top ? 215 : 90) * scale);
            rgba[i + 1] = (byte)((top ? 170 : 130) * scale);
            rgba[i + 2] = (byte)((top ? 130 : 200) * scale);
            rgba[i + 3] = 255;
        }

        return new HeadModel("ellipsoid", new[] { mesh },
            new[] { new TextureData("checker", size, size, rgba) }, "{}");
    }
}
