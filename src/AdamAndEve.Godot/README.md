# Adam and Eve in Godot

A `ProceduralHead3D` node and the converter behind it. Drop the node into a
scene, pick Adam, Eve or a seed, and you get a head with painted textures and
the expressions as blend shapes you can animate.

> **This adapter has never been compiled.** Godot isn't installed where the
> rest of the project was built, and NuGet isn't reachable from there, so
> there's no honest way to claim otherwise. The code was written against the
> Godot 4.2+ C# API and checked against the class reference for the calls that
> matter, then syntax-checked against a hand-written stub of that API — which
> catches typos, and nothing else. The section at the bottom lists exactly
> what to verify first in a real editor, in the order it's likely to bite.

## Using it

Reference `AdamAndEve.Godot.csproj` from your Godot C# project, or copy the two
`.cs` files in and reference the F# core directly. Either way the core comes
along as a project reference, so there's no DLL to keep in sync by hand.

```csharp
var head = new ProceduralHead3D
{
    Person = HeadPerson.Seed,
    Seed = 123,
    Expression = "smile",
    ExpressionWeight = 0.7f,
};
AddChild(head);          // generation happens in _Ready, and it takes seconds

head.SetExpression("brow-raise", 0.4f);
head.Blink();
GD.Print(head.Description);
```

Or place the node in the editor and set the same things in the inspector. It's
marked `[GlobalClass]`, so it shows up in the Create New Node dialog.

If you'd rather have the resources than the node:

```csharp
var model = Generator.generate("Seed 123", People.sample(123));
ArrayMesh mesh = HeadModelConverter.ToArrayMesh(model);
```

## What to expect

**One mesh, a surface per part.** Head, eyes, eyelids, brows, ears and hair are
surfaces of a single `ArrayMesh`, each with its own material. That matters
because blend shape weights belong to a `MeshInstance3D`: one mesh means one
`smile` weight drives the head and the eyelids together, the way the core
authored them. Parts an expression doesn't touch get their neutral positions
copied in as that shape, since Godot wants every surface to declare every
shape.

**Scale and orientation.** Metres, Y up, origin near the chin, head centre
around y = 0.10. Godot's default unit is a metre too, so a head is head-sized
next to a 1.8 m character and tiny next to the editor grid if you're used to
working in centimetres. The core's +Z comes out of the face, so an unrotated
head looks at a camera placed in front of it. `FaceGodotForward` turns it to
-Z for a character that walks where it faces.

**Materials.** Roughness comes from the part's name: skin rough, hair a little
glossier, eyes nearly wet so they catch a highlight. Hair, ears, eyelids and
brows are double-sided because they're open shells, and a hole where an ear
should be is worse than a lit backface. Textures with transparency use alpha
scissor rather than blending.

**Cost.** A person is roughly 30,000 vertices and 58,000 triangles across nine
surfaces, with a 1024² skin texture. That's fine for a cast and heavy for a
crowd. Generation itself takes a few seconds, mostly painting textures, so
generate during loading. The core is a pure function of its parameters, which
means you can generate models on background threads and call `Show()` on the
main thread — Godot resources aren't thread-safe, the F# isn't the problem.

**No skeleton, no tangents.** The core produces a head, not a rigged character,
so there's nothing to skin. It also produces no tangents and no normal maps,
so the adapter doesn't invent any; if you add a normal map of your own, let
Godot generate tangents or extend the converter.

## What's unverified, in the order it's likely to bite

1. **Blend shape vertices: positions or deltas?** Godot's class reference says
   a blend shape array has the same structure as the surface arrays, with
   vertex, normal and tangent set if and only if the surface sets them. It
   doesn't say whether the vertices are absolute positions or offsets. The
   glTF importer adds morph deltas to the base before building the mesh, so
   this adapter hands Godot absolute positions. If a smile instead collapses
   the head toward the origin or throws it a metre sideways, that assumption
   was wrong, and the fix is confined to `BlendShapeArrays` in
   `HeadModelConverter.cs`: return the deltas rather than base plus deltas.
   This is the one thing I'd test before anything else, because it's the only
   place where the documentation genuinely doesn't answer the question.

2. **Enum names.** `BaseMaterial3D.CullModeEnum.Disabled` and
   `BaseMaterial3D.TransparencyEnum.AlphaScissor` follow Godot's C# naming
   rule, where an enum that shares a name with its property gets an `Enum`
   suffix. `Mesh.ArrayType`, `Mesh.PrimitiveType.Triangles` and
   `Image.Format.Rgba8` were checked against the class reference. If the
   compiler complains, it'll complain here first, and the fix is a rename.

3. **Vertex colour multiplied by the albedo texture.**
   `VertexColorUseAsAlbedo` is documented as "the vertex color is used as
   albedo color", and the core wants vertex colour *times* texture. The
   standard material shader multiplies, as far as I can tell without running
   it. If textured parts come out ignoring their vertex colour, the visible
   effect will be mild — the head's vertex colours are white and the parts
   that rely on vertex colour have no texture — but a shader material would be
   the correct fix rather than a flag.

4. **sRGB handling.** The adapter sets `VertexColorIsSrgb` and
   `AlbedoTextureForceSrgb`, because the core writes colours a person would
   pick. Runtime `ImageTexture`s are the case Godot's own import settings
   usually handle, so this is worth an eyeball next to a software render of
   the same seed. Washed-out skin means one of those flags is doing the wrong
   thing, or doing it twice.

5. **`FindBlendShapeByName`, `Aabb.Grow`, `Vector3.Min`/`Max`,
   `Image.GenerateMipmaps`.** All present in the 4.x reference as far as I
   could check, none of them exercised. `FindBlendShapeByName` is the one
   with a version question attached; if your Godot doesn't have it, loop over
   `Mesh.GetBlendShapeCount()` and `GetBlendShapeName(i)` instead.

6. **`[GlobalClass]` and the exported enum.** Both are ordinary Godot 4 C#,
   but whether the node appears in the Create New Node dialog and whether
   `HeadPerson` shows as a dropdown depends on the source generator, which
   only runs inside a real Godot build.

7. **The SDK version.** The project says `Godot.NET.Sdk/4.4.0` because that's
   the first line whose generated projects target `net8.0`, which the F# core
   needs. Match it to your editor and keep `net8.0`. On Godot 4.3 or earlier
   you'll be fighting the target framework, and multi-targeting the core would
   be the real answer.

## A note on winding

The converter reverses each triangle, because Godot winds front faces
clockwise and the core promises counter-clockwise seen from outside. If a head
arrives inside out — you see the inside of the back of the skull, dark and
without lips — check the core before you check this file. That exact bug
happened during development, in the core's lofted meshes, and it looked like a
lighting problem for a whole QA loop. `ModelDiagnostics.WindingWarning` in the
rendering library will tell you in one line, and the CLI prints it for you.
