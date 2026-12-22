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
