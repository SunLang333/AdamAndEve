# Open-source research: what we studied, what we adopted, what we didn't copy

Studied on 2026-12-21, from primary sources (repository licence files and
official project pages), after the first version of this project produced a
long, mask-like head. The point of the exercise was architecture, not assets:
this project still contains no scanned head, no stock mesh, and no code from
any project below.

## Licence findings, code and assets separately

| Project | Code | Assets / data | Consequence here |
|---|---|---|---|
| MakeHuman | AGPL | Bundled assets (base mesh, targets, textures) CC0 1.0, per `LICENSE.md` section C in the official repository | We could legally have shipped its CC0 base mesh. We chose not to, because the project's premise is a procedural head we can explain end to end. Third-party asset packs are *not* covered by that CC0 grant. |
| MPFB2 (MakeHuman plugin for Blender) | GPLv3, to match Blender | Bundled assets CC0, same setup as MakeHuman | Same conclusion. No Python copied; GPL code would also contaminate this codebase's licensing. |
| MB-Lab (ManuelBastioniLAB) | GPLv3 | AGPLv3, and generated models inherit AGPL | Unusable for assets even if we wanted them. The MPFB2 maintainers spell this incompatibility out in their own issue tracker. |
| ICT-FaceKit (USC-ICT) | MIT | MIT, but the identity basis is principal components of light-stage **scans** | Licence-clean, but scan-derived, which this project excludes. Its published part breakdown was still instructive (below). |
| Basel Face Model 2019 | n/a | Non-commercial research only, no distribution, registration required | Excluded outright. |
| FLAME | Mixed | Academic non-commercial licence for most releases; only "FLAME 2023 Open" is CC BY 4.0, with extra use bans | Excluded: scan-trained, and the version-by-version licence split is a trap. |
| Google GNM | Apache 2.0 | Apache 2.0 weights, scan-trained | Excluded on the scan rule, noted as the current state of the art. |

Sources: github.com/makehumancommunity/makehuman (LICENSE.md),
github.com/makehumancommunity/mpfb2 (LICENSE.md),
mb-lab-docs.readthedocs.io/en/latest/license.html,
github.com/USC-ICT/ICT-FaceKit, faces.dmi.unibas.ch/bfm/bfm2019.html,
flame.is.tue.mpg.de/modellicense.html.

## Lessons adopted, and where they landed in the code

1. **Fixed topology with morph-style deformation is the shared spine.**
   MakeHuman, MPFB, ICT and FLAME all keep one topology and move positions.
   We already did this; the rebuild kept it, including for the new hair
   cards, whose lock/layer/segment counts never change.
2. **A face is separate anatomical parts, not one surface.** ICT-FaceKit
   publishes its breakdown — eyeballs, lacrimal fluid, eye occlusion and
   blend meshes, lashes, teeth, gums, tongue — and that list is a diagnosis
   of our first version, where a height field tried to do everything. We
   moved in that direction: recessed eyeballs behind a real aperture, lids
   with a lash line and crease, ears with helix/antihelix/concha/tragus,
   and hair as its own layered system. We did not reach teeth or a mouth
   cavity; jaw-open still shows that gap.
3. **Hair is a cap plus layered cards with alpha strands.** Every production
   guide agrees on the order: scalp cap so skin never shows through, wide
   base locks for volume, narrower breakup, alpha tips at the silhouette.
   `Parts.hairCards` and `Texture.hairCard` implement exactly that, with
   strand-level alpha and per-strand tip lengths.
4. **Edge flow follows muscle loops.** Production topology puts concentric
   loops around the eyes and mouth and keeps poles on the cheekbone and
   temple. Our loft can't do that literally, so we spent the lesson where a
   loft can: feature fields now follow those loops (orbital shelf, alar
   groove, nasolabial fold, under-jaw turn) instead of sitting on the face
   as radial bumps. This is an approximation, and the QA log says so.
5. **Proportions come from measured anthropometry, then stylisation is a
   deliberate offset.** Adult references put head breadth near 147–154 mm,
   bizygomatic breadth near 135–143 mm, interpupillary distance near
   62–64 mm, mouth near 48–54 mm and nose width near 31–35 mm. Measuring
   our first version against those numbers showed the camera was innocent
   (isotropic projection, 20° lens) and the frontal plane was the problem:
   the silhouette was wide enough, but the face's lit front was narrow, so
   the head read long. We widened the frontal plane and cheeks, raised the
   chin, and only then judged the pictures.
6. **Correlated parameters, clamped.** The morphable-model literature's
   central point is that measurements move together. Our latent factors
   already did this; the rebuild widened the cheek/jaw spread (everyone had
   the same mask) and clamped hair length, which had produced outliers.

## What we deliberately didn't copy

- No base mesh, target, texture or scan basis from any project, including
  the CC0 and MIT ones. Importing MakeHuman's head would have fixed the
  screenshot and ended the project.
- No code. MakeHuman is AGPL, MPFB2 is GPL, and reading their licence files
  is where our use of them stops.
- No published vertex layouts or landmark index sets. The loop and plane
  ideas above are general modelling knowledge; every number in
  `Template.fs` is ours and is written in millimetres so it can be argued
  with.

## The honest architectural conclusion

The projects that look good all start from an artist-sculpted or scan-derived
base mesh with muscle-loop topology. None of them generates a convincing face
from an analytic surface, and neither do we. The next real step for this
project is hand-authoring a low-resolution loop topology in code — eye and
mouth rings, nasolabial loop, nose and ear insertions — and subdividing it,
with the current parameter system driving morph targets on top. That's a
rewrite of `Template.fs`, not another tuning loop.

---

## Policy update, 2026-12-22

Asset policy updated by the project owner's decision on 2026-12-22: assets
under CC0, MIT, or CC BY (with per-item attribution in `CREDITS.md` at the
repository root) may now be used; CC BY-NC assets remain excluded because
the non-commercial boundary is unclear for this project. This note records
the policy change only — the findings and conclusions above are unchanged
and stand as written on 2026-12-21.

---

## Round-2 addendum, 2026-12-22: the December simulation projects

Verified first-hand on 2026-12-22 from each repository's own licence/readme
files (fetched raw), because several of these went viral that week and the
licence split between code and assets is exactly where they differ. Nothing
from any AGPL/GPL project was downloaded; only licence texts and readmes
were read.

### Humanoit (github.com/azakhary/humanoit, created 2026-12-15)

Browser 3D character editor: parametric body/face, hair grooming, 2D-pattern
cloth (NVIDIA Warp), muscle/contact soft-body dynamics, Speech2Face,
procedural iris/teeth, MCP tooling. Its `LICENSES.md` is unusually careful,
and the split matters:

- **MIT (usable)**: Humanoit's own code and documentation, and exactly three
  texture files — Soft Porcelain v1 `color.png`, `gray.png`, `normal.png`
  (skin maps authored by its developer; MIT including commercial use and use
  outside Humanoit).
- **Not MIT (not usable as assets)**: the character models, rig, materials
  beyond those three maps, and most bundled assets. Character data ships
  under the publisher's Unreal Engine terms plus the OpenRigLogic licence.
- **Base character provenance**: the rig layer is OpenRigLogic — Epic's
  open-sourced RigLogic (the MetaHuman DNA solver) — and the asset terms
  point at MetaHuman-style DNA characters. Consequence: Humanoit's base
  character is a MetaHuman-DNA-derived asset, **not** a clean-room mesh we
  can adopt as an export target or asset source. Treat it as a reference
  implementation to study, not a foundation.
- Also in its ledger: Meta's Momentum Human Rig is Apache 2.0 (usable with
  attribution); AnyHair's solver and GroomLab's curl math are Apache 2.0
  (code-level reusable); SAFE-Hair is internal non-commercial research only;
  BodyParts3D is CC BY 4.0; one stockings pack is under review for
  distribution and an "After Hours" textile pack has **no redistribution
  licence** — both excluded.

**Soft Porcelain vs our MakeHuman UVs — checked, NOT compatible.** Two
independent reasons. (1) The three maps are not actually in the public repo:
a full recursive tree listing (2,521 entries) contains no porcelain paths,
so they currently ship only with the hosted app. (2) Layout: the maps are
authored for Humanoit's own (MetaHuman-DNA-derived) head UVs, while
MakeHuman packs the whole body into a single atlas with the face unwrapped
in pieces along one side — in MH's atlas the nose tip samples UV
(0.873, 0.483) and the lips span u 0.90–0.98 / v 0.44–0.97, nothing like a
face-shaped full-frame head texture. A drop-in swap would smear features
across the face. Using them would require a geometry-mediated re-bake
(project both UV sets through a shared head shape) — future work, not a
texture swap.

**What we borrow (designs, not assets)**: the module boundaries — a soft-body
layer that runs as post-skeletal mesh deformation; cloth authored as 2D
patterns rather than sculpted shells; a groom data flow (guide curves →
interpolated strands → render groom) separate from the body pipeline; and
the MCP self-check loop (the editor exposes its own state to an agent for
verification — the same discipline as our render-and-look QA loop).

### PoseStudio (github.com/PoseStudio/PoseStudio)

AGPL-3.0 (releases up to 0.4.4 were GPLv3). Browser pose/character tool
whose soft-body system (breast/buttock gravity sag, lying flattening,
landing bounce, shape-scaled) is the part that went viral. **Ideas only —
no code, no assets.** The idea worth taking: soft tissue as a bounded,
paint-able post-process on top of a skinned mesh, parameterised by a few
physical knobs (gravity response, volume preservation, jiggle damping)
rather than per-vertex animation.

### VNyan SoftBody Suite (github.com/alienware377/VNyan-SoftBody-Suite)

MIT (licence file verified first-hand). A C# plugin for the VNyan VTuber
runtime implementing mesh-level XPBD soft bodies: paint-able regions, a
per-region remeshed simulation cage with its own solver, and effect
families (Squish, Ripple, Fat Jiggle, Scale Sway, Chain Physics) chosen per
region. **Code licence permits reuse with attribution**; the architecture
is the valuable part for us regardless.

**Feasibility for our MH foundation**: adding an XPBD soft layer
(breast/buttock/thigh) as post-skeletal mesh deformation is realistic and
matches how both PoseStudio and VNyan structure it. Work estimate is
dominated not by the solver (XPBD distance/volume constraints are standard)
but by (a) region definition — painting weights on the MH topology and
generating a coarse simulation cage per region, and (b) the Godot-side
integration (running the solver on CPU per frame for a few thousand cage
vertices is fine; writing results back into the skinned mesh is the fiddly
part). Order of magnitude: a focused spike of days, a production version
weeks. Not this round.

### TressFX-Godot (github.com/ismailivanov/TressFX-Godot)

MIT (licence file verified first-hand). A GDExtension port of AMD TressFX
4.1 to Godot 4.7+: GPU strand simulation, SDF collision, skinned groom
following. Groom data is TressFX's own format — a `.tfx` binary (strand
vertices) plus a `.tfxbone` text file (per-strand skinning); a scene adds a
`TressFXHair` node pointing at the `.tfx`. Constraints: Forward+/Mobile
renderer required, no order-independent transparency or self-shadowing in
the port, and cost scales hard (≈20k strands × 16 vertices ≈ 600k
triangles). **This is the candidate end-state for hair simulation** on our
Godot export path: our parametric cap/curtain system stays the low-cost
default, and a TressFX groom (authored by converting guide curves to `.tfx`)
is the high-end option. Writing a `.tfx` exporter from our own guide curves
is the integration task when we get there.

### Chimera vocal synth (github.com/jamesondh/chimera-vocal-synth)

MIT (licence file verified first-hand). Rust/WASM physical-modelling voice
synthesis: lungs + vocal folds (or avian syrinx) + branching vocal tract +
lips/nose radiation — sound is simulated, not sampled. Ships as a browser
AudioWorklet demo, a native CLI, and CLAP/VST3/AU plugins; text front-ends
for several languages plus raw IPA; body size/gender/age blend
continuously. **Far-future voice layer**: it synthesises the *voice itself*
(laryngeal source + tract), which is a different problem from lip sync —
the two compose (Chimera for phonation, a viseme system for the face).
Integration shape when wanted: drive the WASM/native synth from the same
dialogue events that drive facial blendshapes. Not this round, no code
taken; licence would permit embedding with attribution.
