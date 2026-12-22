# Credits and asset provenance

AdamAndEve's own code and hand-authored geometry are original to this
project. The third-party sources below were used or studied; code and
assets are credited separately, because their licences differ.

## Asset policy (updated 2026-12-22)

By the project owner's decision on 2026-12-22, this project may use assets
under **CC0**, **MIT**, or **CC BY** licences. Every CC BY asset must be
attributed individually in this file. **CC BY-NC assets are not used**:
the non-commercial boundary is too unclear for this project's future.
Copyleft code (GPL / AGPL) is not incorporated; where such a project was
studied, only its licence documents and general design knowledge were
taken from it.

## Used

### MakeHuman — bundled assets, CC0 1.0

- Source: the official repository, github.com/makehumancommunity/makehuman
  (branch `master`, HEAD a8bc2d54ff0ac92e78ff71431b1023eda42bf482 at fetch
  time), and official MakeHuman release packages.
- Used in `spike-makehuman/`: the base mesh (`data/3dobjs/base.obj`),
  macro-detail and detail morph targets (`data/targets/`), and skin/eye
  material and texture data from the release packages.
- Licence: the bundled assets — base mesh, targets, textures, clothes,
  poses and expressions — are released under **CC0 1.0 Universal**, per
  section C of the repository's `LICENSE.md`. MakeHuman's source code is
  AGPL and was **not** downloaded, read, or used; the spike's OBJ importer
  and `.target` parser are original code written against the file formats.
- The asset files themselves **are** redistributed in this repository
  under `assets/makehuman/`, as CC0 permits. The single entry point for
  acquiring, verifying and registering every asset is
  **`fetch-assets.py`** (repository root); the machine-readable registry
  it maintains is **`assets/manifest.json`** (per-file source URL,
  licence, size and SHA-256).

## Studied (design knowledge only — no code or assets taken)

### ICT-FaceKit (USC Institute for Creative Technologies) — MIT

- Code and assets are MIT-licensed. Nothing was copied into this project.
- Its published anatomical part breakdown (eyeballs, lacrimal fluid, eye
  occlusion and blend meshes, lashes, teeth, gums, tongue) informed the
  part-based design of the hand-authored pipeline; see
  `docs/open-source-research.md`. Its identity basis is scan-derived PCA,
  which this project does not use.

### MPFB2 — code GPLv3, bundled assets CC0

- Studied for the same asset-licence structure as MakeHuman. No code was
  used (GPL), and no assets beyond the MakeHuman set above.

### MB-Lab (ManuelBastioniLAB) — code GPLv3, assets AGPLv3

- Studied and excluded: generated models inherit AGPL.

### Basel Face Model 2019 — non-commercial research licence

- Studied and excluded: no distribution, registration required.

### FLAME — mixed academic licences

- Studied and excluded: most releases are non-commercial academic only;
  "FLAME 2023 Open" is CC BY 4.0 with additional use restrictions.

### Google GNM — Apache 2.0

- Noted as the current state of the art (scan-trained weights). Not used.

Full findings, with sources, are in `docs/open-source-research.md`.
