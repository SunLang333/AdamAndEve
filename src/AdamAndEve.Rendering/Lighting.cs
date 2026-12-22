namespace AdamAndEve.Rendering;

/// <summary>
/// Three-point studio lighting, defined relative to the camera so a
/// profile is lit as carefully as a front view.
///
/// The key comes from upper left-front and is the only light that casts
/// a shadow, because one shadow is what a face needs to explain itself
/// — the nose shades a cheek, the brow shades the eye socket — while
/// three shadows just make mud. The fill is cooler and weaker from the
/// right, low enough to keep the modelling the key created. The rim
/// sits behind and above on the right, and its whole job is separating
/// dark hair from a dark backdrop.
/// </summary>
internal static class Lighting
{
    internal sealed record Light(
        V3 DirectionToLight,
        Rgb Colour,
        double WrapFactor,
        double SpecularScale,
        bool CastsShadow);

    public static Light[] Studio(HeadRenderer.Camera camera)
    {
        // Directions are written in camera space (x right, y up, z toward
        // the lens) because that is how a lighting setup is described,
        // then rotated into the world once.
        V3 Place(double azimuthDegrees, double elevationDegrees)
        {
            var azimuth = azimuthDegrees * Math.PI / 180.0;
            var elevation = elevationDegrees * Math.PI / 180.0;
            var x = Math.Sin(azimuth) * Math.Cos(elevation);
            var y = Math.Sin(elevation);
            var z = Math.Cos(azimuth) * Math.Cos(elevation);
            return (camera.Right * x + camera.Up * y - camera.Forward * z).Normalised;
        }

        return new[]
        {
            // Key: warm, upper left-front and clearly dominant. A studio
            // portrait has a lit side and a shadow side, and a key this
            // far around is what makes a nose bridge, a lip and a cheek
            // shade differently from the forehead in a front view. Bring
            // it much closer to the lens and the face flattens into a
            // texture with a silhouette, which tells you nothing about
            // the geometry underneath.
            new Light(Place(-34, 24), new Rgb(1.00, 0.92, 0.84) * 1.00,
                WrapFactor: 1.0, SpecularScale: 1.0, CastsShadow: true),

            // Fill: cool, right, near lens height, and weak. Its job is
            // to keep the shadow side readable, not to compete with the
            // key - a fill within a stop of the key erases the modelling
            // the key just created, and that's exactly what the first
            // version of this setup did. The colour split between the
            // lights is what stops the shadow side reading as the same
            // skin with the brightness turned down.
            new Light(Place(48, 6), new Rgb(0.74, 0.84, 1.00) * 0.30,
                WrapFactor: 1.25, SpecularScale: 0.25, CastsShadow: false),

            // Rim: behind, above, right. Almost no diffuse wrap, or it
            // would leak around the terminator and light the front of the
            // face from behind, which looks like a mistake because it is.
            new Light(Place(132, 38), new Rgb(0.86, 0.92, 1.00) * 0.92,
                WrapFactor: 0.10, SpecularScale: 0.7, CastsShadow: false),
        };
    }

    private static readonly Rgb SkyAmbient = new(0.038, 0.046, 0.062);
    private static readonly Rgb GroundAmbient = new(0.058, 0.048, 0.038);
    private static readonly Rgb BloodTint = new(1.0, 0.22, 0.15);

    public static Rgb Shade(
        V3 position, V3 normal, Rgb albedo, SurfaceMaterial material,
        V3 eye, Light[] lights, ShadowMap? shadow)
    {
        var view = (eye - position).Normalised;

        // Hemisphere ambient rather than a flat constant: the top of the
        // skull picks up cool sky, the jaw picks up warm bounce off the
        // studio floor, and the underside of the chin stays readable.
        var irradiance = Rgb.Lerp(GroundAmbient, SkyAmbient, normal.Y * 0.5 + 0.5);
        var specular = Rgb.Black;

        foreach (var light in lights)
        {
            var toLight = light.DirectionToLight;
            var ndl = V3.Dot(normal, toLight);
            var wrap = material.DiffuseWrap * light.WrapFactor;
            var wrapped = Math.Clamp((ndl + wrap) / (1.0 + wrap), 0.0, 1.0);
            if (wrapped <= 0 && ndl <= -wrap) continue;

            var visibility = 1.0;
            if (light.CastsShadow && shadow is not null && ndl > -wrap)
                visibility = shadow.Visibility(position, normal);

            irradiance += light.Colour * (wrapped * visibility);

            // Light that reaches the terminator has travelled through
            // tissue, so a little red survives where the direct light is
            // giving up. This is the cheapest convincing hint of
            // subsurface scattering there is, and it stays subtle —
            // overdo it and everyone looks sunburned along one cheek.
            if (material.TerminatorRedness > 0 && light.CastsShadow)
            {
                var band = Math.Clamp(1.0 - Math.Abs(ndl + 0.12) / 0.62, 0.0, 1.0);
                irradiance += BloodTint *
                              (band * band * material.TerminatorRedness * 0.13 * visibility);
            }

            if (material.SpecularStrength > 0 && visibility > 0)
            {
                var half = (toLight + view).Normalised;
                var ndh = Math.Max(V3.Dot(normal, half), 0.0);
                // Fade the highlight out as the light goes behind the
                // surface, or the rim puts a specular dot on skin it
                // cannot possibly be reaching.
                var facing = SmoothStep(-0.12, 0.28, ndl);
                var strength = Math.Pow(ndh, material.SpecularExponent) *
                               material.SpecularStrength * light.SpecularScale *
                               visibility * facing;
                specular += light.Colour * strength;
            }
        }

        // Fresnel sheen at grazing angles. Hair needs it most — a dark
        // hair mass has almost no diffuse signal left at the silhouette —
        // and skin gets just enough to keep the cheek edge from dying.
        var fresnel = Math.Pow(1.0 - Math.Max(V3.Dot(normal, view), 0.0), 3.0);
        var sheen = new Rgb(0.72, 0.80, 0.95) * (fresnel * material.FresnelSheen * 0.55);
        var sheenTint = new Rgb(
            0.35 + Math.Sqrt(Math.Max(albedo.R, 0)),
            0.35 + Math.Sqrt(Math.Max(albedo.G, 0)),
            0.35 + Math.Sqrt(Math.Max(albedo.B, 0)));

        return albedo * irradiance + specular + sheen * sheenTint;
    }

    private static double SmoothStep(double edge0, double edge1, double x)
    {
        var t = Math.Clamp((x - edge0) / (edge1 - edge0), 0.0, 1.0);
        return t * t * (3 - 2 * t);
    }
}
