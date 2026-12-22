# Spike: MakeHuman CC0 base mesh as the geometry foundation

Date: 2026-12-22. Scope: a standalone experiment inside `spike-makehuman/`.
The existing hand-authored control-cage pipeline was not touched.

## Licence confirmation (read from the primary source)

`LICENSE.md` in github.com/makehumancommunity/makehuman, section C
("The license for the bundled assets"), verbatim substance:

> The assets are defined as any data contributing to the graphical output of
> MakeHuman. This includes: the base mesh and proxies; targets and modifiers;
> textures; clothes (any MHCLO-based asset); poses and expressions.
> "These assets have been released under CC0 1.0 Universal."

Section B keeps the *source code* (python, bat, shell, glsl) under AGPL —
we downloaded no code and read none. Section D states the project claims no
rights over output (exports, renderings, screenshots). The asset files
themselves repeat the CC0 release in their headers (base.obj, default.mhmat
and the .target files all carry it). Third-party asset-pack downloads are
explicitly *not* covered by this grant — only bundled assets are CC0.

Assets used are listed with provenance in `assets/SOURCE.md`
(branch `master`, HEAD a8bc2d54ff0ac92e78ff71431b1023eda42bf482).

## What was built

- `MhMesh.cs` — own OBJ reader (v/vt/g, quad faces in v/vt form, per-face
  group names) and own .target parser. The .target format was implemented
  from the asset files themselves: `#` comments, then one
  `vertexIndex dx dy dz` offset per line. No MakeHuman code was consulted.
- `SpikeRenderer.cs` — minimal software rasteriser (perspective camera,
  z-buffer, Gouraud + Blinn specular, 2x supersampling), reusing only the
  main project's `RgbaImage`/`PngEncoder` for PNG output. The project's
  `HeadRenderer` could not be reused directly: its entry point is typed to
  the F# `HeadModel`, so an arbitrary-mesh path had to be written.
- `Program.cs` — loads the base mesh, applies macro targets, renders head
  close-ups (front / three-quarter / profile) in clay and skin material for
  the neutral base, a male and a female. Output in `renders/` (18 PNGs).

Characters are driven purely by the target system:
male = base + `caucasian-male-young` x1.0, female = base +
`caucasian-female-young` x1.0. (The `universal-*-young-averagemuscle-
averageweight` targets parse to zero offsets — average muscle/weight *is*
the base, which is a useful sanity check on the parser.)

## Base mesh facts

- 19,158 vertices, 18,486 faces, **all quads**. Body group: 13,378 quads.
  21,334 UV coordinates (more UVs than vertices — UV seams split vertices).
  No normals in the file; computed per-vertex here.
- Units are decimetres (figure height ~17 units ≈ 1.7 m), +Y up, +Z forward.
- Topology is the real thing: concentric loops around eyes and mouth,
  proper nose (nostrils, alar wings), ears with helix/antihelix/concha.
  This is exactly the loop topology the research note said an analytic
  surface can't fake.
- Helper geometry ships **inside the same OBJ as named groups**:
  eyeballs (`helper-l/r-eye`, 70 quads each), upper/lower teeth (48 each),
  tongue (224), eyelash shells (two layers per eye), plus helpers we
  excluded from rendering: `helper-tights` (2,650) and `helper-skirt` (684)
  clothing-fitting shells, `helper-genital`, `helper-hair` scalp cap.
- ~120 `joint-*` groups are 8-vertex marker cubes (jaw, tongue-1..4,
  upper/lower lids, eye targets, every finger joint...). They are a joint
  hierarchy in disguise — positions for a rig, but the OBJ carries **no
  skinning weights**.
- Macro targets move 19,150 of 19,158 vertices. Their Y component includes
  a height change anchored at the ground (head vertices rise ~+0.9 units
  for male-young): a "young male" target is a whole-body re-proportioning,
  not a face-only morph.
- **Winding gotcha**: faces are wound so front faces have negative signed
  area in a y-down screen space. Cull with the naive assumption and you
  see inside-out helper shells bulging through the cheeks (we did, for one
  loop — the fix is verified: correct culling reproduces the no-cull image
  exactly). The project's own winding bug in loop 1-3 was the mirror image
  of this; OBJ conventions are not portable between exporters.

## Visual assessment (from looking at the renders, not the numbers)

What is immediately better than the hand-authored cage:

- **Anatomy is simply credible.** The male profile (brow ridge → nose →
  lips → chin → jaw → neck) is a curve the cage version never produced in
  44 loops. Ears have internal structure. Nostrils exist. The female front
  view is soft in the right places; male/female at weight 1.0 are clearly
  different people-shaped heads, not one head with a slider moved.
- **The geometry problem is solved on day one.** Everything the visual QA
  log lists as the cage's ceiling — soft nose, shading-dependent lips,
  simple ears — is absent here, for free, at 13k body quads.

What is worse, and it is all *around* the mesh, not in it:

- **Eyes are the worst part.** Without an eye texture the eyeballs render
  as white balls and the eyelash shells as thick black bands — a doll /
  raccoon look that single-handedly drags the face into uncanny. In
  MakeHuman proper, eyes carry a diffuse iris texture; the git repository
  does not ship it in usable form here.
- **Skin is flat plastic.** The repo's `default.mhmat` has
  `shaderConfig diffuse false` — there is **no skin diffuse texture in the
  git repo at all** (skins/textures ship in release packages and asset
  packs, still CC0 when bundled, but they are not in git). Our "skin"
  renders are a flat albedo + specular taken from the .mhmat parameters,
  and they read waxy. The cage pipeline, with its painted skin texture,
  freckles and stubble, currently looks more *finished* despite worse
  geometry.
- **Bald, unclothed, expressionless.** No hair asset was wired (MH hair is
  .mhclo proxies + alpha textures); the neutral face has none of the cage
  pipeline's working smile/blink/jaw-open. The comparison sheet
  (`contact-sheet-compare.png`) therefore flatters the cage side on
  presentation and the spike side on bone structure — read it that way.
- **It looks like MakeHuman.** The base face is a generic, recognisable
  "stock human". The cage cast is stylised and ownable; the MH base is
  neither ugly nor distinctive. Identity would have to come from detail
  targets, textures and hair on top.

## What productionising this line still needs

1. **Skin textures**: pull the bundled skin diffuse/normal textures from a
   MakeHuman *release package* (CC0, but verify per file), sample them via
   the UVs already parsed here. Biggest single visual win available.
2. **Eyes**: iris texture + cornea handling; eyelash alpha textures so the
   shells stop reading as black bands.
3. **Hair**: bundled MH hair (.mhclo + textures, CC0) or retarget our own
   lock system onto the MH scalp. Either is real work.
4. **Rig**: joint positions exist as marker groups; skinning weights and
   the default rig definition live elsewhere in the repo's data and were
   not audited in this spike. Godot needs weights, not markers.
5. **Expressions**: the repo's expression/pose-unit targets were not wired
   up; our blendshape driver would need a mapping onto them.
6. **Parameter mapping**: AdamAndEve's latent parameter space would map
   onto MH modifier weights (macro + the hundreds of detail targets for
   nose/eyes/mouth/head in the repo). The target *system* proved itself
   here; the mapping design is untouched.
7. **Pipeline integration**: generalise `HeadRenderer` to accept an
   arbitrary mesh + material set, or grow this spike renderer; then the
   Godot export path (mesh + UV + morphs + weights) has to be built —
   none of it exists for an external mesh today.

## Verdict

Worth adopting as the geometry foundation. One afternoon of parsing bought
what 44 visual loops could not: a head whose anatomy does not need
apologising for, plus a morph system with real population range. But the
honest price is the surrounding stack — textures, eyes, hair, rig weights,
expressions, export — which is where most of the remaining work sits, and
the git repo alone does not contain all of it (release-package assets are
needed for skin/eye textures). The biggest single pitfall is assuming
"CC0 mesh = done": the mesh is the one part that was already done.
Keep the cage pipeline as the stylised fallback until items 1–3 land;
a bald, white-eyed MH head is not yet a character.
