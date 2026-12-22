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

---

# Round 2 (2026-12-22): textures on, and our own layers on top

Mandate for this round: keep the MH CC0 foundation, but the result must not
be stock MakeHuman — add our own material, parameter, detail and hair
layers, and align the rig plan to the generic Humanoid skeleton convention.
Everything below was built and rendered in this pass; assessments are from
looking at `renders2/` and `contact-sheet-round2.png`.

## Licence re-confirmation (textures)

Same split as round 1, re-verified against the release package itself:
`license.txt` inside `makehuman-community-1.2.0` section C grants the
bundled assets under CC0 1.0, and the `.mhmat` file headers repeat
"explicitly released as CC0, September 2020". The skin and eye textures
below are those bundled assets. No MakeHuman or MPFB2 *code* was touched;
all parsers and renderers are ours.

## Why round 1 had no diffuse — and what changed

**Round 1 missed the diffuse because the git repository genuinely does not
contain it**: the repo's `default.mhmat` sets the diffuse layer off in
plain text, and the skin/eye PNGs ship only inside the release packages
(the `.mhmat` files in git reference texture files that are not there).
Round 1 therefore rendered a flat albedo taken from the material
parameters, which is why it read waxy. This round the textures came from
the official release package (macOS zip from download.tuxfamily.org,
MD5 verified against the official `md5sums.txt` before extraction:
`8856d2a186447f041bda37457a3a458d`), and the effect is the single largest
visual jump of the round: pores, lip colour, nostril and ear shading, and
scalp stubble are all suddenly *there* (see `renders2/mh-female-front.png`,
`mh-male-front.png`). Assets now live in the project tree at
`adamandeve-dotnet/assets/makehuman/` (`mesh/`, `targets/`, `skins/`,
`eyes/`, `licenses/`); provenance is recorded in `assets/SOURCE.md` here
and the tree's own `manifest.json`.

## The material layer (ours, written this round)

Round-1's renderer had no UV path at all. `Renderer2.cs` + `PngTexture.cs`
are new and ours:

- **PNG decoder written from scratch** (zlib inflate via
  `System.IO.Compression`, all five scanline filters, 8-bit RGB/RGBA) —
  no image library in the spike.
- **Bilinear UV sampling** per fragment, barycentric UV interpolation
  across each quad.
- **Lighting**: wrapped Lambert key + fill + Blinn-Phong specular
  (per-fragment specular, unlike round 1's per-vertex).
- **Subsurface approximation — wrap lighting.** Skin material uses
  `clamp((NdotL + w) / (1 + w))` with w = 0.35 in the "ours" renders
  (comparison pair at 0 vs 0.5 in `renders2/eve-sss-pair.png`). This is
  the standard cheap SSS stand-in: light appears to bleed past the
  terminator as if it entered the skin and re-emerged. It is an
  approximation — no thickness map, no transmittance — and under this
  round's frontal key light the effect is real but subtle (softest at the
  jaw and cheek terminator). It would show more under a side key.
- Per-fragment world position is interpolated so our detail layer (below)
  lives in head-local 3D space, not UV space — no seams, no atlas
  distortion, and it follows any morph.

**Eyes**: the base mesh's helper eyeballs are placeholders — their UVs
point at a blank patch of the skin atlas, because MakeHuman replaces them
with an eye proxy at runtime. We do the same with the CC0 low-poly eye
proxy (96 verts, its own 0..1 UVs, made for the `*_eye.png` textures,
which carry both eyes side by side in one image). Our fitting code aligns
the proxy's eyeball centres to each morph's helper-eye centres (uniform
scale + translation; the `.mhpxy` mapping files are not used). Result:
brown/green/blue irises that track the morphs, including the seed
population. Eyelashes remain the known cheat: the shells are
alpha-textured in MH and we have no alpha path, so we render only lash
layer 1 — one layer reads as a lash line, both layers read as goggles.

## Our layers, one by one (with honest grades)

**(a) Procedural skin detail — `SkinDetail.cs`. Ours, works.** FBM value
noise in head-local space, composited over the MH diffuse per fragment:
pore grain (fine 3-octave), broad mottling + warmth variation, freckle
clusters gated to the nose-bridge/cheek zone, and a stubble field gated
to the jaw/chin zone with the lips cut out by a distance test. All
strengths are parameters (`DetailParams`). Off/on pairs:
`renders2/eve-detail-pair.png`, `adam-detail-pair.png`. Eve's freckles
are the most recognisably "not stock MakeHuman" feature on the sheet;
Adam's stubble is subtler but visible at the jaw. First iteration of the
freckles read as measles — frequency and threshold were retuned against
the renders, which is the loop working as intended.

**(b) Parameter mapping — `OurParams.cs`. Ours, works.** Three layers,
mirroring the main project's named-parameter philosophy: (1) MH macro
targets (sex/age/weight/muscle), (2) MH detail targets — 348 files across
asym/cheek/chin/ears/eyebrows/eyes/forehead/head/mouth/neck/nose,
applied as plus/minus file pairs around named parameters
(browHeight, eyeSize, noseWidth, lipFullness, jawWidth, chinDepth, …),
(3) our own procedural offsets — Gaussian falloff displacements along
vertex normals (cheek apples, brow ridge, nose bridge, chin) plus a
low-frequency noise asymmetry field — for the shapes the target library
doesn't have. Four seeds through the full stack:
`renders2/population.png`. The four faces are visibly different people
(face width, jaw, lips, eye colour, freckles, stubble all move), nothing
explodes, no NaNs. Range is still Caucasian-young because that's the
macro/detail set pulled this round; widening the population means
downloading the other ethnic/age target sets, not new code.

**(c) Parametric hair — `OurHair.cs`. Ours, weakest layer.** No MH hair
asset used. Geometry generated from the morphed head at runtime: scalp
region by head-local thresholds → cap (region quads offset along normals,
thickness grows toward the crown), boundary ribbons that drop as a
curtain (length/inward-pull/per-lock tint parameterised), optional bangs.
One region dilation pass smooths the cap edge. Honest grade: from the
front, Eve reads as a dark bob with two front locks — acceptable. In
profile it still reads as a helmet: the sideburn notch in front of the
ear survives, the curtain is a flat sheet, and the ear sits on top of it.
Short male styles read as a buzz cut with a stepped hairline. This is a
placeholder silhouette, not a hair solution; the roadmap below names the
real endpoints (fitted hair cards as the mid step, TressFX-Godot grooms
as the ceiling).

**(d) Humanoid alignment — `Joints.cs` + `humanoid-joint-map.csv`.**
MH's base mesh carries ~120 `joint-*` marker groups; their centroids are
bone positions waiting for a hierarchy. The exported CSV maps all 125
marker groups to Humanoid bone names (Hips/Spine/Chest/UpperChest/Neck/
Head, full arm/leg/finger chains, eyes, jaw) with parent and centroid.
Two findings from the data: MH numbers its spine markers **top-down**
(verified from centroid heights: neck 5.89 > spine-1 4.33 > spine-2 2.80
> spine-3 1.87 > spine-4 1.19 > pelvis 0.73), so spine-4 is Humanoid's
Spine and spine-1 is an auxiliary above UpperChest; and several markers
are not bones at all (eye targets, finger tips, tongue chain, the
intra-head "mouth" control origin) — flagged as auxiliary in the CSV.
Rig plan from here: build the skeleton from these centroids in Humanoid
order/naming, then skinning weights still have to be authored or
transferred (markers give positions, not weights — unchanged from round
1's warning).

## Soft Porcelain (Humanoit) as an alternative skin — evaluated, rejected

Humanoit's three Soft Porcelain v1 maps are MIT and would be legal to
use. They are **not UV-compatible with the MakeHuman mesh**, on evidence,
not vibes: (1) the files are not in Humanoit's public repo (full tree
listing checked — they ship with the hosted app only), so they can't
even be fetched for a pixel test; (2) they are authored for Humanoit's
own MetaHuman-DNA-derived head UVs, while MH packs the whole body into
one atlas with facial features in a side strip (nose tip at UV
(0.873, 0.483), lips spanning u 0.90–0.98). A face-shaped texture cannot
land on that layout. Adoption would need a geometry-mediated re-bake.
Full Humanoit licence breakdown (what's MIT, what isn't, why its base
character can't be our export target) is in
`docs/open-source-research.md`, round-2 addendum — along with PoseStudio
(AGPL, ideas only), VNyan SoftBody Suite (MIT XPBD), TressFX-Godot (MIT)
and Chimera vocal synth (MIT), each with its landing point for this
project.

## Round-2 verdict: is it still "just MakeHuman"?

Partly — and the sheet (`contact-sheet-round2.png`) shows exactly where
the line sits. The bone structure and the base skin are MH's and read as
MH's: put our Eve next to stock MH and the family resemblance is obvious.
What is ours changes the *identity*, not the anatomy: greener eyes and
fuller lips from the parameter layer, freckles and mottling from the
detail layer, wrap-lit skin, and a hair silhouette. The middle column no
longer matches any stock MakeHuman preset — but it is a variation on the
MH theme, not a new species. The hand-built cage (third column) remains
the only fully ownable look, at a large anatomy-quality cost. Ranked by
differentiation-per-effort this round: **parameter mapping > skin detail
> wrap SSS > hair**. Hair is where the MH-ness leaks back in, because a
bald-or-helmet silhouette dominates first impressions.

## Updated promotion roadmap

1. **Skin**: add the release package's normal maps (CC0, same source)
   into `Renderer2` (tangent-space perturb) — the material layer is
   ready for it. Then a re-bake evaluation if a non-MH skin is ever
   wanted (Porcelain verdict above).
2. **Eyes**: alpha support in the renderer unlocks the real lash
   textures and ends the layer-1 cheat; cornea gloss is a specular
   tweak away.
3. **Hair**: mid step — fit the main pipeline's hair-card system onto
   the MH scalp (the scalp region test and head frame built here are
   the fitting inputs). Ceiling — TressFX-Godot grooms via a `.tfx`
   exporter from our own guide curves (see research addendum).
4. **Rig**: skeleton from `humanoid-joint-map.csv` centroids (Humanoid
   naming/parents), then weights: author coarse weights by joint
   distance on the MH topology, refine by hand. Expressions: map our
   blendshape driver onto MH's expression targets (not yet downloaded).
5. **Soft body (new, from research)**: XPBD post-skeletal layer for
   breast/buttock/thigh, region-painted cages, architecture after VNyan
   (MIT) — a spike of days, production weeks. PoseStudio informed the
   knob design only (AGPL).
6. **Voice (far future)**: Chimera (MIT, physical phonation) as the
   voice-source layer under a separate viseme system.
7. **Population**: pull the remaining macro/detail target sets
   (african/asian, other ages) through the same per-file downloader;
   mapping code already handles arbitrary target names.
