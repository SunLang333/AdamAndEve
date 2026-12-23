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

---

# Round 3 (2026-12-22): strand physics with volume collision, full material model

Mandate for this round, in the user's words: the hair must be *physics* —
it has to collide with the head's volume and be held open by it, not be a
static cap ("纯头盔"); and the material layer must actually contain the
diffuse/specular/SSS terms, not a wrap term standing in for all three.
Both were fair: round 2's hair was a fitted solid, and round 2's specular
was per-vertex and its "SSS" was one wrap parameter. Everything below is
new code in `HeadSdf.cs`, `HairSim.cs`, `ThicknessMap.cs`,
`DerivedTextures.cs`, `Renderer3.cs`, driven by `Round3.cs` (argument
`round3`); outputs in `renders3/`, sheets `contact-sheet-round3.png`,
`sss-pair-round3.png`, `normal-pair-round3.png` (composed by `sheet3.py`).

## Hair: simulated strands + SDF volume collision

**Strands.** Guide strands are rooted by area-weighted sampling of the
scalp triangles (the same `OurHair.ScalpMask` the cap uses — extracted
and shared this round): Eve 2,400 strands / 29,040 particles, Adam 1,700
/ 8,500. Hairline-ring strands grow at 0.45× length with a stronger
alpha ramp (baby hair). Each strand is a particle chain (segment
≈0.17 dm, 4–14 segments) integrated with Verlet + PBD projection at
60 Hz × 150 steps, 2 iterations: distance constraints rigid, bend
constraints (i, i+2) with stiffness ramping 0.50 → 0.98 toward the root.

**Collision — the hard requirement.** `HeadSdf` builds a signed distance
field over the morphed body mesh in the head/neck/shoulder region:
grid 56×68×56 at 0.065 dm cells, narrow band 0.38 dm of exact
point–triangle distances (Ericson closest point) around 9,473 region
triangles. Every particle is projected to a per-strand *layer offset* —
offset(t) = 0.030 + (0.028 + 0.185·layer)·smoothstep(t/0.3), layer ∈
[0,1] hashed per strand, depth scaled down for short styles — so
strands stack into a shell of real thickness around the skull instead
of sharing one surface. The resting silhouette is the skull dilated by
the offset field; neck and shoulders are in the same grid, so long
strands land on them. Push per iteration is capped at 0.12 dm.

**Proof it works**: the third column of the round-3 sheet is the same
seed/parameters with collision switched off. Off: the mass collapses to
a flat slab on the skull line, strands clip through the cheeks, and the
ear pokes through the curtain in three-quarter view. On: none of that,
and the silhouette is visibly larger than the head in every view. End
state diagnostics (collision on): Eve settle Δ 0.132 dm in the last
step, 221/29,040 particles (0.8%) still >0.02 dm inside their offset;
Adam settle Δ 0.0003, 0 violations.

**Rendering.** Strands become camera-facing ribbon cards per view
(width 0.070→0.018 dm root→tip on Eve), with a procedural streak texture
(`DerivedTextures.HairCardTexture`, our noise), per-strand texture
phase, hairline alpha ramp, and a thin alpha-faded under-cap
(`OurHair.GenerateCap`, blend layer) so skin never shows between cards.
Shading is Kajiya-Kay from the per-vertex strand tangent.

## Materials: what is actually in the model now (`Renderer3`)

Round 2 shaded per-vertex; Renderer3 shades **per fragment** (normals,
world position and UV interpolated; the round-2 "per-fragment specular"
claim in the old notes was wrong — it was Gouraud).

- **Diffuse**: Lambert; on skin, wrapped Lambert (w = 0.35 main renders)
  plus a red bleed term where wrap exceeds Lambert.
- **Specular — GGX, explicitly**: Trowbridge-Reitz D, Schlick-GGX Smith
  G, Schlick F, skin roughness 0.42, F0 0.028. The T-zone oil sheen
  transition is visible on Adam's forehead/nose in the sheet; eyes at
  roughness 0.10 read glossy. This term simply did not exist on skin
  before.
- **SSS, two terms**: (1) the wrap + bleed above; (2) **transmission**:
  a dedicated back light through the geometry,
  pow(saturate(dot(V, −L′)), 3) · exp(−thickness·3.2), L′ distorted by
  the normal, tinted (0.85, 0.22, 0.10). Thickness is *measured*, not
  painted: `ThicknessMap` raycasts from each of ~4,300 head vertices
  along −normal against ~8,600 head triangles (nearest hit, MaxT 1.7 dm)
  — ear shells and nostril wings come out thin, cheeks/skull thick.
  Attenuation is Beer–Lambert in that thickness (see iteration 2 for
  what happens when it isn't).
- **Normal mapping — with a premise correction.** The round-3 brief
  said to wire in "the release package's normal maps". **There are
  none for skin**: the 1.2.0 release's skin .mhmat files set
  `shaderConfig normal False`, and the package's textures folder holds
  only diffuse variants (normal maps ship only for clothes/hair
  assets). So the tangent-space path is real (cotangent frame from
  screen-space derivatives, raw sampling), but the map is **derived by
  us from the CC0 diffuse**: height = high-pass of luminance
  (blur-subtracted, then softened), Sobel → tangent-space normal,
  strength 0.5. It lives in `renders3/derived/`, named
  `*_normal_derived.png` — our product, not an MH asset. At 0.5 it
  gives pore-scale relief (pair sheet); it is not a sculpted normal
  map and doesn't pretend to be.

## Visual iteration log (7 rounds of looking, as required)

1. **Sign catastrophe.** First run: hair exploded into a starburst
   (settle Δ 2.09, 22,908 violations). Cause: SDF signs came from a
   flood fill that leaked in through the open bottom of the region
   (the torso exits the grid uncapped) and marked the head's interior
   "outside", so collision pushed strands *into* the skull. Fix: band
   signs from the closest triangle's face normal, flood fill only for
   the far field, and a probe test (centre must sample negative,
   above-crown positive) that auto-flips the field — a sign error can
   never pass silently again. Also: front hairline strands fell as a
   veil (comb keyed off normal Y; hairline normals point forward).
2. **Materials overshoot.** Collision fixed (violations 31), volume
   real — but transmission multiplied *by* thickness (backwards: the
   whole back of the head glowed orange), the derived normal map at
   strength 1.15 turned cheeks into hammered leather, and untinted
   Kajiya specular made Adam's sides look frost-grey.
3. **Physics of the corrections.** Beer–Lambert attenuation, bleed
   0.30→0.16, normal strength 0.5 + height blur, specular tinted by
   albedo and tightened (pow 110, ×0.32), per-strand texture phase
   (kills the barcode repetition). SSS and normal pairs became
   believable; Adam presentable. Eve's face still ~75% covered.
4. **Comb flow field.** Rest chains follow a scalp flow field
   (lateral parting + back + down, projected on an ellipsoid
   pseudo-tangent) plus lateral styling force. Blockers barely moved.
   Side effect found and fixed: ribbon side-vector flips twisted one
   strand into a braid down the nose — side continuity enforced.
5. **Diagnosis before more tuning.** Counted "face blocker" strands
   (eye height, in front of the face plane): 278, rooted *all over*
   the front scalp (rootRelZ 0.2–0.6) — not one bad population.
   Added tangential friction (μ 0.55) on SDF contact → 268. Friction
   was not the missing piece.
6. **Shape memory.** The real mechanism: a chain pinned at a point
   with sub-unity bend stiffness creeps under gravity until it hangs
   from the pin, whatever the rest shape said; real groomed hair is
   held by inter-strand support we don't simulate. Added a weak pull
   toward the combed rest pose (root-weighted) + bend base 0.50.
   Blockers 268 → 128. Biggest single improvement of the round.
7. **Frontness-weighted memory + temple flow** (temple roots routed
   behind the ear): blockers → 96 (−65% from iteration 4). Accepted
   as this round's state.

## Round-3 verdict, graded honestly

- **Volume collision: works, and the control column proves it.** This
  was the user's hard requirement and it is met — the hair is held
  open by the head, rests on the shoulders, and does not clip.
- **Hair styling: partial.** The mass has real volume, a centre part,
  a Kajiya sheen band, and no stepped hairline. But Eve's eyes are
  still covered from straight-on by strands lying in front of the
  cheeks; the read is "long hair worn forward", not a clean frame.
  96 blocker strands remain. Clearing them needs what the model still
  lacks — strand–strand support/clumping, or a shorter front length —
  not another comb parameter; seven iterations established that.
  Adam's short style is the better result: strands hug with a slight
  lift, fringe reads as fringe.
- **Materials: the full model is in and visible.** GGX sheen and the
  transmission ear-warmth are real but tasteful rather than dramatic;
  SSS shows most under the back light it was built for. The derived
  normal map is the weakest of the three additions — pore relief, no
  more.
- **Not done / still weak**: no strand self-collision or clumping;
  eyelash shells still the round-2 cheat (alpha path exists now via
  cards, so real lash textures are unblocked); hair is still one
  colour with tint jitter — no root-to-tip gradient beyond the
  texture's fades.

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

## Round 4 — lashes fixed, full PBR skin, groomed hair (2026-12-22)

Driven by three specific criticisms of the round-3 sheet: lashes looked
upside-down, the skin material was not "next-gen", and the hairstyles
had no design. Three visual iterations were run this round; grades at
the end of each section are what the renders actually show.

### 1. Eyelashes: root cause, measured

The user was right, and the mechanism is now pinned down with numbers:

* In `base.obj` (left eye centre Y = 7.284, eye Y range 7.146–7.422)
  the two helper lash layers are separate bands: `helper-l-eyelashes-1`
  — all 44 quads have centroid angles in −180°..0° around the eye
  centre, Y 7.203–7.275 — is the **lower** band; `helper-l-eyelashes-2`
  (angles 0..180°, Y 7.279–7.362) is the **upper** band.
* Rounds 2–3 kept **only layer 1** and dropped layer 2, then rendered it
  as an opaque near-black solid (0.012 grey). Net effect: a thick black
  band under each eye and nothing on the upper lid — literally the
  upside-down look in `renders4/eye-before.png`.
* The helper layers could never have carried a texture anyway: their
  UVs sample a region of the skin diffuse that is plain skin (the
  diffuse is RGB, no alpha; ~0% dark pixels in the sampled region).
  They are placeholder geometry. The real lashes are the separate CC0
  proxy assets `eyelashes01`–`04` (`.obj` + alpha `.png` + `.mhclo`).
* Fix: helpers are hidden; `eyelashes01` is fitted per character with
  our own `.mhclo` parser (`MhClo.cs`). The format verified numerically:
  its 250-vertex map is exactly the base mesh's 250 lash-helper
  vertices in order (offsets ≤ 0.005), and its x/y/z scale bases
  (1.4800 / 2.3298 / 1.9221) match the base mesh extents to 4 decimals,
  so fitting is `morphed[map[k]] + (proxy − base) · (axis scale)`.
  Rendered on the renderer's cutout alpha path (cutoff 0.32) with the
  asset's own 512×512 RGBA texture (90% transparent, four arc bands).
* `eyelashes02` and `eyelashes04` were also fetched (registry now 376
  assets) and inspected: both are heavier glam styles than 01, so 01
  stays for both characters.
* Eyeball: the low-poly proxy's UVs land correctly on `green_eye.png`
  (iris + dark limbal ring + veined sclera); the eye material now runs
  roughness 0.08 with the environment term, giving a cornea highlight.
  The old "black frame / red eye" read was the black lower band plus
  the texture's painted inner-corner vessels dominating at grazing
  angles; with real lashes the eyes read green and centred.

**Grade: fixed, verified in the close-up pair.** Residual: 01 is a
dramatic false-lash style (long, flared at the outer corners) — that is
the asset's design, not a fitting error; on Adam it reads heavier than
ideal for the same reason. The red-white patch at the inner corner is
painted into the eye texture itself.

### 2. Skin: full PBR pipeline (Renderer4.cs, SkinMaps.cs)

Asset hunt first, per the task: **no CC0 skin set with authored
normal/specular maps exists in the channels checked** — (a) the 1.2.0
release package contains diffuse-only skins (its skin `.mhmat` even
declares `shaderConfig normal False`; the package's 15 normal maps all
belong to clothes/hair), (b) the official community skin pack
(skins01) is diffuse-only `.mhmat` skins, (c) MPFB's enhanced/layered
skins are Blender shader logic, not downloadable maps. So the maps are
derived, but the derivation is now a real pipeline instead of round 3's
single high-pass trick:

* **Roughness map** from the diffuse (`SkinMaps.RoughnessFromDiffuse`):
  base 0.58 + pore-scale frequency term + patchiness term, clamped
  0.36–0.82 — then multiplied per fragment by a **region factor**
  (T-zone ×0.80 forehead / ×0.78 nose / ×0.84 chin, cheeks ×1.13, lips
  ×0.88, Gaussians in head-frame space). Spatial variation is therefore
  both textural and anatomical.
* **Micro normal**: a tiling 512² map built from a jittered 24×24 pore
  grid plus two octaves of periodic value noise (strength 0.85),
  sampled at 9× tiling and blended over the macro derived normal, with
  **region strength** (cheeks/nose up to ~0.8, base 0.45, lips quiet,
  eye band ≤0.32).
* **Dual-lobe GGX**: broad sebum lobe (roughness ×1.5, weight 0.60) +
  tight surface lobe (roughness ×0.55, weight 0.55), Schlick Fresnel,
  F0 = 0.028.
* **SSS profile**: the wrap diffuse is a smoothstep profile curve; the
  "travelled" fraction past the terminator is red-shifted and
  attenuated by `exp(−thickness · 2.2)` against the measured thickness
  map (near/thin glows, far/thick fades), on top of round 3's
  Beer–Lambert back-light transmission.
* **Environment**: a procedural gradient environment (sky / warm
  horizon / dark ground + a soft sun blob toward the key) feeds both
  the diffuse ambient (0.38, replacing the flat constant) and a
  roughness-blurred specular term — skin now responds to an
  environment, not only to the key lamp.

**Grade: a visible step, not a finished material.** In the close-up
pair, pore structure, freckle detail, lip/skin differentiation and the
forehead-vs-cheek sheen difference are all measurably present, and the
ear/nose transmission reads. But the result still renders glossier
than dry skin — "moisturised skin under studio light" — after three
calibration passes (roughness base up, micro strength down, lobe
weights rebalanced, wrap 0.5→0.38). The remaining gap is specular
intensity calibration against a reference, not missing components.

### 3. Hair: the design layer (HairGroom.cs + groomed HairSim path)

Diagnosis before design: with the groomed rest shapes built, a 0-step
probe shows **0 face blockers in the rest shape** — the design was
already keeping hair off the face. The full sim then created 107
blockers (round 3: 96). The mechanism is rigid rotation of locks
around their root pins under gravity, and round 3's shape-memory
profile `(1−t)²` is exactly wrong against rotation: it pins the root
region (which barely moves in a rotation) and frees the tips (which
move most). Groomed mode therefore uses a flat, strong pose memory
`0.16 · (1 − 0.55t) · (0.35 + 0.65·frontness)`, plus clump cohesion.
Raw blockers fell 107 → **3**, and a documented flyaway cleanup
(strands still crossing the face zone, plus crown floaters) removed
those 3 → **final 0 / 2397**. Adam: 19 raw (fringe tips in the zone's
top edge) → 0 / 1681 after the same cleanup.

The designs themselves (`GroomSpec` presets):

* **Eve — side part, layered**: part line +0.26 dm off centre, decided
  per clump so locks never split at the part; a **descent gate** on
  front strands (downward flow ×0.10 and lateral flow boosted until
  the strand clears |dx| > 0.55 or passes the ear plane — no rest
  strand points at the face); face-framing front layer ×0.62, front-top
  ×0.78, length 2.30 dm; strands grouped into 0.15 dm scalp clumps
  sharing length/tint/flow with a 0.12 cohesion pull, so the mass
  reads as locks. In the 3/4 view the part and the backward flow are
  legible; both eyes are fully clear in front view.
* **Adam — directional crop**: length graded by root height (fade
  ×0.45 low → full at the crown), top flow forward (0.55) with a slight
  +0.10 part, hairline length jitter tightened to ±5% so the fringe
  reads as one shaped line. The fringe is visibly more even than round
  3's torn edge and the top has a direction.

**Grade: the acceptance metric is met (0 blockers, part + flow
readable), the look is improved but not finished.** Residuals, stated
plainly: Eve's held pose consumes length in the arc, so 2.30 dm still
reads as a chin-length bob rather than long hair; one small crown
flyaway tuft survives the cleanup thresholds; strand tips curl into
wispy hooks (a card-rendering artefact); coverage beside one ear is
thin. Adam still reads helmet-dark — flat dark cards are the ceiling
of this renderer, not of the groom. Eve's sim also ends with ~1.3k
particles still inside their collision offset (ear/neck fighting) and
settle Δ ≈ 0.11 — it does not fully settle; the visible cost is
limited to the wispy ends.

### Deliverables this round

`contact-sheet-round4.png` (rows Eve front / Eve 3-4 / Adam front,
columns round 3 / round 4), `eye-comparison-round4.png`,
`material-comparison-round4.png`, raw renders in `renders4/`. New
code: `Renderer4.cs`, `SkinMaps.cs`, `HairGroom.cs`, `MhClo.cs`,
`Round4.cs`, `sheet4.py`; `HairSim.Simulate` gained the groomed path
(legacy path unchanged), `Renderer3` gained an optional close-up
target (default = round-3 behaviour). The promotion roadmap above
stands, with items 1–3 now partially superseded by this round: lashes
are real, skin is a full PBR model, and hair has a groom layer — the
open work is calibration and the card renderer's ceiling, not missing
pipeline stages.

## Round 5 (2026-12-22): real SSS (pre-integrated profile) + computed skin optics

Ordered after round 4 was rejected on two specific grounds, both
accepted as correct: the round-4 "SSS" was an empirical wrap +
travelled-tint, not a scattering-profile computation; and the round-4
maps were heuristics derived from the diffuse, not parameters of a
skin optics model. This round replaces both, on the record. New code:
`SkinProfile.cs` (profile + LUT), `SkinOptics.cs` (parameter fields +
Kubelka-Munk albedo + curvature), `Renderer5.cs` (fork of Renderer4,
SSS mode switchable Off / Wrap4 / PreInt), `Round5.cs`, `sheet5.py`.
Outputs in `renders5/`, sheets at `contact-sheet-round5.png`,
`sss-comparison-round5.png`, `skin-source-comparison-round5.png`,
`spec-comparison-round5.png`, `skin-params-round5.png`.

### Task 1 — SSS: pre-integrated skin shading (Penner 2010), route A

**Profile.** R(d) = Σᵢ wᵢ·G(vᵢ, d), G(v,d) = exp(−d²/2v)/(2πv), the
six-Gaussian fit of d'Eon & Luebke (2007) to Donner & Jensen's
measured profile. v = [0.0064, 0.0484, 0.187, 0.567, 1.99, 7.72] mm²;
weights (R,G,B) = (0.233,0.455,0.649) (0.100,0.336,0.344)
(0.118,0.198,0.000) (0.113,0.007,0.007) (0.358,0.004,0.000)
(0.078,0.000,0.000); each channel sums to ≈1.

**LUT.** D_c(θ, r) = ∫ R_c(2r·sin(ψ/2)) · Φ(θ,ψ) · r² sinψ dψ over
entry points Q on a sphere of radius r, where ψ is the centre angle
P–Q, Φ(θ,ψ) = ∫₀^2π max(0, cosθcosψ + sinθsinψcosφ) dφ is the
azimuth integral in closed form, and the ψ grid is log-spaced
(2e-4…π, 220 steps). Table: 192 θ steps × 48 radii (1.5–100 mm,
log), normalised per channel by D_c(0, 100 mm).

*First LUT build was wrong and was caught by its own sanity print:*
uniform Fibonacci sampling of the sphere put essentially zero samples
inside the profile's ~1 mm support at r = 100 mm, giving raw
D(0, Rmax) = 0.12 / 0.0006 / 0.0000 for R/G/B. After switching to the
quadrature above: **0.992 / 0.985 / 0.979** — a flat fully-lit surface
returns the albedo, as it must. Post-normalisation readout at
r = 12 mm: θ=60° → (0.508, 0.517, 0.520); θ=90° → (0.035, 0.012,
0.010); θ=100° → (0.004, 0.000, 0.000). The terminator wrap is
therefore *small in absolute terms at cheek radii and strongly
red-weighted* (R:G ≈ 3:1 at 90°) — that is what the measured profile
actually implies (asymptotically D(90°, r) ≈ 2·M₁/r with M₁ the
profile's first radial moment ≈ 0.18 mm for red), not a dial setting.

**Curvature.** Per-vertex mean curvature from the cotangent Laplacian
of the morphed mesh (H = ¼Σ(cot α + cot β)(pᵢ − pⱼ), face-area
weighted, normalised by 3·ΣA/2 over incident faces), converted to a
radius of curvature r = 1/|H| in millimetres (mesh is decimetres ×
10), smoothed over 1-ring neighbours ×3, clamped to [1.5, 120] mm.
Face distribution: p10 = 12.9 mm, median = 40.1 mm, p90 = 120 mm —
nose/ears at the low end, cheeks/forehead at the high end, as
expected. Baked to `skin_curvature.png` (log scale) and fed to the
renderer as a second per-vertex scalar.

**One parameter set, not two skins.** The LUT is built from the
population-mean profile; the *local* profile width is driven by the
same (fm, fh) fields that produce the albedo (task 2). Per texel,
SkinOptics computes diffusion lengths δ_c = 1/√(3μa(μa+μs′)) from the
KM coefficients (at the mean fields: δ = 0.52 / 0.15 / 0.10 mm for
R/G/B), bakes the ratio ρ_c = δ_c(local)/δ_c(mean), and the renderer
looks the LUT up at r_eff,c = r_geom/ρ_c. Bloodier skin → shorter
green/blue δ → larger r_eff → narrower wrap in those channels → the
red band concentrates where the anatomy put the blood. Transmission
(ears/nose, round-3 measured thickness) is retained unchanged.

**Visual verdict (sss-comparison-round5.png, same camera/light, only
the SSS mode differs).** Off: hard, grey shadow side, sharp nose
shadow edge. Wrap4 (the round-4 formula, verbatim): a broad warm lift
over the whole face — it brightens where no scattering path exists.
PreInt: lit side keeps Lambert-like contrast; the red bleed appears
specifically at the terminator (nose shadow boundary, jaw line) and
the ears. The terminator red-shift band **is visible in the
side-by-side, and is subtle at a glance** — at cheek radii (30–60 mm)
the physics only buys a few percent; it is strongest on the nose
(r ≈ 8–12 mm) and ears. Anyone claiming a dramatic cheek effect from
this profile at these radii is overselling; the LUT numbers above are
the honest size of the effect.

### Task 2 — computed skin maps (Kubelka-Munk two-layer optics)

No diffuse inversion anywhere in this pipeline. Two parameter fields
are generated from procedural noise + anatomical priors, then a
two-layer Kubelka-Munk stack is evaluated per texel:

- Epidermis (melanosome volume fraction fm, thickness 0.08 mm):
  μa,epi(λ) = fm · μa,mel(λ), with eumelanin μa,mel = (11.5, 28.5,
  89.7) mm⁻¹ at the renderer's (R,G,B) band centres (650/540/470 nm)
  — from μa,mel(λ) = 6.6e10 · λ^−3.33 mm⁻¹ (Jacques 1998).
- Dermis (blood volume fraction fh, oxy fraction 0.75, thickness
  1.2 mm): μa,der(λ) = fh · (0.75·μa,HbO2 + 0.25·μa,Hb)(λ) =
  fh · (4.0, 26.0, 34.8) mm⁻¹ at the same bands, from tabulated
  whole-blood spectra (Prahl / Oregon Medical Laser Center, blood
  ≈ 8.4 mM haemoglobin) evaluated at the band centres.
- Scattering: μs′ = (2.2, 1.9, 1.6) mm⁻¹ both layers (dermis
  literature range 1.5–2.5 mm⁻¹); KM in the K = 2μa, S = μs′ form
  used by Donner & Jensen's layered model.
- Layer reflectance/transmittance by the KM closed form
  (a = 1 + K/S, b = √(a²−1), R = sinh(bSd)/(a·sinh(bSd) + b·cosh(bSd)),
  T likewise), composed over a semi-infinite dermal substrate:
  R_total = R_epi + T_epi²·R_der / (1 − R_epi·R_der).
- Sanity: at the mean fields (fm = 0.052, fh = 0.0086) the computed
  albedo is (0.67, 0.34, 0.26) — inside the measured light-skin range,
  produced by the coefficients, not fitted to the MH texture.

**Field priors** (all in `SkinOptics.cs`, values are modelling
choices for this character, stated as such): fm base 0.05 (fair skin),
×(0.85 + 0.30·fbm) mottling at ~3 cm scale, sparse spots
(fbm > 0.68 → +0.08·excess, ~2–4 mm, the freckle term), +0.012 at the
nose bridge, ×0.82 scalp, ×0.70 eyelids, +0.05 lips (vermilion
pigment). fh base 0.005 ×(0.85 + 0.30·fbm) blotch, lips +0.025,
cheek blush +0.0025 (σ 0.38 dm Gaussians), nose tip +0.005, alae
+0.004, eyelids +0.004, ears +0.003, chin +0.002.
**Roughness** from the sebum model: round-4 regional baselines
(T-zone oilier) with hydration coupling −1.2·(fh − 0.005), clamped
[0.48, 0.80]. **Thickness**: round-3 measured map, unchanged.

**Three bake bugs were found by looking at the renders, in order:**
(1) UV seam triangles (the atlas wraps at u≈0/1) rasterised across
the whole texture → straight garbage bands and a midline split;
fixed by per-triangle seam unwrap + modulo writes. (2) Field
amplitudes tuned for parameter space were far too strong in albedo
space (blood absorption is steep in G) → sunburn patches; amplitudes
reined in (documented in the field docstrings). (3) Stretched outlier
triangles (huge UV footprint, tiny surface, vertices near the lips)
overwrote the dense face island → a straight-edged red stripe across
the cheek; fixed by smallest-UV-area-wins rasterisation. After (3)
the stripe is gone and the computed skin is coherent.

**Computed vs MH photographic diffuse (skin-source-comparison-
round5.png, identical shading): the MH texture wins, clearly, on
detail** — freckle/pore colour structure, lip definition, luminance
range. The computed albedo is smooth, uniformly salmon, and reads
waxy next to it; its specular also still streaks on the forehead
(the derived macro-normal + computed roughness combination is too
glossy there). What the computed maps win: nothing photographic is
baked in (the MH diffuse carries its capture lighting), the blood/
melanin distribution is anatomically placed and *parameterised* —
fm/fh are sliders with physical units, and the SSS profile width
follows them (task 1 coupling), which no photographic texture can
do. As a shipping skin today: use the MH diffuse. As a system: the
computed stack is the one that can be art-directed by parameters.

The six-tile panel (`skin-params-round5.png`) shows melanin,
haemoglobin (display ×2), computed albedo, roughness, curvature,
thickness over the same face-strip crop of the atlas (the strip is a
cylindrical unwrap, so features read rotated; the bright bar in the
haemoglobin tile is a non-face atlas island, not a field error).

### Task 3 — specular calibration

Round-4 lobes (0.60 broad / 0.55 tight, env specular 0.55) →
round-5 (0.32 / 0.38, env 0.30), F0 = 0.028 in both (0.60 = 0.32 was
already the round-4 ceiling — the "wet" look was lobe *weight*, and
the calibration is in the weights). `spec-comparison-round5.png`:
the round-4 forehead carries a distinct glossy streak/blob; round 5
removes it and leaves a broad, weak satin sheen. On the MH albedo
this goal is met. On the computed albedo the forehead still streaks
(see task 2) — the remaining offender there is the derived
macro-normal, not the lobe weights.

### Honest grading — what "next-gen" bar each item clears

| Item | Grade |
|---|---|
| SSS model | **Clears the bar as a model**: a measured diffusion profile, pre-integrated against curvature (Penner), with local profile width driven by the same optical parameters as the albedo. This is the technique class shipped in production skin shaders. |
| SSS visible effect | **Real but modest**: terminator red band visible in side-by-side at nose/jaw/ears; a few percent at cheek radii. Physics-sized, not demo-sized. |
| Computed albedo | **Correct machinery, losing output**: KM two-layer evaluation per texel from physical coefficients; the *fields* feeding it are low-detail procedural priors, so the result loses to a photographic diffuse on every detail metric. |
| Parameter coupling | **Clears**: one (fm, fh) field set drives albedo, SSS width and roughness hydration. Changing blood changes colour, scatter and sheen together. |
| Specular | **Calibrated on MH maps** (satin, streak gone); still too glossy on computed maps (derived-normal interaction). |
| Still approximate | RGB 3-band evaluation instead of spectral; KM (two-flux) instead of a full multipole/Monte-Carlo BSSRDF; the six-Gaussian profile is itself a fit; renderer remains single-bounce direct lighting with a 3-point rig — no GI, no shadow maps; close-ups still ship without hair (round-3/4 hair unchanged); a small white notch artifact at the crown persists from earlier rounds (visible in front views, un-diagnosed). |

## Round 6 (2026-12-22): eye fit, teeth, expressions, vocal assessment, pore detail layer

Code: `EyeFit.cs`, `FacialExpr.cs`, `TileableDetail.cs`, `Renderer6.cs`
(= Renderer5 + detail layer), `Round6.cs`, sheets built by `sheet6.py`.
Eve only, bald. Eight render runs; every claim below was looked at.

### Task 1 — Eyeball fit (measured first, then fitted)

Measurements on the Eve morph (all mm):

| Quantity | Value | How |
|---|---|---|
| Helper eyeball (helper-l/r-eye) | centre (±0.288, 6.796, 1.115) dm, mean radius 15.9 mm → Ø 31.8 | centroid + mean distance of the helper group verts |
| Lid aperture (body verts hugging the helper ball, front hemisphere, 129–132 verts) | 30.8 × 29.6 (w × h) | the opening on this topology is a near-circular hole the helper ball plugs; the almond read comes from lid folds + lashes, not a narrow hole |
| Proxy ball (low-poly, per side) | 48 verts, mean radius 13.0 (proxy units), front extent 8.2 | centroid + mean distance |
| Proxy painted iris | Ø 8.4–8.8 (proxy units), iris/ball 0.32–0.34 | verts classified by sampling `green_eye.png` at their UVs (saturation > 0.30); radial distance from the ball-centre→iris-centroid axis |
| Round-5 fit (replicated in code) | ball Ø 24.3, centre = frame eye centre (= helper centre), no UV correction | IPD-ratio uniform scale |

Two measurement traps, both hit and fixed: (a) an iris estimate from
"verts whose UV falls inside the painted iris disc, 92nd-percentile
chord" returns Ø 29.9 on a Ø 26 ball — larger than the ball; the
colour-classification method above replaces it. (b) The first round-6
fit anchored ball size on that broken iris number and produced a
Ø 11.6 mm ball floating in a Ø 30.8 mm socket (visible pink gap ring,
texture side-wedges dominating) — worse than round 5, discarded.

Final fit: ball Ø 30.8 mm (helper radius − 0.5 mm clearance) at the
helper centre; head scale from the aperture = 30.8/29 = 1.063; painted
iris after ball scaling = 10.0 mm, corrected to the anatomical
11.7 × 1.063 = 12.4 mm by remapping the ball's UVs radially around the
iris UV centre (×1.24) instead of scaling the ball. Cornea: separate
transparent cap, Rc = 10.0 mm (0.65 R), limbus at the remapped iris
edge, apex 2.32 mm proud of the sclera at the limbus, vertex alpha
0.34 → 0.14, Blend material (roughness 0.03, env 1.6). Tear line:
ribbon along the central lower-lid margin verts (34 verts), 0.8 mm
drop, alpha 0.38 → 0. Lid hug: 149 socket-zone body verts sat inside
the new ball and were pushed out to R + 0.4 mm.

Result (eye-after-front / -tq vs eye-before-*): iris proportion is
anatomical (about 40 % of the aperture width, thin sclera line above
the iris, sclera visible at both canthi), the pink gap wedges and the
red caruncle slabs of the earlier fits are gone front-on, and the
cornea gives a separate highlight. Caveat: at the three-quarter angle
the far eye still shows a pink-red segment at its inner side — the
proxy texture paints the caruncle as a hard wedge, and at oblique
angles that wedge rotates into view; fixing it needs texture
repainting, not geometry. What remains is the proxy texture itself: flat
painted iris, oversized black pupil disc, no iris fibre structure —
at close-up it still reads as a textured ball, not an eye. Grade:
**fit solved; texture is the ceiling.**

### Task 2 — Teeth, tongue, oral cavity (partial — see the failure note)

Assets: no separate download needed. `helper-upper-teeth` (68 verts),
`helper-lower-teeth` (68), `helper-tongue` (226) are groups inside
the CC0 `base.obj` already registered in `assets/manifest.json`
(MakeHuman bundled assets, CC0 1.0 per the repo LICENSE.md §C).
Rounds 2–5 had been rendering them with flat colours all along; they
had never been measured or shown. Measured at neutral (mm relative to
mouth centre): upper teeth x ±31, y +2.3…+19.2, z −51.6…−5.9; lower
teeth x ±31, y −12.7…+7.8, z −53.2…−8.6; tongue x ±22, y −12.8…+13.6,
z −84.5…−14.3. So the teeth sit in two aligned arches behind the lip
plane and the tongue fills the closed cavity — the raw material is
correctly placed by MakeHuman itself.

Oral cavity: generated inward ellipsoid shell (FacialExpr.MouthCavity),
radii (25, 15.5×(1+0.25·jaw), 27) mm, centre 33 mm behind and 2 mm
below the mouth centre, rotating 0.85× with the jaw; flat dark
material (0.135, 0.045, 0.05). It does its one job: no see-through
head at any tested angle.

**Failure note (the honest headline of this task):** the jaw-open
close-up does **not** read as an open mouth with teeth. What fills the
opening is a wide, skin-pink, flat-fronted curtain with a centre
groove. Eight runs were spent identifying it; it is not the tongue
(proved by extent printouts and a tongue-only render: posed tongue
top −1.8 mm, front −27.3 mm — low and back, correct), not the cavity
(dark, and shaped differently), and not the pocket floor behind the
lip plane (a targeted drop of those verts in run 8 changed nothing).
It is the body mesh's own mouth-pocket wall: the MH mouth is a
shallow pocket whose inner wall is skin-textured; when the jaw field
rotates the lower face, the pocket unfolds and its wall rotates into
the opening, in front of the teeth (teeth front at z −5.9 mm, behind
the pocket wall). The teeth therefore never become visible in a
front close-up even though every component measures correctly. The
fix is not another field tweak: the pocket interior needs to be
remodelled (excise the pocket wall and bridge the lips to a real
cavity + teeth volume) — out of scope for this round. Grade:
**assets present, measured, fitted; open-mouth read fails on the
base mesh's mouth construction.** The jaw itself now opens cleanly
(see task 3), the chin/lips deform without tearing, and /i/ /u/
shapes (small openings) read acceptably.

### Task 3 — Expressions on the MH topology

Data source check: MakeHuman ships **no facial expression morph
targets** — its expressions are poseunits (BVH bone motion), and this
mesh carries no skin weights, so there was nothing to import. The
fallback the task allowed was used: the main pipeline's six drivers
rebuilt procedurally on the MH topology (`FacialExpr.cs`), same names
and 0..1 weight convention as the hand-written cage's driver set in
`src/AdamAndEve.Rendering/BlendShapes.cs` / `HeadCage.fs`
(`smile / brow-raise / brow-lower / jaw-open / blink / squint`).

| Mainline driver | MH-topology implementation |
|---|---|
| blink | Lid verts (body, within 0.36 dm of the eye centre, front hemisphere) rotated about the eye centre's X axis by a polar-angle Gaussian field: upper lid +48° at the margin band (φ≈16°), lower lid −10° (φ≈−32°); lashes ride their .mhclo anchors, offsets rotated 0.45× and tucked to 30 % length at full blink |
| squint | Same lid mechanism at 0.35× (upper) / 0.9× (lower) + cheek raise field |
| jaw-open | Rotation about the anatomical TMJ pivot (mouth height, 52 mm behind the lip plane) by 28° × per-vertex weight: lower teeth w=1, tongue w=0.35 + vertical squash ×0.5 about its own centre + settle (−10 mm, −12 mm), body by a smooth field in pivot-relative Y and distance, lower-lip band/mouth floor rigid (w→1 in the mouth zone), neck behind the pivot held |
| smile | Mouth corners (extreme-x lip-band verts) translated (+0.13 out, +0.085 up, −0.055 back) with a Gaussian field, lip band dragged at 0.55×, cheek lift |
| brow-raise | Brow band +Y Gaussian field |
| brow-lower | Inner brow down + toward the midline |
| lip-round (not a mainline driver; vowel /u/ only) | Lip band protruded + drawn toward the mouth centre |

Pivot finding worth keeping: the `joint-jaw` group centroid measures
(+0.6, −21.8, −14.2) mm relative to the mouth centre — the middle of
the jaw body, **not** the hinge. Rounds 2–6 rotated around it: the
lower teeth arced *up* through the palate (posed top +22.1 mm) and
the mouth floor thrust forward. The anatomical pivot above fixed the
arc (posed lower teeth y −30.1…+7.1, z staying behind the lip plane).

Expression sheet verdicts (expressions-round6.png, looked at):
neutral clean; blink closes fully with a readable lash line (residual
defect: a faint dotted fan of lash cards over the inner brow at full
blink — reduced over three iterations, not eliminated); smile
recognisable, gentle; brow-lower clearly reads (glare); squint
recognisable (lids narrow, cheeks raise); brow-raise is subtle —
with no brow hair and a smooth forehead it is the weakest of the six;
jaw-open deforms cleanly but inherits the task-2 mouth-pocket
failure. No mesh tearing in any of the seven. Grade: **system works
and is mapped; blink lashes and brow-raise are weak, jaw-open's
interior is task 2's failure, not the driver's.**

### Task 4 — Vocal folds: Chimera assessed, NOT built (blocked)

The Chimera repository (github.com/jamesondh/chimera-vocal-synth,
MIT) was cloned to `/tmp/chimera-vocal-synth` for assessment. The
clone's contents then failed the environment's execution-risk check,
and the resulting security notice prohibits running, building,
importing or loading any code from that clone (read-only text review
permitted). Per instructions this is reported, not worked around:
**no .wav exists this round, and nothing else was substituted.**

What read-only review established (README.md, docs/architecture.md):
a Rust workspace; the engine couples an FDTD air-column tract with a
mass–spring glottal valve; the native CLI (`chimera-cli`) has offline
render commands including `render vowels`; the control surface is
articulator gestures (jaw, lips, tongue body/dorsum, velum), glottal
abduction, lung pressure, and f0 via a tension factor Q; vowel
targets are calibrated to Hillenbrand 1995 formants. That control set
maps cleanly onto task 3's drivers. The vowel mouth-shape half of the
deliverable was produced (renders6/vowel-a/i/u.png):

| Vowel | Expression pose | Chimera-side parameters it would drive (from architecture.md's control set; values are the mapping, not a run) |
|---|---|---|
| /a/ | jaw-open 0.85 | jaw gesture high, tongue body low/back, lips neutral; F1 high / F2 mid per Hillenbrand targets |
| /i/ | smile 0.7 + jaw-open 0.22 | lips spread, tongue body high/front, jaw low; F1 low / F2 high |
| /u/ | lip-round 1.0 + jaw-open 0.30 | lips rounded/protruded, tongue body high/back, velum neutral; F1/F2 low |

To finish this task, a user decision is needed: approve building the
third-party Chimera code (then: `cargo run --release -p chimera-cli --
render vowels`, verify the .wav, and record the actual parameter
values used). Until then the audio half is **not done, blocked at
the build step by policy, not by the code.**

#### Task 4 addendum (2026-12-22, later the same day): approved, built, rendered

The user approved building and running Chimera explicitly
(2026-12-22 14:05 JST, after the block above was reported to him).
The /tmp clone was gone, so the repo was re-cloned to
`~/workspace/chimera-vocal-synth` (kept outside this repo). No Rust
toolchain existed on the box: rustup minimal stable was installed
(the first install silently corrupted — component rename error,
`rustc -vV` failed — fixed by a clean uninstall/reinstall;
rustc/cargo 1.100.1 verified before building).

Commands that ran:

- `cargo run --release -p chimera-cli -- render vowels` — built in
  1m52s, rendered the male vowel set: 6.0 s, peak 0.325, engine's own
  YIN f0 109.1–110.5 Hz across all ten vowels.
- `chimera render notes glide-a.json …/pitch-glide-a male` — a
  13-note melisma staircase on /ɑ/, MIDI 45→57 (110→220 Hz),
  0.25 s per semitone at 240 bpm, vibrato 0, final note held 2 beats.

Deliverables in `renders6/audio/` (48 kHz, 16-bit mono PCM):

| File | Duration | Peak | RMS | Check |
|---|---|---|---|---|
| vowel-a.wav (/ɑ/) | 0.44 s | 0.260 | 0.113 | sustained f0 110.3 Hz (autocorr.) |
| vowel-i.wav | 0.44 s | 0.212 | 0.078 | sustained f0 110.1 Hz |
| vowel-u.wav | 0.44 s | 0.184 | 0.067 | sustained f0 109.8 Hz |
| pitch-glide-a.wav | 4.20 s | 0.750 | 0.263 | f0 117.6 → 161.1 → 218.2 Hz across the file |
| vowels-full-male.wav | 6.00 s | 0.325 | 0.095 | the un-sliced `render vowels` output |

The three vowel files are steady-state slices of the full render
(each vowel occupies a 0.6 s segment, gate open for its first
0.48 s; slices start 0.06 s in). The CLI's own LPC formant readout
for the three: /i/ 338/2266/2940, /ɑ/ 698/1322/2560, /u/
354/964/2279 Hz — the expected high-F2 /i/, low-F1/F2 /u/ pattern.

Deviations from the mapping table above, stated plainly:

1. The table's "/a/" is Chimera's /ɑ/: the engine's vowel set has no
   plain /a/. Same vowel the round-6 mouth-shape row described.
2. Nobody hand-dialled lung pressure or tension for the vowel
   renders: `render vowels` drives the engine's embedded,
   Hillenbrand-1995-calibrated articulation table at a fixed source
   (f0 110 Hz, male body). The CLI exposes no per-render pressure /
   tension knobs for this command; the table above therefore maps
   onto the engine's calibrated gestures, not onto values set here.
   (The notes path does set a source patch internally — pressure
   9.0, tension 0.55, per `crates/chimera-cli/src/render.rs`.)
3. The "glide" is a melisma semitone staircase planned by the song
   planner, not a continuous portamento curve; at 0.25 s/step it
   reads as steps under analysis (f0 plateaus), however smooth it
   may sound.

**Task 4 status: done, with the three deviations above.** The audio
is a physical-model phonation sample set (FDTD tract + mass–spring
glottal valve), not a recording and not another synth substituted
in.

#### Task 4 addendum 2 (2026-12-22): lung pressure and tension are now dials

The user asked for deviation 2 above to be fixed: "肺压和张力你给他
整进去呗" — make lung pressure and tension settable and render
samples where the difference is audible.

What changed (in the Chimera clone at `~/workspace/chimera-vocal-synth`,
outside this repo; engine crate untouched, no physics forked):
`render vowels` gained `--pressure <cmH2O>` and `--tension <0..1>`
flags (`vowel_args` in `crates/chimera-cli/src/render.rs`, usage line
in `main.rs`). The flags feed `SourcePatch { pressure, tension }`
alongside the existing f0. With no flags the render is unchanged —
verified sample-identical to the addendum-1 `vowels-full-male.wav`
(max abs diff 0). New unit test `vowel_cli_tests` passes.

The parameters, from the engine source (`crates/chimera/src/voice/
human_voice.rs`):

- `pressure` — lung pressure while breathing out, **cmH₂O**
  (`VoiceSource.pressure`). Engine default 7.2. Vocal effort is
  derived as `clamp((|p| − 2.2)/10, 0, 1)`, so ≈2.2 cmH₂O is the
  model's phonation threshold and effort saturates at 12.2.
- `tension` — dimensionless **0 lax … 1 pressed** (`VoiceSource.tension`,
  default 0.5). In `apply_source` it sets the glottal pulse shape:
  open quotient `0.78 − 0.36·T + body.open_phase`, closure sharpness
  `clamp(0.4·T + 1.375·max(0, T−0.6) + 0.8·bright, 0, 1)`, skew
  `0.56 + 0.16·T + 0.2·bright`.

Grid (baseline = the notes path's internal patch, 9.0 / 0.55;
low pressure 4.5 → effort 0.23; high pressure 15 → effort clamped
1.0; tension 0.20 / 0.85, inside the documented 0..1). Each set is a
full `render vowels male` run; the three vowels are steady-state
slices cut exactly as in addendum 1 (0.44 s from segment start
+0.06 s). Deliverables in `renders6/audio/params/`, all 48 kHz /
16-bit mono, measured with the same autocorrelation/FFT pass:

| File | Peak | RMS | f0 (Hz) | H1−H2 (dB) | >2 kHz (dB) |
|---|---|---|---|---|---|
| i-p09-t055 (base) | 0.335 | 0.104 | 110.0 | −1.7 | −19.5 |
| a-p09-t055 (base) | 0.436 | 0.171 | 110.3 | −0.1 | −23.7 |
| u-p09-t055 (base) | 0.264 | 0.092 | 109.8 | −0.8 | −26.3 |
| i-p045-t055 | 0.122 | 0.046 | 110.0 | +0.2 | −22.1 |
| a-p045-t055 | 0.151 | 0.064 | 110.3 | +1.9 | −24.5 |
| u-p045-t055 | 0.110 | 0.040 | 109.8 | +1.3 | −29.0 |
| i-p15-t055 | 0.511 | 0.179 | 110.0 | −3.0 | −18.5 |
| a-p15-t055 | 0.750 | 0.295 | 110.3 | −1.5 | −24.9 |
| u-p15-t055 | 0.432 | 0.154 | 109.8 | −2.4 | −26.3 |
| i-p09-t020 | 0.244 | 0.091 | 110.0 | +1.7 | −22.2 |
| a-p09-t020 | 0.290 | 0.103 | 110.3 | +3.4 | −21.0 |
| u-p09-t020 | 0.182 | 0.073 | 109.8 | +3.0 | −26.3 |
| i-p09-t085 | 0.436 | 0.124 | 110.0 | −3.7 | −8.9 |
| a-p09-t085 | 0.750 | 0.247 | 110.3 | −2.3 | −18.6 |
| u-p09-t085 | 0.385 | 0.112 | 109.7 | −3.2 | −18.3 |

Findings, measured not asserted:

1. **Pressure works as physics says.** Peak and RMS rise strictly
   monotonically with pressure in all three vowels (RMS /ɑ/:
   0.064 → 0.171 → 0.295 for 4.5 → 9 → 15 cmH₂O). Louder and more
   effortful, f0 untouched.
2. **Tension does not move f0 in this engine — the round-6 mapping
   table's "f0 via a tension factor Q" is wrong for the code path
   actually used, and is corrected here.** Measured f0 is
   109.7–110.3 Hz at tension 0.20, 0.55 and 0.85 alike. Source:
   `ParametricGlottis` advances its phase at `params.f0`
   (`crates/chimera/src/sources/glottis.rs`), which `HumanVoice`
   sets from `source.f0` only; tension never enters the pitch path.
   The tension-Q feedback controller in `docs/architecture.md` §2
   belongs to the two-mass fold source, which the human voice does
   not use. What tension audibly does instead is voice quality,
   and it measures cleanly: H1−H2 falls monotonically with tension
   in every vowel (e.g. /ɑ/ +3.4 → −0.1 → −2.3 dB — the falling
   open quotient weakening H1 against H2), and >2 kHz energy jumps
   at T = 0.85 (sharper closure; /i/ −22.2 → −8.9 dB across the
   range). One non-monotonic point, recorded as-is: /ɑ/'s >2 kHz
   figure dips at T = 0.55 (−21.0 → −23.7 → −18.6 dB). If
   pitch-from-tension is wanted later it has to be a control-layer
   coupling (drive f0 alongside tension), not an engine parameter;
   not done here.
3. Tension also raises RMS at fixed pressure (T 0.20 → 0.85, /ɑ/
   0.103 → 0.247): a pressed voice is louder per unit lung
   pressure in this model, via the sharper-closing pulse.

### Task 5 — Skin detail: texel-density baseline + tileable detail layer

Baseline (measured on the 2048² MH atlas): body triangles in the
face-front region (y 5.85–7.65 dm, z > 0.80, |x| < 0.90) cover UV area
0.0559 of the atlas = 234,257 px for 52,211 mm² of surface →
**4.5 px/mm² ≈ 2.12 px/mm linear** (whole body: 1.27 px/mm; atlas UV
coverage 62.4 %). A 0.3–0.5 mm pore is under one texel: the "painted
spots" look is arithmetic, not a shading bug.

High-res source hunt (negative result, recorded as required): the MH
community skin packs are the same 2048 atlas, diffuse-only; ICT-
FaceKit is MIT but its textures belong to its own topology and its
full model carries a separate USC licence — nothing 2K/4K exists that
can be registered and dropped onto the MH atlas. No AI-upscaled image
was used or passed off as a source asset.

Detail layer (`TileableDetail.cs` + the detail path in
`Renderer6.cs`): a 512² tileable set baked from geometry, not noise
alone — ≈3,400 pores per tile on a 58×58 jittered lattice (tile ≈
23 mm of skin at the chosen density, pore spacing ≈0.4 mm, radius
0.08–0.17 mm, Gaussian depression + raised rim), plus two periodic
value-noise octaves for sub-pore grain. Three channels out:
`detail_normal.png` (Sobel on the height field, periodic differences),
`detail_rough.png` (0.5-centred: pores rougher, sebum patches
smoother), `detail_albedo.png` (0.5-centred: pores darker, fine
mottle). In the shader the layer is sampled on a second UV set (base
UV × 26, frac) and masked to head/neck in world space (radial falloff
from the head frame + neck fade), so it never crosses an atlas seam —
the seam problem is sidestepped by construction, at the cost of the
mask edge being a world-space band rather than an anatomical one.
Blending: normals by UDN (`normalize(nt.xy + d.xy, nt.z · d.z)`)
*instead of* the round-5 micro-normal when the detail layer is on
(the two stacked read as orange peel); roughness multiplied
(0.82 + 0.36·R); albedo multiplied (0.90 + 0.20·R); master strength
0.6 after three iterations (1.0 read as dirt, 0.85 as sandpaper).

Verdict (detail-before/after, same framing): at the cheek close-up
the surface now carries fine structure at the pore scale that reacts
to light direction instead of sitting in the albedo — the "printed
spots" read is gone. It does **not** read as true pores: the
distribution is too uniform, every pore is the same Gaussian family,
and there are no larger features (fine lines, hair follicles, pore
size variation by region). The layer solves the 0.1–0.5 mm band of
the problem; the 0.5–3 mm band (where a real 4K scan carries its
information) is still empty, and the base diffuse's 2.12 px/mm still
caps everything above that. Grade: **real improvement at one scale
band; not a substitute for a high-resolution scan texture, and not
claimed as one.**

### Round-6 deliverables

- `contact-sheet-round6.png` — eye close-ups before/after (front +
  three-quarter), jaw-open close-up, cheek detail before/after.
- `expressions-round6.png` — neutral + six drivers, three vowel
  mouth shapes.
- `renders6/` — all single renders + `derived/` detail set.
- No .wav (task 4, blocked — see above). GitHub untouched this round.

## Round 7 (2026-12-22): expression smoothness + mouth pocket surgery

Two targets from the user's round-6 review: (1) expression changes
were "not smooth at all" on the round-6 expression sheet; (2) the
round-6 task-2 failure — jaw-open showed a pink membrane instead of
teeth/tongue/cavity. Both fixed in `FacialExpr.cs` (round-6 file
`FacialExpr6.cs` is a frozen copy, untouched), `MouthSurgery.cs`,
and the new driver `Round7.cs` (renders to `renders7/`).

### Task 1 — Smoothness: what the mechanism actually was

The brief's three suspected causes were only partly the real ones.
Measured against the code:

1. **Not the falloffs (mostly).** The radial falloffs were already
   smoothstep; the genuinely hard discontinuities were *gates*:
   `LidAngle`'s hard clamp, a hard box gate on the brows, hard
   z-gates on the neck/jaw deltas, hard box gates in smile and
   lip-round, and a `Max()` in the jaw boost.
2. **The real step source: delta-field diffusion.** Round 6 smoothed
   each driver's *displacement vectors* with 4 umbrella rounds
   (λ=0.35). For the rotational drivers (jaw, blink, squint) the
   vector average of two rotations about the same centre is a
   shorter, off-path vector — the field shrinks toward the rotation
   centre's chord, and the shrink varies per-vertex, which is
   exactly the crease/banding the user pointed at.
3. **A bug hiding in the boost:** `JawParts`' top fade was meant to
   run from full boost at the lower-lip margin (+0.5 mm) to zero at
   +1.6 mm, but the constants were written 10× too small
   (0.0016/0.0011 instead of 0.016/0.011 in dm) — the "fade" was a
   0.11 mm cliff at the mouth centre. This class of error (dm vs
   mm, factor 10) recurred four times in this round's own new code
   before being caught by measurement each time; every constant
   below is stated with its unit.

**Fix (parameter-field diffusion):** rotational drivers now diffuse
their *parameters*, not their deltas — a scalar weight field for
the jaw (`JawW`), and per-eye lid angle fields θ (upper/lower ×
left/right) for blink/squint — and the rotation is applied exactly
afterwards, so no chord shrink exists anywhere. Translational
drivers keep delta diffusion. All diffusion: umbrella λ=0.5,
8 rounds, support = verts above 2 % of peak dilated by 6 rings,
peak re-normalisation capped at ×1.15 (the cap matters: uncapped
24-round diffusion pushed ballooned-edge counts from the 85
baseline to 156; the chosen setting measures 97). All falloffs and
gates are now C2 quintic (`smootherstep`); the jaw boost's `Max()`
is a smooth max (sqrt form, k=0.04). Cross-driver combination:
drivers are still summed, but every field is C2 and
support-overlapping, so overlaps blend through the fields
themselves rather than through a hard sum of truncated deltas;
no separate cross-term pass was needed once the fields stopped
being truncated — recorded as a finding, not assumed.

**Acceptance (new protocol, as briefed):** interpolation bands at
weights 0 / 0.25 / 0.5 / 0.75 / 1.0 for smile, blink, jaw-open,
inspected frame by frame. Blink: lid margin travels continuously,
no crease band (round 6's artefact). Smile: continuous. Jaw: lip
and chin motion continuous; interior *visibility* steps between
the 0.5 and 0.75 frames — that is task 2's per-pose cull threshold
crossing, not a deformation discontinuity (see below).

### Task 2 — The membrane: round 6's diagnosis was the minor half

Round 6 blamed the pocket's inner wall unfolding in front of the
teeth. Band-coloured diagnostics (Diag7j: faces coloured by
*neutral* y) showed the membrane is mostly **the lip fold band
itself** (neutral y ∈ [−3, +3] mm): the mouth is one continuous
surface folded at the contact line, and opening the jaw requires
that band to *part along the contact line*. Three stacked causes:

1. The jaw boost's y-gate (`y < Mouth.Y`) never reached the lip
   margin verts (margin at +0..+2.5 mm); measured margin delta was
   −6..−10 mm against −19..−25 mm just below it.
2. Delta diffusion averaged the margin's delta away (−19 → −8 mm).
   The parameter-field rewrite (task 1) removed this.
3. The fold band is a **single shared vertex row**: the mouth-line
   row (vert 494 in the Eve build) is one vertex row serving both
   lips (neighbours: upper row 493, lower row 513). Any per-vertex
   weight leaves the band's quads stretched across the opening —
   measured worst quad 24 mm tall posed (Diag7k face 449: top vert
   jawW 0.14, bottom row 0.87–0.94). Hard topological splits were
   tried twice (hop-count BFS, then euclidean Dijkstra watershed);
   both just relocated the stretched row to the boundary. A single
   row of quads *must* span the opening geometrically — it can
   only be blended open or culled.

**Final mechanism, three layers:**

- **JawParts split + measured row fade.** `JawParts` returns
  (Base, Boost) separately. Boost top fade now uses the measured
  row positions (Diag7h): full at the lower margin row (+0.5 mm),
  zero at the upper margin row (+1.6 mm):
  `Quintic((My + 0.016 − p.Y) / 0.011)` (dm).
- **Fold blend in the jaw weight field.** Front lip surface
  (z > Mz + 1.5 mm): the row fade decides (on the front surface, y
  separates the rows cleanly). Inner fold lining: a 4 mm ramp on
  the difference of two euclidean-edge Dijkstra distance fields
  (skull seeds y > +3 mm, jaw seeds y < −3 mm). Result on probes:
  margin rows jawW = 1.00, fold row 0.64, upper row 0.99→skull
  side as designed; 137 band verts re-set.
- **Per-pose stretched-face cull** (`Round7.DropStretched`):
  quads with ≥3 verts inside the fold box (|x−Mx| < 29 mm,
  y ∈ [My−6, My+4] mm, z > Mz−10 mm) and centroid |x−Mx| < 25 mm
  are dropped when their posed height exceeds 11 mm *and* 2.8×
  their neutral height. Counts: 19 / 33 / 44 quads at jaw
  0.25 / 0.5 / 1.0. The centroid gate exists because an earlier
  version culled cheek-wall quads and punched see-through holes
  at the mouth corners (that failure is in the iteration record).

Supporting changes: tongue jaw weight 0.35 → 0.8 and its posed
drop deepened (−0.16 dm squash offset) so the tongue body sits at
y −23.5..−5.7 mm, front tip 20 mm behind the mouth plane at full
open; cavity shell moved back/down (centre z −0.58, y −0.06 dm;
radii (0.27, 0.16, 0.26)) and darkened in Round7's materials
(albedo (0.07, 0.02, 0.025), roughness 0.95) — it is a backdrop,
not a visible surface. Teeth material is double-sided (no visual
change; the upper arch's black zigzag is its own back-lit
underside geometry, not culling).

**Surgery regression, found and fixed:** the pocket component's
mucosa tint (round 6) leaked onto the neutral face — large
red-brown blotches under both mouth corners. A/B renders bisected
it: wall tint off → blotches stay; component tint off → clean.
The tinted verts were the submandibular surface (inside every
positional guard — it sits within the mouth's bounding box),
reached by the component flood exiting through the mouth corner.
Fix: flood ring limit 8 → 3 (pocket interior is 2–3 rings from
the wall; the exterior path needs ≥5), tint x-guard tightened to
|x−Mx| < 0.24 dm, boundary verts (shared with non-component
faces) no longer tinted at all. Tinted verts 563 → 118. Neutral
front now matches round 6.

### Honest grading

- **Target 1: achieved.** Bands are continuous for smile and
  blink with no crease artefacts; jaw deformation is continuous,
  with a documented visibility step from the cull between 0.5 and
  0.75. Brow-raise remains the weakest driver (as in round 6):
  the forehead has no wrinkle mechanism, so the raise reads
  mostly at the brow ridge.
- **Target 2: structurally achieved, visually coarse.** The
  briefed sight path holds at 0.5 and 1.0 — lip → teeth → tongue
  low behind the teeth → dark cavity — no membrane, no
  see-through. But: the teeth read as a coarse low-poly arch
  (the MH teeth helpers carry 68 verts per arch; the visible band
  is mostly the back-lit underside), the lower arch reads as a
  white bowl, at jaw 0.5 the tongue's front-top point pokes up
  mid-opening, a few sub-threshold stretched strips remain at
  0.75, and the three-quarter view shows a small grey gap at the
  far mouth corner. These are asset-resolution and single-row
  topology limits, not tuning misses; the next real step is a
  purpose-built mouth (modelled teeth at arch resolution, a
  separate lip-margin loop), which is mainline work, not spike
  work.
- The four factor-10 constant errors this round (seed threshold,
  override band, lift cap, top fade) were all caught by numeric
  probes against renders, none by reading the code. The probes
  (Diag7h–m) are kept in the tree as the record.

### Round-7 deliverables

- `contact-sheet-round7.png` — smile / blink / jaw interpolation
  bands (5 frames each) + jaw-open 0.5 / 1.0 close-ups + front.
- `expressions-round7.png` — neutral + six drivers + round-7
  neutral front (surgery regression check).
- `renders7/` — all single renders (bands, expressions, mouth
  close-ups, neutral front).
- Code: `FacialExpr.cs` (parameter fields, fold blend),
  `Round7.cs` (driver + per-pose cull), `MouthSurgery.cs` (tint
  containment), `Diag7h–m` (diagnostics). `FacialExpr6.cs`
  untouched. GitHub untouched this round.

## Round 8 (2026-12-22): soft tissue + cloth — the "Jiggle: On" showcase, methods only

Prompted by an r/TopologyAI showcase post ("Jiggle: On",
u/clockwork_blue): a rigid strap cinching into abdominal soft
tissue labelled 1.1 ms, and 730 dancers' cloth labelled 1.8 ms via
"20 baked + 80 skinned" reuse. The author has NOT open-sourced it
(WIP, "open source later"), so what was copied is the *method*, not
code — stated plainly because the user's instruction was "抄吧"
(copy it). The one reusable reference on file was the VNyan
SoftBody Suite (MIT, XPBD route, from the round-2 research): used
for method and parameter framing only, no code taken. New files:
`SoftTissue.cs`, `ClothSim.cs`, `BodySdf.cs`, `Round8.cs`
(renders to `renders8/`), diagnostics `Diag8*.cs`. Not pushed to
GitHub this round (per brief).

### BodySdf: the sign field took three attempts (the round's main finding)

`BodySdf` generalises round 3's `HeadSdf` to caller-supplied
regions (torso; hips/legs). Distances were never the problem —
Ericson closest-point in a narrow band, as before. The SIGN went
wrong twice, in two different mechanisms, and both failures were
caught by numeric probes (13 known inside/outside sample points),
not by looking:

1. **Flood fill + global probe flip (first cut).** Far-field sign
   from a border flood fill (correct where it reached), band sign
   from the closest triangle's normal. MH winding makes the
   normals point inward, inverting the band signs; the build then
   flipped the WHOLE field when the probe sampled positive — the
   probe lives in the band, so the flip fixed the band and
   inverted a far field that was already right. Legs ended up
   signed inside-out (thigh interior +0.203, open air −0.450) and
   the skirt was sucked into the body. The torso fill had
   additionally leaked into the interior through the grid-boundary
   openings where the surface is cut.
2. **Single-axis ray parity (second cut).** Band fixed by flipping
   only the band signs (orientation detected from the probe and
   its closest triangle). Far field by +y ray-crossing parity —
   but a ray from inside the pelvis exits through the region's
   waist cut and counts zero crossings: pelvis centre sampled
   +0.244, wrong.
3. **What shipped:** band sign with probe-detected normal
   orientation (band only), far field = majority vote of ray
   parity along +x, +y, +z (a cut opens at most one axis; the
   sideways rays cross closed side walls). All 13 probes correct:
   thigh interior −0.428, between the legs +0.334, pelvis centre
   −0.431, torso interior −0.42, open air +0.42/+0.45. Near the
   surface (|d| ≤ band) the band sign rules, which is the only
   zone callers consume; residual parity errors can survive near
   region cuts in the far field and are harmless there.

### Target 1 — soft tissue (`SoftTissue.cs`)

Surface patch over chest + abdomen: 1,129 particles selected from
the body verts by two Gaussian height bands × a facing weight,
feathered back into the mesh on write-out. Dynamics per 1/120 s
step: damped anchor springs (semi-implicit; the anchors are the
posed skeleton positions, so at rest the deviation is identically
zero — there is deliberately no gravity term, the rest shape IS
the gravity equilibrium, and only deviations are simulated), PBD
distance constraints over the patch's own mesh edges (2,178,
stiffness 0.45, 3 iterations), per-height-row cross-section area
preservation grouped into belly/chest volumes, and an SDF depth
floor (torso field, max sink 0.34 dm).

- **Neutral regression: max deviation 0.0000 dm after 1.0 s idle.**
  Exact, not "small": with anchors at rest and no excitation the
  springs sit at their minimum and the volume rows measure their
  own rest areas.
- **Strap (the showcase's shot):** an ellipse-normalised radius
  clamp at band centre y = 1.45, half-width 0.30, quintic edge;
  depth 0 → 0.30 dm over 1 s, hold, release over 0.7 s. Clamped
  rows are excluded from the volume rescale, so their displaced
  area is redistributed to the free rows of the belly group —
  flesh piles above and below the band and the shape recovers on
  release (after-frame is pixel-equivalent to before). Two
  corrections during iteration: the rescale centre per row is the
  (min+max)/2 of the row's z, not the particle mean (front/back
  sampling density differs and the mean dragged the centre); and
  the redistribution is weighted by proximity to the band
  (0.25 + 0.75·exp(−(d/0.55)²)) — the uniform version inflated
  the whole belly group like a balloon instead of piling rolls
  next to the strap. Grip: particle velocity inside the band is
  damped ×(1 − 0.45·falloff) per step while cinched.
- **Strap rendering:** the first cut built the band from a
  measured radius table (13 heights × 48 angle bins) and the skin
  poked through it in islands — bin quantisation leaves a
  revolution surface inside the real surface wherever the
  cross-section is not star-shaped about the table's axis. The
  table was deleted, not patched: the strap is now the body's own
  quads in the band (1,280 quads), rendered from the posed
  positions offset 0.02 dm along posed vertex normals, with y
  locked to rest heights so the tissue's vertical drift cannot
  tear the band's edge into teeth. What remains visible at the
  deepest frame is flesh spilling OVER the band's lower edge in
  quad-sized wedges — that is the volume bulge crossing the edge,
  at mesh resolution; it is not penetration (the band's own
  surface is continuous everywhere).
- **Jiggle (step drop, −0.34 dm in 0.09 s):** three tiers from
  f/ζ — soft 1.9 Hz/0.05 (k = 143, c = 1.19), mid 2.8/0.16
  (310, 5.63), stiff 4.6/0.40 (835, 23.12). Measured peak front
  deviation and settle-to-10 % time: soft 0.288 dm @ 0.59 s,
  settle 0.72 s; mid 0.210 @ 0.50 s, 0.77 s; stiff 0.115 @
  0.43 s, 0.58 s. Peak chest and peak belly print the same value
  per tier because the patch's lag under a rigid drop is nearly
  rigid-body; the differential flesh motion is second-order here.
  Honest grading of the stills: each tier is rendered at its own
  peak, and the contrast is legible but subtle in a still — the
  2.5× difference lives in the time series (peak/settle), not in
  a dramatic silhouette change. A common-instant render (first
  cut) hid even that; own-peak snapshots replaced it.

### Target 2 — cloth (`ClothSim.cs`)

A-line skirt for Eve: 12 rings × 56 segments = 672 particles,
3,752 constraints (structural 0.9, shear 0.7, bend 0.35, 10
iterations, 1/120 s). Pattern: measured torso ellipse near the
body blending to the circular two-leg envelope below y = −0.8,
gap 0.055 at the waistband growing to +0.85 flare at the hem
(y 0.62 → −2.93). Collision: the hips/legs `BodySdf` sampled in
the body-local frame (the turntable move is rigid: rotation about
(0, ·, 0.25) + lateral sway, inverted exactly for sampling);
particles are held at SDF ≥ 0.045. **Self-collision is only that
thickness offset — no cloth-vs-cloth solve; stated simplification,
as briefed.**

- **Pinned-ring defect (found by measurement, fixed):** the
  ellipse underestimates the real cross-section at the diagonals
  (rounded-rectangle corners) by up to 0.11 dm, so the pinned
  waistband ring sat INSIDE the body and the skin bit scallops
  out of the skirt's top edge. `MinSdf()` had excluded the pinned
  ring, which is why the diagnostic said 0.045 while the render
  was wrong. Fix: every pattern segment's radius is floored at
  the body's measured radial extent along its own direction
  (0.995 direction cone, 2.1 dm cap to keep arm verts out) + gap
  + collision offset; `MinSdfPinned()` now reports the ring
  separately: **−0.001 dm** (at the surface, inside grid
  quantisation) vs free-cloth min **+0.045** in every frame.
- **Sequence:** settle 0.9 s → turntable 55° in 1.15 s with sway
  0.18·sin(πp) → overshoot frame 0.25 s after the stop (hem swung
  past, fold ridge on the trailing side) → final settle. No leg
  penetration in any frame (min SDF above), folds form on the
  trailing side mid-turn and relax. Known cloth residuals: the
  hem stretches below its rest length under gravity (PBD at
  k = 0.9 is not inextensible; hem ring y-span reaches −3.48
  against a −2.93 pattern hem where it rests on the legs), and
  with thickness-only self-collision, deep folds can interleave
  in principle — not observed in this sequence.

### Performance — measured, and the honest comparison with the post

Step cost = Stopwatch around the `Step` calls only, this VM
(shared vCPU), single-threaded unoptimised C# (no SIMD, no SoA),
120 Hz substeps. Three full runs measured; ranges are run-to-run,
not cherry-picked:

| sim | particles / constraints | iterations | ms per step (120 Hz) | ms per 60 fps frame (2 steps) |
|---|---|---|---|---|
| soft tissue | 1,129 / 2,178 edges + rows | 3 | 0.30–0.35 | 0.61–0.69 |
| cloth | 672 / 3,752 | 10 | 1.26–1.41 | 2.51–2.83 |
| **one character, both** | | | | **≈ 3.1–3.5** |

Against the post's labels, graded by what is actually comparable:

- **Soft tissue, nominally under their 1.1 ms — not the same
  problem.** Ours is a 1,129-particle SURFACE patch with springs
  and row-area preservation; a production soft-tissue system is
  volumetric (tetrahedral FEM/XPBD, full body, collision against
  the skeleton). Their particle/element count is unknown, ours is
  smaller and cheaper by construction. The number says our step
  is the same order of magnitude as their label; it does not say
  we matched their system.
- **Cloth: we are ~1.4–1.6× their 1.8 ms label for ONE skirt,
  where their label covers a 730-dancer system.** The gap is not
  solver speed, it is their reuse strategy: 20 baked simulations
  + 80 skinned variants amortised across the crowd, so the
  marginal per-dancer cost is a skinning pass. We implemented no
  baking, no skinning reuse, no LOD — one character, full sim.
- **Crowd arithmetic for full simulation (our costs, 60 fps):**
  at ≈3.3 ms per character per frame — whole 16.7 ms frame
  budget: ~5 characters; a realistic 8 ms simulation budget:
  ~2; stepping the cloth at 60 Hz instead of 120 (halves cloth
  cost, total ≈2.0 ms): ~4 in 8 ms. Their 730 is three orders of
  magnitude away and is reached by content reuse, not by a faster
  solver; closing that gap is a baking/skinning pipeline
  project, not a tuning pass. Recorded as such; nothing about
  this round should be read as "crowd-ready".

### Round-8 verdict

Both targets work and are measured. The soft tissue passes its
three acceptance tests exactly as specified (zero neutral
deviation, strap press/bulge/recover, three-tier jiggle with
monotone peaks). The cloth passes its motion sequence with no
penetration, including the pinned ring once measured honestly.
The round's real engineering content is the SDF sign saga:
two plausible sign constructions failed in opposite directions
and only per-point numeric probes separated them — the same
lesson as round 7's unit errors, in a new place. Residuals are
the jiggle stills' subtlety, quad-resolution spill wedges on the
strap, cloth hem stretch, and thickness-only self-collision.
Promotion of either system into the main pipeline (skinning,
real skeletal animation driving the anchors, Godot) is unchanged
future work, not started here.

## Round 9 — face + hair to a standard that survives a portrait-distance look

Brief (2026-12-23): five targets — hair into the portrait pipeline,
identity faces, an eye upgrade, the skin mid-frequency band, and
the ankle white band. Acceptance is portrait-distance headshots
(front + three-quarter) standing up to inspection, benchmarked
against the MH default and our own round-7 faces, not against
MetaHuman's scan-grade marketing renders. Five full pipeline
runs were made (plus diagnostic renders); the verdicts below
are from looking at the final renders, not from the numbers alone.
Sheet: `contact-sheet-round9.png`; frames in `renders9/`;
diagnostics in `renders9/diag/`.

### 1. Hair into the portrait pipeline — done, with residuals

Round 4's groom had never been merged into the portrait path; both
figures were bald in `full-body-current.png`. Round9.BuildChar now
runs the groom + HairSim + cap for both specs and every head view
carries hair.

- Adam (crop, 1,700 guide strands): 1,672 strands after culling,
  face-blocker particles 0, settle Δ 0.001, collision violations 0.
- Eve (side part, Length overridden to 3.30 dm): 2,398 strands,
  face-blocker particles 0 by the zone measure; shoulder line
  y 5.25 dm, median tip y 4.79, **1,689/2,398 tips below the
  shoulder line**, lowest tip y 3.58 (1.67 dm past the shoulder).
  Round 4's 2.30 dm read as a bob because the held arc ate the
  length; 3.30 dm reads as long hair in front, three-quarter and
  back views. Residuals carried over from round 4's sim, not
  regressions: settle Δ 0.135 (not fully converged) and 1,439
  collision violations in the long-hair sim.
- One self-inflicted wound, found by looking: a widened stray-cull
  rule added this round (cheek-streak hunting) used a symmetric
  window around EyeY and ate Adam's entire fringe — 95 of 99 culls
  (Diag9e, per-rule counters). The fringe hangs in front of the
  forehead inside that band. The window is now capped at
  EyeY + 0.10; culls returned to 28 (Adam) / 2 (Eve). The Eve cheek
  streak the rule was hunting turned out not to be a strand at all
  (it survived every cull configuration); at zoom it is a small
  dotted card patch at the temple hairline — recorded as a
  residual, not chased further this round.
- Hairline junction remains the weakest area on both heads: cap
  alpha edge + card roots leave small pale notches at the fringe
  line (Adam) and a thin pale strip (Eve). Same artefact class as
  round 4, smaller than the bald state it replaces.

### 2. Identity faces — done

OurParams.Adam9 / Eve9, authored in opposite directions on the
bone axes (full parameter sets in OurParams.cs):

- Adam9 — rectangular head (HeadShape −0.55, HeadOval off), wide
  bony jaw (JawWidth +0.55, ChinBones +0.40), brow ridge
  (BrowRidgeOwn +0.70 after the iteration-2 trim), wider eye
  spacing (+0.18), long projected nose with a hump (+0.30/+0.30/
  +0.22), hollow cheeks (CheekVolume −0.25) under strong cheek
  bones (+0.50), thin lips (−0.30), own-noise asymmetry 0.8.
- Eve9 — oval head (+0.35/+0.40), high cheek bones (+0.60) with
  full apples (+0.65), narrow jaw (−0.45), small recessed chin
  (−0.25/−0.25), closer larger eyes (−0.12/+0.30), short narrow
  upturned nose (−0.30 width, +0.35 point, −0.15 length), fuller
  lips (+0.40 after the iteration-2 trim from +0.50, CupidBow
  +0.30), asymmetry 0.65.

Side-by-side with the round-7 faces in the sheet, the two are
visibly different people and neither is the MH average; the
differences read in bone structure (jaw width, cheek volume, eye
spacing, nose) before they read in surface detail. Not pushed
toward a beautified template in either case.

### 3. Eyes — repaint done; Adam's lid fixed by parameters

IrisPaint repaints both eye textures at 2048² on the original UV
layout (discs detected from the source with EyeFit's own
saturation classifier: green R≈100 px, brown R≈112 px at 1024):
~1,150 radial fibre strokes per iris with per-stroke value/hue
jitter (widened to 0.60–1.45 in iteration 2), 40 crypt wedges, a
zigzag collarette at t≈0.44, a limbal ring (softened to a 0.8 mix
in iteration 2 — the first version read as a doll-like hard ring),
warm flecked sclera with fine veins, and the pupil at 0.32 of the
iris diameter (the MH original is ≈0.44 — oversized; a radial
saturation profile of the source confirms its saturated zone ends
at r≈125–130 px with the pupil hole at ≈55 px). EyeFit's
self-correcting remap (it measures the painted disc and rescales
to the anatomical 12.4 mm) means the smaller painted pupil lands
as intended rather than shrinking the iris.

Close-ups (sheet rows 2–3): the new irises show radial structure
and a darker rim where the old ones are flat photo discs; the win
is clearest in the pupil size and in Adam's. Honest limit: at
extreme close-up the painted iris still reads slightly graphic
against a photo texture — it is better than the flat disc it
replaces, not equal to a scanned iris. Brown-side caveat: the
source's dark disc opposite the iris (detected on the green
texture, R=64 px) was not detected on the brown texture, so the
brown repaint carries no corresponding dark disc; nothing in the
renders exposes it.

Adam's heavy eyelid was a parameter problem and was fixed as one:
EyeSize 0.10 → 0.25 (round ≤8 value → Eve's magnitude), plus
EyeHeight +0.30, BrowShift −0.25 → −0.08, BrowRidgeOwn 0.85 →
0.70, EyeBag 0.15 → 0.05. Iteration 1 (EyeSize alone) still read
half-asleep; the combination opens the eye fully in front and
three-quarter views. Note the heaviness itself is pre-existing
pipeline state — the round-7 Adam baseline shows the same
lid-covered iris — not something round 9 introduced.

### 4. Mid-frequency skin band — done, deliberately subtle

MidDetail adds the missing 0.5–3 mm band alongside round 6's
0.1–0.5 mm detail set: same 512² tiling (26×, ≈23 mm tiles) with
periodic-noise undulation at ≈5.8/2.6/1.35 mm wavelengths, 380
sparse large pores (Ø 0.45–0.85 mm, elliptical, freely placed —
not a lattice) and 46 random-walk fine lines, modulating normal,
roughness and albedo together. Renderer6 weights it by region
(MidRegionWeight): baseline 0.30, forehead 0.55, cheek apples
0.85, nose + alae 0.80 (trimmed from 1.00 — at 1.00 the nose read
crusty/pitted in the cheek close-up), jaw capped 0.35;
MidStrength 0.75 (trimmed from 0.85 in the same pass).

Cheek close-up off/on pair is in the sheet (row 3). The honest
verdict: the band is there and the surface is less uniformly
printed than round 7's, but at portrait distance the difference
is subtle — the 2.5×-class differences live at close-up range.
This target is a texture-resolution-bound improvement, not a
transformation; recorded as such.

### 5. The ankle band — root cause was the UV seam collapse, not SSS, not the texture

The brief's premise (thin-geometry SSS over-transmission) is
wrong, and so were this round's first two texture-side theories.
The correction is recorded here in full because the parent brief
to the user had already repeated the SSS guess.

What the band is not:
- Not SSS. Diag9 measured the ankle: curvature radius is the
  120 mm flat default, thickness 0, SkinOptics delta ratio
  ≈ (0.50, 0.51, 0.51) — neutral. The band is unchanged with SSS
  off and in an albedo-only render, and absent in a flat clay
  render. It lives in texture sampling.
- Not island-edge bleed (first texture theory). The front-ankle
  quads' UVs are small and deep inside the foot island; coverage
  padding changed nothing.
- Not an unpainted strip island (second texture theory). A
  region-paint experiment (foot9b-regions.png) put the strap's
  lower edge in a thin zigzag strip (u 0.326–0.352, v 0.095–0.169)
  whose texels are flat pale — but repainting that strip's exact
  footprint (9,233 texels, fix_diffuse pass) changed nothing, and
  a colour-threshold mask only blotched the foot dorsum (pale foot
  skin is within colour distance 0.10 of the background tone, so
  colour cannot separate feather/strip from skin).

The experiment chain that cornered it (all in renders9/diag/):
region paints bisecting the atlas by colour
(foot9b-regions / -strippaint / -restc / -teethpaint) showed the
strap's teeth sampling u 0.356–0.48 — a region containing no
ankle quads at all by centroid — and a vertex-tint render
(foot9b-tintclass.png, each vertex tinted by its own UV) showed
the ankle's UV field sweeping smoothly across the atlas gap. The
mechanism: **MhMesh.LoadObj collapses UVs to one per position
vertex ("first vt wins"), but base.obj declares 2,262 vertices
with more than one vt — the UV seams** (126 of them in the ankle
zone alone, e.g. vert 6371 with UVs (0.043, 0.166) and
(0.137, 0.145)). A collapsed seam vertex makes the quads on one
side interpolate UVs across the atlas to the other island; at the
ankle the far island is separated by background and the pale
strip, so the seam ring renders as a pale strap with the islands'
stepped outline. Per-corner OBJ data never shows this (each face
is clean), which is why static UV analysis kept missing it.

The fix (SeamSplit.cs): MhMesh now also stores per-corner UVs
(QuadCornerUvs); SeamSplit rebuilds the render mesh over
(vertex, corner-UV) pairs — 14,906 render verts for the portrait
body+helpers set, 1,149 source verts split — and expands the
attached per-vertex arrays (tint / thickness / curvature)
through the split. Two integration details mattered:
- Smooth normals are computed on the unsplit topology and carried
  across (RenderMesh.Normals, honoured by Renderer6 when
  present). Without this, split verts average only their own
  side's faces and every seam becomes a shading seam — visible
  as stepped facets across the forehead, whose island boundary
  crosses it.
- Anything consuming the body mesh's Positions as mesh-indexed
  breaks silently after a split. RenderFull's skirt did exactly
  that (ClothSim.Build fed split positions as the body reference
  → shredded skirt); Built now carries the true morph positions
  (Built.Pos) and the skirt settles at minSdf 0.045 again, the
  round-8 invariant.

Result: foot-before/foot-after in the sheet — the strap is gone
in albedo-only and full-material renders, on both feet and both
figures (full-body portrait). SSS controls are untouched and
shown: ear and chest before/after pairs are identical in
translucency, because the fix changes UV interpolation only. A
faint tone step remains exactly at the ankle seam (the two
islands' painted skin differs slightly) — it reads as an ankle
crease and is the correct hard-seam behaviour. The same collapse
affects every UV seam in the body (wrists, neck, waist, fingers);
the split repairs all of them at once, though the ankle was the
only one crossing unpainted atlas. Rounds 1–8 renders all carry
the defect; only the ankle made it visible.

### Round-9 verdict

Against the round's own bar — headshots that hold up at portrait
distance, a clear step over the MH default and over round 7 —
the five targets land as follows: hair in the pipeline for both
figures with Eve's length actually past the shoulders (measured,
not eyeballed); two faces that read as two specific people; eyes
with structure and an anatomical pupil, and Adam's lid heaviness
removed by parameters; a mid band that is real but subtle at
portrait distance (close-up evidence in the sheet); and the ankle
band eliminated at its actual root cause, which also repairs
every other UV seam in the body. Residuals, plainly: the hairline
junction (cap edge + card roots) is still the weakest area on
both heads; card-rendering ceilings from round 4 persist (helmet
mass from behind, zigzag card tips at the jaw/neck, one dotted
temple card patch on Eve); Eve's long-hair sim keeps round 4's
settle/collision residuals; the mouth's slight teeth sliver at
neutral is pre-existing pipeline state, untouched by this round.
Not pushed to GitHub (the main chat publishes). Nothing here
should be read as game-ready; it is a portrait-distance step,
verified by looking at every delivered frame.
