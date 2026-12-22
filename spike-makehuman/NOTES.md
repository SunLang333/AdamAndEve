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
