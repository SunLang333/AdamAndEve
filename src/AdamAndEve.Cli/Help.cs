namespace AdamAndEve.Cli;

internal static class Help
{
    public static string For(string command) => command.ToLowerInvariant() switch
    {
        "render" => Render,
        "sheet" => Sheet,
        "export" => Export,
        "info" => Info,
        _ => Text,
    };

    private const string People = """
        People
          --person adam | eve | seed:123
              Adam and Eve are the two hand-tuned reference people. Any
              integer seed samples a new person, and the same seed always
              gives the same person, so a face worth keeping is worth
              writing the seed down for.
        """;

    private const string Camera = """
        Camera and studio
          --size 720            Portrait width in pixels; height follows at 4:5
          --width / --height    Set either dimension exactly
          --azimuth 34          Degrees around the head, overriding --view
          --elevation 5         Degrees above the aim point
          --fov 20              Vertical field of view. 20 is a portrait lens;
                                raise it and the nose starts lying to you
          --background studio   studio | light | dark | transparent
          --framing canonical   canonical keeps one camera for everybody, so
                                heads stay comparable. fit frames this head
                                alone, which is prettier and less honest
          --supersampling 2     Samples per axis before filtering down
          --exposure 1.0
          --no-shadows          Drop the key light's shadow
          --double-sided        Render every mesh from both sides. Hair, ears,
                                eyelids and brows already are; this also covers
                                closed meshes, which is what you want if a
                                winding bug is showing you the inside of a skull
          --linear-albedo       Treat textures and vertex colours as linear
                                light rather than sRGB
        """;

    private const string Pose = """
        Pose
          --expression smile    An expression, optionally smile=0.6. The flag
                                repeats and shapes combine. 'adamandeve
                                expressions' lists what the core can do
          --no-hair             Take the scalp hair off, leaving brows and lashes
          --hide hair,ears      Hide meshes whose name contains any of these
        """;

    public const string Text = $"""
        Adam and Eve - a procedural human head generator

          adamandeve render --person adam --view three-quarter --out adam.png
          adamandeve sheet  --out contact-sheet.png
          adamandeve export --person seed:42 --out exports/seed-42/
          adamandeve info   --person eve

        The F# core decides what someone looks like. This program photographs
        them in a small software studio, lines several of them up on a sheet,
        or writes them out for Blender, Godot or anything else that reads OBJ.

        Commands
          render        One portrait
          sheet         Adam, Eve and several seeds, labelled, two angles each
          export        OBJ, materials, textures, parameters and morph targets
          info          What a person is made of
          expressions   The expressions the core can produce

        Run 'adamandeve <command> --help' for a command's own options.

        {People}
        {Camera}
        {Pose}
        """;

    private const string Render = $"""
        adamandeve render --out FILE [options]

          --out adam.png        Where the PNG goes (required)
          --view front          front | three-quarter | profile | back
          --name Adam           Name carried into the model

        {People}
        {Camera}
        {Pose}
        Examples
          adamandeve render --person eve --view three-quarter --out eve.png
          adamandeve render --person seed:123 --expression smile=0.8 --out s.png
          adamandeve render --person adam --view profile --no-hair --out skull.png
          adamandeve render --person adam --background transparent --out cut.png
        """;

    private const string Sheet = $"""
        adamandeve sheet --out FILE [options]

          --out sheet.png       Where the PNG goes (required)
          --seeds 1,7,42,123    Seeds to show alongside Adam and Eve
          --people adam,seed:9  Exactly these people, instead of the default cast
          --views front,profile Angles per person, left to right
          --columns 2           People per row
          --tile-width 340      Width of one portrait
          --title / --subtitle  Sheet heading, or --no-title for none
          --light-paper         Pale sheet instead of dark

        Every portrait uses the same camera distance, so a big head looks big
        and a long neck looks long. That is the point of a contact sheet.

        {Camera}
        {Pose}
        Examples
          adamandeve sheet --out contact-sheet.png
          adamandeve sheet --seeds 10,11,12,13,14,15 --columns 3 --out crowd.png
          adamandeve sheet --expression smile --out smiling.png
        """;

    private const string Export = $"""
        adamandeve export --out DIRECTORY [options]

          --out exports/adam/   Directory to write (required, created if needed)
          --name Adam           Name carried into the model
          --expression smile    Bake a pose into model.obj instead of neutral
          --no-blendshapes      Skip the morph target files
          --deltas-json         Also write raw per-vertex deltas (large)

        {People}
        What lands in the directory
          model.obj             One named object per part, with UVs, normals
                                and vertex colours
          materials.mtl         A material per part
          textures/*.png        Painted textures, sRGB
          parameters.json       Every parameter that produced this person
          blendshapes/*.obj     The whole model per expression, vertex-
                                compatible with model.obj, because OBJ has no
                                blend shapes of its own
          README.md             Coordinates and conventions, for whoever
                                opens the folder next

        Metres, Y up, +Z out of the face, origin near the chin.
        """;

    private const string Info = $"""
        adamandeve info [--person adam] [--parameters]

        Lists the meshes, textures, measurements and expressions for one
        person. --parameters adds the full parameter JSON.

        {People}
        """;
}
