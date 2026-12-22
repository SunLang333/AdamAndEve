# The command line

Four commands, and a fifth that just lists the expressions. Everything runs
offline and needs nothing beyond the .NET 8 SDK — there's no NuGet restore to
fail, because there are no packages.

```bash
dotnet build AdamAndEve.sln -c Release
alias adamandeve='dotnet src/AdamAndEve.Cli/bin/Release/net8.0/adamandeve.dll'
```

## People

`--person adam`, `--person eve`, or `--person seed:123`. Adam and Eve are the
two hand-tuned reference people; any integer samples a new person, and the
same seed always gives the same person down to the last texel, so a face worth
keeping is worth writing the seed down for.

## `render` — one portrait

```bash
adamandeve render --person eve --view three-quarter --out eve.png
adamandeve render --person seed:123 --expression smile=0.8 --out seed123.png
adamandeve render --person adam --view profile --no-hair --out skull.png
adamandeve render --person adam --background transparent --out cutout.png
```

Views are `front`, `three-quarter`, `profile` and `back`, or you can put the
camera anywhere with `--azimuth` and `--elevation`. `--size` sets the width
and the height follows at 4:5.

Expressions repeat and combine, because that's how faces work:

```bash
adamandeve render --person adam --expression smile --expression brow-raise=0.4 --out a.png
```

An expression the model doesn't carry is an error that lists the real names,
not a quietly neutral portrait that someone then judges as a smile.

## `sheet` — a contact sheet

```bash
adamandeve sheet --out contact-sheet.png
adamandeve sheet --seeds 10,11,12,13,14,15 --columns 3 --out crowd.png
adamandeve sheet --people adam,eve,seed:9 --views front,profile --out trio.png
adamandeve sheet --expression smile --out smiling.png
```

Adam, Eve and four seeds by default, front and three-quarter, each person
labelled with their name and the core's own description of them. Every tile
uses the same camera distance, so a big head looks big and a long neck looks
long. That's the whole point of a contact sheet, and it's why the renderer
doesn't auto-fit each person unless you ask it to.

People are generated in parallel and portraits render in parallel across
scanline bands. A six-person sheet is still mostly texture painting, so expect
the better part of a minute.

## `export` — a person for another tool

```bash
adamandeve export --person seed:42 --out exports/seed-42/
```

| File | Contents |
| --- | --- |
| `model.obj` | One named object per part, with UVs, normals and vertex colours |
| `materials.mtl` | A material per part |
| `textures/*.png` | Painted textures, sRGB |
| `parameters.json` | Every parameter that produced this person |
| `blendshapes/*.obj` | The whole model per expression |
| `README.md` | Coordinates and conventions, written into the folder |

OBJ has no blend shapes, so each expression is a separate file holding the
whole model with that shape applied at weight 1: same objects, same vertex
order, same indices. That's what Blender's "Join as Shapes" and most other
pipelines expect from a morph target, and it needs no custom reader.
`--deltas-json` adds the raw per-vertex deltas if you'd rather have numbers,
and `--expression` bakes a pose into `model.obj` instead of neutral.

Metres, Y up, +Z out of the face, origin near the chin. UV v = 1 is the top of
the texture image, which is OBJ's own convention, so nothing needs flipping on
import. Parts without a texture — ears, eyelids — are coloured by vertex
colour alone, so a reader that ignores the `v x y z r g b` extension will show
those parts white. Blender, MeshLab and assimp all read it.

## `info` — what a person is made of

```bash
adamandeve info --person eve
adamandeve info --person seed:7 --parameters
```

Meshes, vertex counts, textures, measurements in millimetres, and the
expressions available. This is the command to run when a render looks wrong
and you want to know whether the model or the picture is at fault.

## Camera and studio options

| Option | What it does |
| --- | --- |
| `--fov 20` | Vertical field of view. 20° is a portrait lens about 1.2 m away. Raise it and the nose starts lying to you |
| `--framing canonical` | One camera for everybody. `fit` frames this head alone, which is prettier and less honest |
| `--background studio` | `studio`, `light`, `dark`, or `transparent` for a cut-out with real edge coverage |
| `--supersampling 2` | Samples per axis before filtering down |
| `--exposure 1.0` | |
| `--no-shadows` | Drops the key light's shadow, for seeing form with nothing occluded |
| `--double-sided` | Renders closed meshes from both sides too. Hair, ears, eyelids and brows already are |
| `--hide hair,ears` | Leaves out meshes whose name contains any of these |
| `--no-hair` | Scalp hair off, brows and lashes left alone |
| `--linear-albedo` | Treats textures and vertex colours as linear light rather than sRGB |

`--double-sided` deserves a warning of its own. It's the right tool for looking
at geometry while a winding bug is being fixed, and the wrong tool for
deciding the geometry is fine. The CLI prints a warning when a model arrives
inside out, and that warning is worth reading rather than routing around: the
OBJ export and the Godot adapter will still be inside out after the portrait
looks right.

## Exit codes

`0` for success, `2` for a command typed wrong, `1` for a failure while
running. Unknown options are errors with a suggestion, because ignoring a typo
and rendering the wrong thing wastes more time than stopping does.
