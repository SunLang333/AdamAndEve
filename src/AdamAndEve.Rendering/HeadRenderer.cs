using AdamAndEve.Core;

namespace AdamAndEve.Rendering;

/// <summary>
/// A software portrait renderer, built because the project takes no
/// external packages and because a head generator is only as honest as
/// the pictures you judge it by.
///
/// The previous prototype of this idea died of nobody looking at the
/// faces, so this renderer is deliberately a small studio rather than
/// a debug view: a long portrait lens, three lights with the key
/// casting a soft shadow, wrapped diffuse so skin does not cut to
/// black, a catchlight in the eyes, seamless paper behind the head,
/// and supersampling. None of that flatters the geometry — a lumpy
/// cheek still looks lumpy — but it means the lumps you see belong to
/// the model and not to a wide lens or a missing shadow.
///
/// Everything shades in linear light with perspective-correct
/// interpolation, per-pixel normals, trilinear textures and vertex
/// colour multiplied in. Output is sRGB with a highlight rolloff that
/// leaves mid-tones untouched.
/// </summary>
public static class HeadRenderer
{
    public static RgbaImage Render(HeadModel model, RenderOptions options)
    {
        if (options.Width <= 0 || options.Height <= 0)
            throw new ArgumentOutOfRangeException(nameof(options), "render size must be positive");
        var supersampling = Math.Clamp(options.Supersampling, 1, 4);

        var posed = BlendShapes.Apply(model, options.Expressions);
        var meshes = Prepare(posed, options);
        if (meshes.Count == 0)
            throw new ArgumentException("no meshes left to render (check the hidden-mesh patterns)");

        var bounds = Bounds.Of(meshes);
        var camera = Camera.Frame(meshes, bounds, options);
        var lights = Lighting.Studio(camera);
        var shadow = options.Shadows
            ? ShadowMap.Build(meshes, bounds, lights[0].DirectionToLight)
            : null;

        var width = options.Width * supersampling;
        var height = options.Height * supersampling;
        var frame = new Frame(width, height);
        if (options.Backdrop != Backdrop.Transparent)
            Backdrops.Paint(frame, options.Backdrop);

        var triangles = Project(meshes, camera, width, height, options);
        Rasterise(triangles, meshes, frame, camera, lights, shadow);

        return frame.Resolve(options.Width, options.Height, supersampling, options.Exposure);
    }

    // ------------------------------------------------------------------
    // Scene preparation
    // ------------------------------------------------------------------

    internal sealed class PreparedMesh
    {
        public required MeshData Mesh { get; init; }
        public required SurfaceMaterial Material { get; init; }
        public required MipTexture? Texture { get; init; }
        public required float[] Normals { get; init; }

        /// <summary>Vertex colours converted to linear light once, up
        /// front, instead of per pixel.</summary>
        public required float[] LinearColours { get; init; }

        public bool DoubleSided { get; init; }

        public V3 Position(int vertex)
        {
            var i = vertex * 3;
            return new V3(Mesh.Positions[i], Mesh.Positions[i + 1], Mesh.Positions[i + 2]);
        }

        public V3 Normal(int vertex)
        {
            var i = vertex * 3;
            return i + 2 < Normals.Length
                ? new V3(Normals[i], Normals[i + 1], Normals[i + 2])
                : new V3(0, 0, 1);
        }

        public (double U, double V) Uv(int vertex)
        {
            var i = vertex * 2;
            return i + 1 < Mesh.Uvs.Length ? (Mesh.Uvs[i], Mesh.Uvs[i + 1]) : (0.0, 0.0);
        }

        public Rgb Colour(int vertex)
        {
            var i = vertex * 3;
            return i + 2 < LinearColours.Length
                ? new Rgb(LinearColours[i], LinearColours[i + 1], LinearColours[i + 2])
                : Rgb.White;
        }
    }

    private static List<PreparedMesh> Prepare(HeadModel model, RenderOptions options)
    {
        var textures = new Dictionary<string, MipTexture>(StringComparer.OrdinalIgnoreCase);
        foreach (var texture in model.Textures)
            textures[texture.Name] = new MipTexture(texture, options.AlbedoIsLinear);

        var prepared = new List<PreparedMesh>();
        foreach (var mesh in model.Meshes)
        {
            if (mesh.Positions.Length < 9 || mesh.Indices.Length < 3) continue;
            if (options.HiddenMeshPatterns.Any(p =>
                    p.Length > 0 && mesh.Name.Contains(p, StringComparison.OrdinalIgnoreCase)))
                continue;

            var material = SurfaceMaterial.ForMeshName(mesh.Name);
            var normals = mesh.Normals.Length >= mesh.Positions.Length
                ? mesh.Normals
                : BlendShapes.RecomputeNormals(mesh.Positions, mesh.Indices);

            var colours = new float[mesh.Colors.Length];
            for (var i = 0; i < colours.Length; i++)
                colours[i] = options.Clay
                    ? (float)Colour.SrgbToLinear(new[] { 0.78, 0.72, 0.67 }[i % 3])
                    : options.AlbedoIsLinear
                        ? mesh.Colors[i]
                        : (float)Colour.SrgbToLinear(mesh.Colors[i]);

            prepared.Add(new PreparedMesh
            {
                Mesh = mesh,
                Material = options.Clay ? SurfaceMaterial.Skin with { DoubleSided = material.DoubleSided, SpecularStrength = 0.03 } : material,
                Texture = !options.Clay && mesh.TextureName.Length > 0 &&
                          textures.TryGetValue(mesh.TextureName, out var texture)
                    ? texture
                    : null,
                Normals = normals,
                LinearColours = colours,
                DoubleSided = options.ForceDoubleSided || material.DoubleSided,
            });
        }
        return prepared;
    }

    internal readonly record struct Bounds(V3 Min, V3 Max)
    {
        public V3 Centre => (Min + Max) * 0.5;
        public V3 Size => Max - Min;
        public double Radius => Size.Length * 0.5;

        public static Bounds Of(IReadOnlyList<PreparedMesh> meshes)
        {
            var min = new V3(double.MaxValue, double.MaxValue, double.MaxValue);
            var max = new V3(double.MinValue, double.MinValue, double.MinValue);
            foreach (var mesh in meshes)
            {
                var p = mesh.Mesh.Positions;
                for (var i = 0; i + 2 < p.Length; i += 3)
                {
                    if (!float.IsFinite(p[i]) || !float.IsFinite(p[i + 1]) || !float.IsFinite(p[i + 2]))
                        continue;
                    min = new V3(Math.Min(min.X, p[i]), Math.Min(min.Y, p[i + 1]), Math.Min(min.Z, p[i + 2]));
                    max = new V3(Math.Max(max.X, p[i]), Math.Max(max.Y, p[i + 1]), Math.Max(max.Z, p[i + 2]));
                }
            }
            if (min.X > max.X) throw new ArgumentException("the model has no finite vertices");
            return new Bounds(min, max);
        }
    }

    // ------------------------------------------------------------------
    // Camera
    // ------------------------------------------------------------------

    internal sealed class Camera
    {
        public required V3 Position { get; init; }
        public required V3 Right { get; init; }
        public required V3 Up { get; init; }
        public required V3 Forward { get; init; }
        public required double TanHalfFieldOfView { get; init; }

        public static Camera Frame(IReadOnlyList<PreparedMesh> meshes, Bounds bounds, RenderOptions options)
        {
            var azimuth = options.AzimuthDegrees * Math.PI / 180.0;
            var elevation = options.ElevationDegrees * Math.PI / 180.0;
            var direction = new V3(
                Math.Sin(azimuth) * Math.Cos(elevation),
                Math.Sin(elevation),
                Math.Cos(azimuth) * Math.Cos(elevation));
            var tanHalf = Math.Tan(Math.Clamp(options.FieldOfViewDegrees, 4, 90) * Math.PI / 360.0);
            var aspect = (double)options.Width / options.Height;

            var samples = SampleVertices(meshes);
            V3 aim;
            double distance;
            if (options.Framing == FramingMode.Canonical)
            {
                // The canonical portrait: aimed a little above the chin,
                // centred on the head's depth, same distance for every
                // person. The two rescues below only fire if the core's
                // origin convention has genuinely moved — a 7 cm shift
                // is not a big head, it is a different coordinate system,
                // and framing empty air would help nobody.
                // Long hair and a bust move the bounds centre a long
                // way from the face, so the canonical aim is simply
                // trusted: the core's origin convention is fixed.
                var y = options.AimHeightMetres;
                var x = Math.Abs(bounds.Centre.X) > 0.05 ? bounds.Centre.X : 0.0;
                // A profile is a picture of a face with hair behind it,
                // not a picture of a hair mass with a face escaping at
                // the edge. Aiming at the bounds centre and then letting
                // the sides crop by 30% gave exactly the second thing
                // for long hair, because the hair is most of the depth.
                // Profile-ish cameras therefore aim partway toward the
                // face and may only crop a little, so the pull-back
                // keeps nose and hair in the same frame. Front and
                // three-quarter framing don't change.
                var profile = Math.Clamp((Math.Abs(Math.Sin(azimuth)) - 0.7) / 0.3, 0, 1);
                var aimZ = bounds.Centre.Z + profile * 0.16 * bounds.Size.Z;
                aim = new V3(x, y, aimZ);
                distance = options.FramedHeightMetres * 0.5 / tanHalf;
                var sideLimit = 1.30 - profile * 0.22;
                // The crown and the sides must stay in frame, but the
                // bottom may crop: long hair running out of the bottom of
                // a portrait is normal photography, whereas pulling back
                // until the hair ends would photograph that person from
                // further away than everyone else on the sheet.
                distance = Adjust(samples, aim, direction, tanHalf, aspect, distance,
                    limit: 0.985, onlyPullBack: true, bottomLimit: 3.2, sideLimit: sideLimit);
            }
            else
            {
                aim = bounds.Centre;
                distance = Math.Max(bounds.Size.Y, 0.05) * 0.62 / tanHalf;
                distance = Adjust(samples, aim, direction, tanHalf, aspect, distance,
                    limit: 0.90, onlyPullBack: false);
            }

            var position = aim + direction * distance;
            var forward = (aim - position).Normalised;
            var right = V3.Cross(forward, new V3(0, 1, 0));
            if (right.LengthSquared < 1e-9) right = new V3(1, 0, 0);
            right = right.Normalised;
            return new Camera
            {
                Position = position,
                Right = right,
                Up = V3.Cross(right, forward),
                Forward = forward,
                TanHalfFieldOfView = tanHalf,
            };
        }

        private static List<V3> SampleVertices(IReadOnlyList<PreparedMesh> meshes)
        {
            var total = meshes.Sum(m => m.Mesh.Positions.Length / 3);
            var stride = Math.Max(1, total / 6000);
            var samples = new List<V3>(6000 + meshes.Count);
            var counter = 0;
            foreach (var mesh in meshes)
            {
                var count = mesh.Mesh.Positions.Length / 3;
                for (var i = 0; i < count; i++)
                {
                    if (counter++ % stride != 0 && i != count - 1) continue;
                    var point = mesh.Position(i);
                    if (double.IsFinite(point.X) && double.IsFinite(point.Y) && double.IsFinite(point.Z))
                        samples.Add(point);
                }
            }
            return samples;
        }

        /// <summary>
        /// Move the camera until the model's vertices sit inside
        /// <paramref name="limit"/> of the frame. Perspective makes this
        /// slightly non-linear, so it iterates; three passes land well
        /// inside a pixel. Vertices rather than bounding-box corners,
        /// because the corners of a head's box are empty air and fitting
        /// them would shrink every portrait for no reason.
        /// </summary>
        private static double Adjust(
            IReadOnlyList<V3> samples, V3 aim, V3 direction, double tanHalf, double aspect,
            double distance, double limit, bool onlyPullBack, double? bottomLimit = null, double? sideLimit = null)
        {

            for (var pass = 0; pass < 4; pass++)
            {
                var position = aim + direction * distance;
                var forward = -direction;
                var right = V3.Cross(forward, new V3(0, 1, 0));
                right = right.LengthSquared < 1e-9 ? new V3(1, 0, 0) : right.Normalised;
                var up = V3.Cross(right, forward);

                var worst = 0.0;
                foreach (var sample in samples)
                {
                    var d = sample - position;
                    var z = V3.Dot(d, forward);
                    if (z <= 0.02) { worst = 4.0; continue; }
                    var y = V3.Dot(d, up) / (z * tanHalf);
                    var ndcY = y >= 0 ? y : -y * limit / (bottomLimit ?? limit);
                    // Shoulders and long hair may crop at the sides, the
                    // way they do in a real portrait; only the crown
                    // has to stay in frame.
                    var ndcX = Math.Abs(V3.Dot(d, right) / (z * tanHalf * aspect))
                               * limit / (sideLimit ?? limit);
                    worst = Math.Max(worst, Math.Max(ndcX, ndcY));
                }
                if (worst <= 0) break;
                var factor = worst / limit;
                if (onlyPullBack && factor <= 1.0) break;
                if (Math.Abs(factor - 1.0) < 0.002) break;
                distance *= factor;
            }
            return Math.Clamp(distance, 0.15, 12.0);
        }

        /// <summary>World point to view space: x right, y up, z in front
        /// of the lens.</summary>
        public V3 ToView(V3 world)
        {
            var d = world - Position;
            return new V3(V3.Dot(d, Right), V3.Dot(d, Up), V3.Dot(d, Forward));
        }
    }

    // ------------------------------------------------------------------
    // Projection and rasterisation
    // ------------------------------------------------------------------

    private readonly record struct ScreenVertex(
        double X, double Y, double InvZ,
        V3 WorldOverZ, V3 NormalOverZ,
        double UOverZ, double VOverZ, Rgb ColourOverZ);

    private readonly record struct Triangle(
        int MeshIndex, double MipLevel,
        ScreenVertex A, ScreenVertex B, ScreenVertex C);

    private static List<Triangle> Project(
        IReadOnlyList<PreparedMesh> meshes, Camera camera, int width, int height,
        RenderOptions options)
    {
        var focal = height * 0.5 / camera.TanHalfFieldOfView;
        var triangles = new List<Triangle>();

        for (var meshIndex = 0; meshIndex < meshes.Count; meshIndex++)
        {
            var prepared = meshes[meshIndex];
            var mesh = prepared.Mesh;
            var vertexCount = mesh.Positions.Length / 3;

            // Project each vertex once; triangles share them.
            var view = new V3[vertexCount];
            var screen = new (double X, double Y)[vertexCount];
            for (var i = 0; i < vertexCount; i++)
            {
                view[i] = camera.ToView(prepared.Position(i));
                var z = Math.Max(view[i].Z, 1e-6);
                screen[i] = (width * 0.5 + view[i].X * focal / z,
                             height * 0.5 - view[i].Y * focal / z);
            }

            for (var t = 0; t + 2 < mesh.Indices.Length; t += 3)
            {
                int ia = mesh.Indices[t], ib = mesh.Indices[t + 1], ic = mesh.Indices[t + 2];
                if ((uint)ia >= (uint)vertexCount || (uint)ib >= (uint)vertexCount ||
                    (uint)ic >= (uint)vertexCount)
                    continue;
                // The lens is a metre away from a 20 cm head, so nothing
                // legitimately crosses the near plane; a triangle that
                // does is corrupt data and dropping it beats clipping it
                // into a screen-filling smear.
                if (view[ia].Z < 0.05 || view[ib].Z < 0.05 || view[ic].Z < 0.05) continue;

                var (ax, ay) = screen[ia];
                var (bx, by) = screen[ib];
                var (cx, cy) = screen[ic];
                var area2 = (bx - ax) * (cy - ay) - (by - ay) * (cx - ax);
                if (Math.Abs(area2) < 1e-9) continue;

                // The core winds triangles counter-clockwise seen from
                // outside. Screen y runs downward, which flips the sign,
                // so a front face has negative signed area here.
                var frontFacing = area2 < 0;
                if (!frontFacing && !prepared.DoubleSided) continue;
                var normalSign = frontFacing ? 1.0 : -1.0;

                ScreenVertex Make(int index)
                {
                    var z = view[index].Z;
                    var (u, v) = prepared.Uv(index);
                    return new ScreenVertex(
                        screen[index].X, screen[index].Y, 1.0 / z,
                        prepared.Position(index) / z,
                        prepared.Normal(index) * (normalSign / z),
                        u / z, v / z,
                        prepared.Colour(index) * (1.0 / z));
                }

                var mip = 0.0;
                if (prepared.Texture is { } texture)
                {
                    var (ua, va) = prepared.Uv(ia);
                    var (ub, vb) = prepared.Uv(ib);
                    var (uc, vc) = prepared.Uv(ic);
                    var uvArea = Math.Abs((ub - ua) * (vc - va) - (vb - va) * (uc - ua));
                    var texelArea = uvArea * texture.Width * texture.Height;
                    var screenArea = Math.Abs(area2);
                    if (texelArea > 0 && screenArea > 0)
                        // A third of a level of negative bias: supersampling
                        // already handles the worst aliasing, and the extra
                        // bite keeps skin detail from going waxy.
                        mip = Math.Clamp(0.5 * Math.Log2(texelArea / screenArea) - 0.33,
                            0, texture.LevelCount - 1);
                }

                triangles.Add(new Triangle(meshIndex, mip, Make(ia), Make(ib), Make(ic)));
            }
        }
        return triangles;
    }

    private static void Rasterise(
        List<Triangle> triangles, IReadOnlyList<PreparedMesh> meshes, Frame frame,
        Camera camera, Lighting.Light[] lights, ShadowMap? shadow)
    {
        // Bin triangles into horizontal bands so the bands can rasterise
        // in parallel without ever touching the same pixel. A contact
        // sheet is a dozen supersampled portraits, and this is the
        // difference between a coffee break and a glance.
        const int bandHeight = 48;
        var bandCount = (frame.Height + bandHeight - 1) / bandHeight;
        var bands = new List<int>[bandCount];
        for (var i = 0; i < bandCount; i++) bands[i] = new List<int>();
        for (var i = 0; i < triangles.Count; i++)
        {
            var triangle = triangles[i];
            var minY = Math.Min(triangle.A.Y, Math.Min(triangle.B.Y, triangle.C.Y));
            var maxY = Math.Max(triangle.A.Y, Math.Max(triangle.B.Y, triangle.C.Y));
            var first = Math.Clamp((int)Math.Floor(minY) / bandHeight, 0, bandCount - 1);
            var last = Math.Clamp((int)Math.Floor(maxY) / bandHeight, 0, bandCount - 1);
            for (var band = first; band <= last; band++) bands[band].Add(i);
        }

        Parallel.For(0, bandCount, band =>
        {
            var yLimit0 = band * bandHeight;
            var yLimit1 = Math.Min(yLimit0 + bandHeight, frame.Height);
            foreach (var index in bands[band])
            {
                var triangle = triangles[index];
                RasteriseTriangle(triangle, meshes[triangle.MeshIndex], frame,
                    camera, lights, shadow, yLimit0, yLimit1);
            }
        });
    }

    private static void RasteriseTriangle(
        Triangle triangle, PreparedMesh prepared, Frame frame, Camera camera,
        Lighting.Light[] lights, ShadowMap? shadow, int yLimit0, int yLimit1)
    {
        var a = triangle.A;
        var b = triangle.B;
        var c = triangle.C;
        var area2 = (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
        if (Math.Abs(area2) < 1e-12) return;
        var inverseArea = 1.0 / area2;

        var x0 = Math.Max((int)Math.Floor(Math.Min(a.X, Math.Min(b.X, c.X))), 0);
        var x1 = Math.Min((int)Math.Ceiling(Math.Max(a.X, Math.Max(b.X, c.X))), frame.Width - 1);
        var y0 = Math.Max((int)Math.Floor(Math.Min(a.Y, Math.Min(b.Y, c.Y))), yLimit0);
        var y1 = Math.Min((int)Math.Ceiling(Math.Max(a.Y, Math.Max(b.Y, c.Y))), yLimit1 - 1);

        for (var y = y0; y <= y1; y++)
        {
            var py = y + 0.5;
            for (var x = x0; x <= x1; x++)
            {
                var px = x + 0.5;
                // Barycentric weights from edge functions, sign-agnostic
                // so double-sided shells need no winding fix-up.
                var wa = ((b.X - px) * (c.Y - py) - (b.Y - py) * (c.X - px)) * inverseArea;
                var wb = ((c.X - px) * (a.Y - py) - (c.Y - py) * (a.X - px)) * inverseArea;
                var wc = 1.0 - wa - wb;
                if (wa < 0 || wb < 0 || wc < 0) continue;

                var invZ = wa * a.InvZ + wb * b.InvZ + wc * c.InvZ;
                var pixel = y * frame.Width + x;
                if (invZ <= frame.Depth[pixel]) continue;

                var z = 1.0 / invZ;
                var world = (a.WorldOverZ * wa + b.WorldOverZ * wb + c.WorldOverZ * wc) * z;
                var normal = (a.NormalOverZ * wa + b.NormalOverZ * wb + c.NormalOverZ * wc) * z;
                if (normal.LengthSquared < 1e-12) continue;
                normal = normal.Normalised;

                var albedo = (a.ColourOverZ * wa + b.ColourOverZ * wb + c.ColourOverZ * wc) * z;
                if (prepared.Texture is { } texture)
                {
                    var u = (wa * a.UOverZ + wb * b.UOverZ + wc * c.UOverZ) * z;
                    var v = (wa * a.VOverZ + wb * b.VOverZ + wc * c.VOverZ) * z;
                    var (texel, alpha) = texture.Sample(u, v, triangle.MipLevel);
                    // Cut-out, not blending: hair cards and lashes want a
                    // crisp edge, and supersampling gives that edge its
                    // partial coverage back at resolve time. Discarding
                    // before the depth write is what lets the skin behind
                    // a gap in the hair still show through.
                    if (texture.HasAlpha && alpha < 0.45) continue;
                    albedo *= texel;
                }

                frame.Depth[pixel] = invZ;
                var shaded = Lighting.Shade(world, normal, albedo, prepared.Material,
                    camera.Position, lights, shadow);
                frame.Set(pixel, shaded, 1.0);
            }
        }
    }

    // ------------------------------------------------------------------
    // Frame buffer
    // ------------------------------------------------------------------

    internal sealed class Frame
    {
        public int Width { get; }
        public int Height { get; }
        public float[] Rgba { get; }
        public double[] Depth { get; }

        public Frame(int width, int height)
        {
            Width = width;
            Height = height;
            Rgba = new float[width * height * 4];
            Depth = new double[width * height];
        }

        public void Set(int pixel, Rgb colour, double alpha)
        {
            var i = pixel * 4;
            Rgba[i] = (float)colour.R;
            Rgba[i + 1] = (float)colour.G;
            Rgba[i + 2] = (float)colour.B;
            Rgba[i + 3] = (float)alpha;
        }

        /// <summary>
        /// Box-filter the supersamples down in linear light, then expose,
        /// roll off the highlights, and encode sRGB. Filtering after the
        /// sRGB encode instead would darken every silhouette edge, which
        /// shows up immediately as a dirty outline around the hair.
        /// </summary>
        public RgbaImage Resolve(int width, int height, int factor, double exposure)
        {
            var image = new RgbaImage(width, height);
            Parallel.For(0, height, y =>
            {
                for (var x = 0; x < width; x++)
                {
                    double r = 0, g = 0, b = 0, alpha = 0;
                    var count = 0;
                    for (var sy = y * factor; sy < Math.Min((y + 1) * factor, Height); sy++)
                    for (var sx = x * factor; sx < Math.Min((x + 1) * factor, Width); sx++)
                    {
                        var i = (sy * Width + sx) * 4;
                        // Colour is stored premultiplied by coverage in
                        // effect, since uncovered samples are black, so a
                        // plain average is the correct filter.
                        r += Rgba[i];
                        g += Rgba[i + 1];
                        b += Rgba[i + 2];
                        alpha += Rgba[i + 3];
                        count++;
                    }
                    r /= count; g /= count; b /= count; alpha /= count;
                    if (alpha > 1e-6 && alpha < 0.999)
                    {
                        // Back to straight alpha for the PNG.
                        r /= alpha; g /= alpha; b /= alpha;
                    }
                    var d = (y * width + x) * 4;
                    image.Pixels[d] = Colour.ToByte(r * exposure);
                    image.Pixels[d + 1] = Colour.ToByte(g * exposure);
                    image.Pixels[d + 2] = Colour.ToByte(b * exposure);
                    image.Pixels[d + 3] = (byte)Math.Clamp(Math.Round(alpha * 255), 0, 255);
                }
            });
            return image;
        }
    }
}
