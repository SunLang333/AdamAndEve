namespace AdamAndEve.Rendering;

/// <summary>The standard portrait angles. Azimuth 0 looks straight at
/// the face; positive azimuth moves the camera toward the subject's
/// left, so the profile shows the left side of the head.</summary>
public enum ViewKind
{
    Front,
    ThreeQuarter,
    Profile,
    Back,
}

public static class Views
{
    public static double AzimuthDegrees(ViewKind view) => view switch
    {
        ViewKind.Front => 0.0,
        ViewKind.ThreeQuarter => 34.0,
        ViewKind.Profile => 90.0,
        ViewKind.Back => 180.0,
        _ => 0.0,
    };

    public static string Name(ViewKind view) => view switch
    {
        ViewKind.Front => "front",
        ViewKind.ThreeQuarter => "three-quarter",
        ViewKind.Profile => "profile",
        ViewKind.Back => "back",
        _ => "front",
    };

    public static ViewKind Parse(string text) => text.Trim().ToLowerInvariant() switch
    {
        "front" or "f" => ViewKind.Front,
        "three-quarter" or "threequarter" or "3/4" or "quarter" or "angle" => ViewKind.ThreeQuarter,
        "profile" or "side" or "p" => ViewKind.Profile,
        "back" => ViewKind.Back,
        _ => throw new ArgumentException(
            $"unknown view '{text}' (use front, three-quarter, profile or back)"),
    };
}

public enum Backdrop
{
    /// <summary>Seamless studio paper: a vertical gradient, a soft glow
    /// behind the head, and a gentle vignette.</summary>
    Studio,
    Light,
    Dark,
    /// <summary>No backdrop at all; the PNG carries alpha coverage from
    /// the supersampled silhouette.</summary>
    Transparent,
}

public enum FramingMode
{
    /// <summary>
    /// A fixed camera for every person, sized for a head and neck about
    /// 0.32 m tall with the origin near the chin. This is the default
    /// because a contact sheet only tells you anything about proportion
    /// if everyone in it was photographed from the same distance — an
    /// auto-fit per person quietly erases exactly the size differences
    /// you opened the sheet to look at. The renderer still pulls back if
    /// a particular head (or its hair) would actually leave the frame.
    /// </summary>
    Canonical,

    /// <summary>Fit this model's bounds with a portrait margin.</summary>
    FitBounds,
}

/// <summary>Everything the renderer can be told. Defaults are a studio
/// portrait: long lens, headroom, three lights, 2x supersampling.</summary>
public sealed record RenderOptions
{
    public int Width { get; init; } = 720;
    public int Height { get; init; } = 900;

    public double AzimuthDegrees { get; init; }

    /// <summary>Camera height above the aim point. A few degrees puts
    /// the lens near eye level rather than at the chin, which is where a
    /// portrait photographer would stand and what keeps nostrils from
    /// dominating a front view.</summary>
    public double ElevationDegrees { get; init; } = 5.0;

    /// <summary>
    /// Vertical field of view. 20 degrees is roughly an 85-100 mm lens
    /// in portrait orientation, putting the camera about 1.2 m away.
    /// A wide lens at 40 cm would make the nose enormous and the ears
    /// vanish, and whoever judged the result would be judging the lens.
    /// </summary>
    public double FieldOfViewDegrees { get; init; } = 20.0;

    /// <summary>Linear supersampling factor. 2 renders four samples per
    /// output pixel and box-filters them in linear light.</summary>
    public int Supersampling { get; init; } = 2;

    public Backdrop Backdrop { get; init; } = Backdrop.Studio;
    public FramingMode Framing { get; init; } = FramingMode.Canonical;

    /// <summary>Vertical span in metres the canonical framing covers at
    /// the aim plane. 0.42 m leaves headroom above the hair and room
    /// below the neck without shrinking the face into the middle third.</summary>
    public double FramedHeightMetres { get; init; } = 0.362;

    /// <summary>Height of the aim point. The core puts the origin near
    /// the chin and the head centre around 0.10 m.</summary>
    public double AimHeightMetres { get; init; } = 0.116;

    public IReadOnlyList<ExpressionWeight> Expressions { get; init; } = Array.Empty<ExpressionWeight>();

    /// <summary>Mesh names to leave out, matched case-insensitively as
    /// substrings. The CLI's --no-hair uses this with "hair", which
    /// takes the scalp hair off while leaving brows and lashes alone.</summary>
    public IReadOnlyList<string> HiddenMeshPatterns { get; init; } = Array.Empty<string>();

    /// <summary>Render every mesh double-sided. Off by default, because
    /// correct culling is what makes a winding mistake visible instead
    /// of silently papering over it; open shells such as hair, ears,
    /// eyelids, brows and lashes are double-sided regardless.</summary>
    public bool ForceDoubleSided { get; init; }

    /// <summary>Shadow map from the key light. Turning it off is useful
    /// when you want to see the raw form with nothing occluded.</summary>
    public bool Shadows { get; init; } = true;

    public double Exposure { get; init; } = 1.0;

    /// <summary>
    /// Treat texture bytes and vertex colours as linear light rather
    /// than sRGB. The core writes colours a person would pick, which
    /// means sRGB, so this stays off unless that convention changes.
    /// </summary>
    public bool AlbedoIsLinear { get; init; }

    /// <summary>One matte clay for everything, no textures or vertex
    /// colours. Form has to be judged before paint is allowed to help
    /// it, and this is how the control cage was iterated.</summary>
    public bool Clay { get; init; }

    public static RenderOptions ForView(ViewKind view, int width = 720, int? height = null) => new()
    {
        Width = width,
        Height = height ?? (int)Math.Round(width * 1.25),
        AzimuthDegrees = Views.AzimuthDegrees(view),
    };
}
