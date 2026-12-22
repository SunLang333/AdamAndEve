# Adam and Eve

A procedural human head generator written in F# and C#, with no scanned
heads, no stock assets and no external packages. The F# core decides what
someone looks like. The C# side photographs them in a small software
studio, lines several people up on a contact sheet, or exports them for
Blender, Godot, or anything else that reads OBJ.

Adam and Eve are the two hand-tuned reference people. Any integer seed
samples a new person, and the same seed always gives the same person.

![Contact sheet](renders/final/contact-sheet.png)

## What the faces actually look like

Coherent, deliberately stylised game-character heads — not photoreal
people, and no longer trying to be. Loops 19-34 replaced the analytic
loft with a hand-authored loop-topology control cage subdivided with
Catmull-Clark, and the clay render now carries the nose, lips, cheeks,
jaw and under-jaw turn in geometry before any paint helps. The remaining
Loops 35-44 were an appeal pass on top of that: smaller eyes with real
lid coverage, brows down on the ridge, a mouth that isn't sad at rest,
a hair cap that hugs the skull, and a profile camera that keeps the
face in the picture. The remaining defects are right there in the
renders: long hair still falls in heavy locks and its profile is the
weakest view, noses are soft, bangs end too straight, and the
population varies by hair and proportions more than by bone structure. `docs/visual-qa-log.md` records every loop, and
`docs/open-source-research.md` covers what we learned from MakeHuman,
MPFB, ICT-FaceKit and friends — licences included.

## Where F# ends and C# begins

**F# (`src/AdamAndEve.Core/`) owns every number that decides a face.**

- Units of measure for millimetres, metres, radians, degrees and years.
  The core works in millimetres throughout and converts to metres only
  at the export boundary, so a unit mistake is a compile error rather
  than a 1000x head.
- Immutable parameter records, a deterministic SplitMix64/xoshiro256**
  random stream, and six correlated latent factors, so a broad skull
  tends to arrive with a broad jaw instead of every measurement rolling
  its own dice.
- The head itself: a hand-authored control cage in `HeadCage.fs` (562
  vertices, 570 faces) with real edge flow — three rings around each eye,
  four around the mouth, a nasolabial chain, a nose built from centreline,
  dorsum, side wall, alar wings and recessed nostril pits, a creased
  mandible with an under-jaw turn, and a continuous bottom boundary the
  neck and shoulders hang from. `Subdivision.fs` runs three levels of
  Catmull-Clark with exact boundary curves for the eye and mouth openings
  and semi-sharp creases, carrying positions, UVs and colours through the
  same weights. Every vertex was authored here; the research informed the
  topology and part breakdown, nothing was imported.
- The parameter system moves control-point groups, and expressions are
  control-point displacements, so lashes ride the aperture ring during a
  blink and lower teeth and tongue follow the jaw without a second
  description of each pose.
- Fixed-topology parts built from the posed cage: recessed eyeballs,
  lashes, brows, ears with concha and thickness, a mouth cavity with
  teeth and tongue, a scalp cap with designed locks posed into six hair
  styles, and a sweater over the bust.
- Procedural skin-detail, eye, hair, garment and teeth textures. Lip
  colour, blush and nostril darkness live on cage control points and
  subdivide with the surface; skin detail uses a front planar UV map,
  which is honest to call a shortcut, not an unwrap.

**C# owns everything that touches the outside world.**

- `src/AdamAndEve.Rendering/` is a software portrait studio: a 20°
  portrait lens, three lights, a shadow map from the key light, wrapped
  diffuse for skin, trilinear textures, 2x supersampling, a PNG encoder,
  contact sheets, and the OBJ exporter.
- `src/AdamAndEve.Cli/` is the command line: `render`, `sheet`,
  `export`, `info`, `expressions`, each with its own `--help`.
- `src/AdamAndEve.Godot/` is a Godot 4 C# adapter (`ProceduralHead3D`
  plus a converter for meshes, blend shapes and textures). It sits
  outside the solution and **has never been compiled**, because this
  machine has no Godot. Its README says exactly what to verify first.

`Generator.generate` is the border between the two: it returns meshes,
textures and parameter JSON as plain arrays, and C# never reaches past it.

## Building and running

You need the .NET 8 SDK. There are no NuGet packages, so restore works
offline.

```bash
dotnet build AdamAndEve.sln -c Release

CLI="dotnet src/AdamAndEve.Cli/bin/Release/net8.0/adamandeve.dll"
$CLI sheet  --out renders/final/contact-sheet.png --seeds 3,17,42,88
$CLI render --person eve --view three-quarter --out eve.png
$CLI render --person seed:42 --view front --out seed42.png
$CLI export --person adam --out exports/adam/
$CLI info   --person seed:42
```

Generating one person takes about two seconds. `--clay` renders the form
without textures or vertex colours, which is how the cage was judged. A portrait render takes about two seconds at 720x900.
Exports contain `model.obj` with a named object per part, materials,
textures, `parameters.json`, one morph target per expression with
identical vertex order, and a README explaining the coordinates.
Coordinates are metres, Y up, face toward +Z.

`docs/cli.md` covers the commands in full and `docs/renderer.md` explains
the studio.

## Tests

```bash
dotnet tests/AdamAndEve.Tests/bin/Release/net8.0/AdamAndEve.Tests.dll --seeds 40
```

67 checks cover determinism down to identical vertices and textures for a
repeated seed, fixed topology across people, finite geometry, winding by
signed volume, export round-trips through an independent PNG decoder and
an OBJ re-parse, and population sanity across seeds. All 67 pass at
`--seeds 40`. The population part is slow because every person paints
their own skin, so raise the seed count only when you mean it.

Passing tests say nothing about whether a face looks right, which is why
the renders are in the repository and the QA log exists.
