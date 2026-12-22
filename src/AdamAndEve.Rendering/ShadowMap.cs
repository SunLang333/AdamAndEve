namespace AdamAndEve.Rendering;

/// <summary>
/// A shadow map from the key light, sampled with a small Poisson disk.
///
/// This is the single most valuable thing in the renderer after the
/// normals. Without it a nose is a shading gradient; with it the nose
/// lays a soft shadow across one cheek and the face acquires depth you
/// can actually judge. The map covers just the head, so 1024 texels
/// across about 40 cm gives sub-millimetre depth samples, and the disk
/// radius of a few texels turns that into the few millimetres of
/// penumbra a softbox at arm's length would produce.
///
/// Self-shadowing acne is handled with a normal offset rather than a
/// fat depth bias. Moving the sample point a millimetre and a half off
/// the surface along its own normal cures the acne where the surface
/// runs at a grazing angle to the light, while leaving contact shadows
/// — hair on forehead, eyelid on eyeball — still attached to whatever
/// casts them.
/// </summary>
internal sealed class ShadowMap
{
    private const int Size = 1024;

    private readonly float[] _depth;
    private readonly V3 _centre;
    private readonly V3 _right;
    private readonly V3 _up;
    private readonly V3 _toLight;
    private readonly double _halfExtent;

    private ShadowMap(float[] depth, V3 centre, V3 right, V3 up, V3 toLight, double halfExtent)
    {
        _depth = depth;
        _centre = centre;
        _right = right;
        _up = up;
        _toLight = toLight;
        _halfExtent = halfExtent;
    }

    // A Poisson-ish disk, radius in texels. Sixteen taps is plenty once
    // the result is supersampled as well.
    private static readonly (double X, double Y)[] Disk =
    {
        (0.0, 0.0), (2.6, 0.7), (-2.4, 1.1), (1.2, 2.7), (-0.8, -2.8),
        (3.4, -1.6), (-3.5, -1.2), (1.8, -2.0), (-1.9, 2.2), (0.6, 1.4),
        (-1.3, -0.5), (1.5, 0.9), (-0.4, 3.6), (3.0, 2.4), (-3.1, 2.9),
        (0.9, -3.7),
    };

    public static ShadowMap Build(
        IReadOnlyList<HeadRenderer.PreparedMesh> meshes,
        HeadRenderer.Bounds bounds, V3 toLight)
    {
        var forward = -toLight;
        var right = V3.Cross(forward, new V3(0, 1, 0));
        right = right.LengthSquared < 1e-9 ? new V3(1, 0, 0) : right.Normalised;
        var up = V3.Cross(right, forward);
        var centre = bounds.Centre;
        var halfExtent = Math.Max(bounds.Radius * 1.08, 0.05);

        var depth = new float[Size * Size];
        Array.Fill(depth, float.MaxValue);
        var map = new ShadowMap(depth, centre, right, up, toLight, halfExtent);

        foreach (var prepared in meshes)
        {
            // Thin cards casting onto the cap under them reads as dirt;
            // the cap itself still casts the hair's real shadow.
            if (prepared.Mesh.Name.Contains("hair")) continue;
            var mesh = prepared.Mesh;
            var vertexCount = mesh.Positions.Length / 3;
            var projected = new (double X, double Y, double Depth)[vertexCount];
            for (var i = 0; i < vertexCount; i++)
                projected[i] = map.Project(prepared.Position(i));

            for (var t = 0; t + 2 < mesh.Indices.Length; t += 3)
            {
                int ia = mesh.Indices[t], ib = mesh.Indices[t + 1], ic = mesh.Indices[t + 2];
                if ((uint)ia >= (uint)vertexCount || (uint)ib >= (uint)vertexCount ||
                    (uint)ic >= (uint)vertexCount)
                    continue;
                // No culling here. The surface nearest the light wins the
                // depth test whichever way it winds, and an open hair
                // shell has to cast from both sides.
                map.RasteriseDepth(prepared, ia, ib, ic,
                    projected[ia], projected[ib], projected[ic]);
            }
        }
        return map;
    }

    private (double X, double Y, double Depth) Project(V3 world)
    {
        var d = world - _centre;
        var u = V3.Dot(d, _right) / _halfExtent;
        var v = V3.Dot(d, _up) / _halfExtent;
        // Smaller is nearer the light.
        return ((u * 0.5 + 0.5) * Size, (0.5 - v * 0.5) * Size, -V3.Dot(d, _toLight));
    }

    private void RasteriseDepth(
        HeadRenderer.PreparedMesh prepared, int ia, int ib, int ic,
        (double X, double Y, double Depth) a,
        (double X, double Y, double Depth) b,
        (double X, double Y, double Depth) c)
    {
        var area2 = (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
        if (Math.Abs(area2) < 1e-12) return;
        var inverseArea = 1.0 / area2;

        var x0 = Math.Max((int)Math.Floor(Math.Min(a.X, Math.Min(b.X, c.X))), 0);
        var x1 = Math.Min((int)Math.Ceiling(Math.Max(a.X, Math.Max(b.X, c.X))), Size - 1);
        var y0 = Math.Max((int)Math.Floor(Math.Min(a.Y, Math.Min(b.Y, c.Y))), 0);
        var y1 = Math.Min((int)Math.Ceiling(Math.Max(a.Y, Math.Max(b.Y, c.Y))), Size - 1);

        var cutout = prepared.Texture is { HasAlpha: true } ? prepared.Texture : null;
        var (ua, va) = cutout is null ? (0.0, 0.0) : prepared.Uv(ia);
        var (ub, vb) = cutout is null ? (0.0, 0.0) : prepared.Uv(ib);
        var (uc, vc) = cutout is null ? (0.0, 0.0) : prepared.Uv(ic);

        for (var y = y0; y <= y1; y++)
        {
            var py = y + 0.5;
            for (var x = x0; x <= x1; x++)
            {
                var px = x + 0.5;
                var wa = ((b.X - px) * (c.Y - py) - (b.Y - py) * (c.X - px)) * inverseArea;
                var wb = ((c.X - px) * (a.Y - py) - (c.Y - py) * (a.X - px)) * inverseArea;
                var wc = 1.0 - wa - wb;
                if (wa < 0 || wb < 0 || wc < 0) continue;

                // A gap in cut-out hair must not cast a solid shadow on
                // the forehead behind it.
                if (cutout is not null)
                {
                    var u = wa * ua + wb * ub + wc * uc;
                    var v = wa * va + wb * vb + wc * vc;
                    if (cutout.Sample(u, v, 1.0).Alpha < 0.45) continue;
                }

                var depth = (float)(wa * a.Depth + wb * b.Depth + wc * c.Depth);
                var i = y * Size + x;
                if (depth < _depth[i]) _depth[i] = depth;
            }
        }
    }

    /// <summary>How much of the key light reaches this point, 0 to 1.</summary>
    public double Visibility(V3 position, V3 normal)
    {
        // A millimetre and a half off the surface, plus a small depth
        // bias for the texels the offset cannot save.
        var sample = position + normal * 0.0015;
        var (x, y, depth) = Project(sample);
        const double bias = 0.0005;

        var lit = 0;
        foreach (var (dx, dy) in Disk)
        {
            var tx = (int)Math.Floor(x + dx);
            var ty = (int)Math.Floor(y + dy);
            if ((uint)tx >= Size || (uint)ty >= Size)
            {
                lit++; // Outside the map is outside the head, so lit.
                continue;
            }
            if (depth <= _depth[ty * Size + tx] + bias) lit++;
        }
        return (double)lit / Disk.Length;
    }
}
