namespace AdamAndEve.Rendering;

/// <summary>
/// How a surface answers light. The model carries no material records,
/// so the renderer infers a small set of materials from mesh names.
/// That is a deliberate, contained guess: the names the core uses
/// ("head", "hair", "eye-left", "eyelids-right", "ear-left", "brows")
/// already say what the surface is, and anything unrecognised gets
/// skin, which is the safe middle of the range rather than something
/// exotic.
/// </summary>
internal sealed record SurfaceMaterial(
    double DiffuseWrap,
    double SpecularStrength,
    double SpecularExponent,
    double TerminatorRedness,
    double FresnelSheen,
    bool DoubleSided)
{
    /// <summary>
    /// Skin. The wrap of 0.36 is the cheap stand-in for subsurface
    /// scattering: light enters, travels a few millimetres, and leaves
    /// past the geometric terminator, so a cheek never cuts to black
    /// along a hard line the way matte plastic does. It started at 0.5
    /// and that was too generous - a wrap that wide lifts every surface
    /// facing away from the key, so the sides of the nose and the
    /// underside of a lip shade almost like the forehead. The specular is
    /// broad and weak — skin has an oil film, not a clearcoat — and the
    /// terminator gets a whisper of red, because the light that makes
    /// that journey has been filtered by blood.
    /// </summary>
    public static readonly SurfaceMaterial Skin = new(
        DiffuseWrap: 0.30, SpecularStrength: 0.07, SpecularExponent: 26,
        TerminatorRedness: 0.25, FresnelSheen: 0.03, DoubleSided: false);

    /// <summary>Ears and eyelids are skin, but they may be open shells,
    /// and a hole where an ear should be is worse than a lit backface.</summary>
    public static readonly SurfaceMaterial SkinShell = Skin with { DoubleSided = true };

    /// <summary>
    /// Hair. Less wrap, because a hair mass really does go dark on its
    /// shadow side, and a tighter, stronger highlight plus a fresnel
    /// sheen to suggest the anisotropic streak a real hair shader would
    /// produce along the strands. Double-sided, since hair here is a
    /// shell or cards and you can see its inside at the hairline.
    /// </summary>
    public static readonly SurfaceMaterial Hair = new(
        DiffuseWrap: 0.30, SpecularStrength: 0.035, SpecularExponent: 26,
        TerminatorRedness: 0.0, FresnelSheen: 0.04, DoubleSided: true);

    /// <summary>
    /// The eyeball. A wet sphere: almost no wrap, and a tight, strong
    /// highlight, because the catchlight is most of what makes an eye
    /// read as alive rather than painted on. The cornea bulge the core
    /// models gives that highlight somewhere believable to sit.
    /// </summary>
    public static readonly SurfaceMaterial Eye = new(
        DiffuseWrap: 0.08, SpecularStrength: 0.90, SpecularExponent: 240,
        TerminatorRedness: 0.0, FresnelSheen: 0.10, DoubleSided: false);

    /// <summary>Teeth: glossy ceramic, but nothing like an eye.</summary>
    public static readonly SurfaceMaterial Teeth = new(
        DiffuseWrap: 0.25, SpecularStrength: 0.35, SpecularExponent: 90,
        TerminatorRedness: 0.0, FresnelSheen: 0.04, DoubleSided: true);

    /// <summary>The inside of a mouth should stay dark and damp.</summary>
    public static readonly SurfaceMaterial MouthInterior = new(
        DiffuseWrap: 0.35, SpecularStrength: 0.25, SpecularExponent: 40,
        TerminatorRedness: 0.2, FresnelSheen: 0.0, DoubleSided: true);

    public static SurfaceMaterial ForMeshName(string name)
    {
        var n = name.ToLowerInvariant();

        // Order matters: "eyelids-left" contains "eye", and giving an
        // eyelid a cornea's catchlight is a memorable kind of wrong.
        if (Contains(n, "eyelid", "lid-", "lids")) return SkinShell;
        if (Contains(n, "lash", "brow")) return Hair;
        if (Contains(n, "eye", "iris", "cornea", "sclera", "pupil")) return Eye;
        if (Contains(n, "hair", "beard", "moustache", "mustache", "stubble", "scalp")) return Hair;
        if (Contains(n, "teeth", "tooth", "dent")) return Teeth;
        if (Contains(n, "mouth", "tongue", "gum", "oral")) return MouthInterior;
        if (Contains(n, "garment", "cloth", "sweater")) return Skin with { DiffuseWrap = 0.38, SpecularStrength = 0.015, TerminatorRedness = 0.0, DoubleSided = true };
        if (Contains(n, "ear", "nose", "nostril", "lip")) return SkinShell;
        return Skin;
    }

    private static bool Contains(string name, params string[] needles) =>
        needles.Any(needle => name.Contains(needle, StringComparison.Ordinal));
}
