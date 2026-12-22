#!/usr/bin/env python3
"""One-command asset fetch / verify / register for AdamAndEve.

    python3 fetch-assets.py

Downloads every third-party asset this project uses from its official
channel, verifies it against assets/manifest.json (SHA-256), places it
under assets/, and (re)writes the manifest. Re-running is idempotent:
files that already exist with a matching hash are skipped; files whose
hash disagrees with the manifest are re-downloaded.

Sources (official channels only, every URL pinned in this file):

* MakeHuman git repository (raw files, pinned to a commit):
  base mesh, all morph targets, the default skin material and the
  licence text. Skins textures and eye materials are NOT in the git
  repository, so those come from the release package below.
* MakeHuman 1.2.0 release package (official tuxfamily release channel):
  skin diffuse textures, young-caucasian skin materials, eye materials.
  The zip is a ~422 MB intermediate; it is cached in assets/.cache/
  (git-ignored) and only the registered members are extracted.

Licences: every asset currently registered is a MakeHuman bundled
asset, released under CC0 1.0 Universal (see
assets/makehuman/licenses/makehuman-license.md, section C). MakeHuman's
source code is AGPL and is never downloaded by this script — data
files only.

Adding a CC BY asset later: append one entry to ITEMS with
"license": "CC BY 4.0" (or the applicable version) and the required
attribution text in "attribution", then add the same attribution to
CREDITS.md — the manifest is the machine-readable registry, CREDITS.md
is the human-readable one, and both must name every CC BY asset.

Python 3 standard library only.
"""

import hashlib
import json
import os
import sys
import urllib.request
import zipfile

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
ASSETS_DIR = os.path.join(SCRIPT_DIR, "assets")
MANIFEST_PATH = os.path.join(ASSETS_DIR, "manifest.json")
CACHE_DIR = os.path.join(ASSETS_DIR, ".cache")

# MakeHuman repository, pinned to the commit the assets were taken from
# (branch master, HEAD observed 2026-12-22).
MH_COMMIT = "a8bc2d54ff0ac92e78ff71431b1023eda42bf482"
GIT_RAW = "https://raw.githubusercontent.com/makehumancommunity/makehuman/" + MH_COMMIT

# Official release package (tuxfamily release channel). The data tree
# inside the macOS package is identical to the Windows one.
RELEASE_ZIP_URL = "https://download.tuxfamily.org/makehuman/releases/makehuman-community-1.2.0-macos.zip"
RELEASE_ZIP_NAME = "makehuman-community-1.2.0-macos.zip"
ZIP_PREFIX = "MakeHuman.app/Contents/Resources/makehuman/"

# Every asset, individually registered: destination path (relative to
# assets/), acquisition kind, upstream path (git) or member path inside
# the release zip's data tree, licence, attribution requirement.
ITEMS = [
    {"path": "makehuman/licenses/makehuman-license.md", "kind": "git", "source": "LICENSE.md", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/mesh/base.obj", "kind": "git", "source": "makehuman/data/3dobjs/base.obj", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/skins/default.mhmat", "kind": "git", "source": "makehuman/data/skins/default.mhmat", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/asym/asym-brown-1-l.target", "kind": "git", "source": "makehuman/data/targets/asym/asym-brown-1-l.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/asym/asym-brown-1-r.target", "kind": "git", "source": "makehuman/data/targets/asym/asym-brown-1-r.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/asym/asym-brown-2-l.target", "kind": "git", "source": "makehuman/data/targets/asym/asym-brown-2-l.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/asym/asym-brown-2-r.target", "kind": "git", "source": "makehuman/data/targets/asym/asym-brown-2-r.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/asym/asym-cheek-1-l.target", "kind": "git", "source": "makehuman/data/targets/asym/asym-cheek-1-l.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/asym/asym-cheek-1-r.target", "kind": "git", "source": "makehuman/data/targets/asym/asym-cheek-1-r.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/asym/asym-cheek-2-l.target", "kind": "git", "source": "makehuman/data/targets/asym/asym-cheek-2-l.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/asym/asym-cheek-2-r.target", "kind": "git", "source": "makehuman/data/targets/asym/asym-cheek-2-r.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/asym/asym-ear-1-l.target", "kind": "git", "source": "makehuman/data/targets/asym/asym-ear-1-l.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/asym/asym-ear-1-r.target", "kind": "git", "source": "makehuman/data/targets/asym/asym-ear-1-r.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/asym/asym-ear-2-l.target", "kind": "git", "source": "makehuman/data/targets/asym/asym-ear-2-l.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/asym/asym-ear-2-r.target", "kind": "git", "source": "makehuman/data/targets/asym/asym-ear-2-r.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/asym/asym-ear-3-l.target", "kind": "git", "source": "makehuman/data/targets/asym/asym-ear-3-l.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/asym/asym-ear-3-r.target", "kind": "git", "source": "makehuman/data/targets/asym/asym-ear-3-r.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/asym/asym-ear-4-l.target", "kind": "git", "source": "makehuman/data/targets/asym/asym-ear-4-l.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/asym/asym-ear-4-r.target", "kind": "git", "source": "makehuman/data/targets/asym/asym-ear-4-r.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/asym/asym-eye-1-l.target", "kind": "git", "source": "makehuman/data/targets/asym/asym-eye-1-l.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/asym/asym-eye-1-r.target", "kind": "git", "source": "makehuman/data/targets/asym/asym-eye-1-r.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/asym/asym-eye-2-l.target", "kind": "git", "source": "makehuman/data/targets/asym/asym-eye-2-l.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/asym/asym-eye-2-r.target", "kind": "git", "source": "makehuman/data/targets/asym/asym-eye-2-r.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/asym/asym-eye-3-l.target", "kind": "git", "source": "makehuman/data/targets/asym/asym-eye-3-l.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/asym/asym-eye-3-r.target", "kind": "git", "source": "makehuman/data/targets/asym/asym-eye-3-r.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/asym/asym-eye-4-l.target", "kind": "git", "source": "makehuman/data/targets/asym/asym-eye-4-l.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/asym/asym-eye-4-r.target", "kind": "git", "source": "makehuman/data/targets/asym/asym-eye-4-r.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/asym/asym-eye-5-l.target", "kind": "git", "source": "makehuman/data/targets/asym/asym-eye-5-l.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/asym/asym-eye-5-r.target", "kind": "git", "source": "makehuman/data/targets/asym/asym-eye-5-r.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/asym/asym-eye-6-l.target", "kind": "git", "source": "makehuman/data/targets/asym/asym-eye-6-l.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/asym/asym-eye-6-r.target", "kind": "git", "source": "makehuman/data/targets/asym/asym-eye-6-r.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/asym/asym-eye-7-l.target", "kind": "git", "source": "makehuman/data/targets/asym/asym-eye-7-l.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/asym/asym-eye-7-r.target", "kind": "git", "source": "makehuman/data/targets/asym/asym-eye-7-r.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/asym/asym-eye-8-l.target", "kind": "git", "source": "makehuman/data/targets/asym/asym-eye-8-l.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/asym/asym-eye-8-r.target", "kind": "git", "source": "makehuman/data/targets/asym/asym-eye-8-r.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/asym/asym-jaw-1-l.target", "kind": "git", "source": "makehuman/data/targets/asym/asym-jaw-1-l.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/asym/asym-jaw-1-r.target", "kind": "git", "source": "makehuman/data/targets/asym/asym-jaw-1-r.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/asym/asym-jaw-2-l.target", "kind": "git", "source": "makehuman/data/targets/asym/asym-jaw-2-l.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/asym/asym-jaw-2-r.target", "kind": "git", "source": "makehuman/data/targets/asym/asym-jaw-2-r.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/asym/asym-jaw-3-l.target", "kind": "git", "source": "makehuman/data/targets/asym/asym-jaw-3-l.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/asym/asym-jaw-3-r.target", "kind": "git", "source": "makehuman/data/targets/asym/asym-jaw-3-r.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/asym/asym-mouth-1-l.target", "kind": "git", "source": "makehuman/data/targets/asym/asym-mouth-1-l.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/asym/asym-mouth-1-r.target", "kind": "git", "source": "makehuman/data/targets/asym/asym-mouth-1-r.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/asym/asym-mouth-2-l.target", "kind": "git", "source": "makehuman/data/targets/asym/asym-mouth-2-l.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/asym/asym-mouth-2-r.target", "kind": "git", "source": "makehuman/data/targets/asym/asym-mouth-2-r.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/asym/asym-nose-1-l.target", "kind": "git", "source": "makehuman/data/targets/asym/asym-nose-1-l.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/asym/asym-nose-1-r.target", "kind": "git", "source": "makehuman/data/targets/asym/asym-nose-1-r.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/asym/asym-nose-2-l.target", "kind": "git", "source": "makehuman/data/targets/asym/asym-nose-2-l.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/asym/asym-nose-2-r.target", "kind": "git", "source": "makehuman/data/targets/asym/asym-nose-2-r.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/asym/asym-nose-3-l.target", "kind": "git", "source": "makehuman/data/targets/asym/asym-nose-3-l.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/asym/asym-nose-3-r.target", "kind": "git", "source": "makehuman/data/targets/asym/asym-nose-3-r.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/asym/asym-nose-4-l.target", "kind": "git", "source": "makehuman/data/targets/asym/asym-nose-4-l.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/asym/asym-nose-4-r.target", "kind": "git", "source": "makehuman/data/targets/asym/asym-nose-4-r.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/asym/asym-temple-1-l.target", "kind": "git", "source": "makehuman/data/targets/asym/asym-temple-1-l.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/asym/asym-temple-1-r.target", "kind": "git", "source": "makehuman/data/targets/asym/asym-temple-1-r.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/asym/asym-temple-2-l.target", "kind": "git", "source": "makehuman/data/targets/asym/asym-temple-2-l.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/asym/asym-temple-2-r.target", "kind": "git", "source": "makehuman/data/targets/asym/asym-temple-2-r.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/asym/asym-top-1-l.target", "kind": "git", "source": "makehuman/data/targets/asym/asym-top-1-l.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/asym/asym-top-1-r.target", "kind": "git", "source": "makehuman/data/targets/asym/asym-top-1-r.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/asym/asym-top-2-l.target", "kind": "git", "source": "makehuman/data/targets/asym/asym-top-2-l.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/asym/asym-top-2-r.target", "kind": "git", "source": "makehuman/data/targets/asym/asym-top-2-r.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/asym/asymm-breast-1-l.target", "kind": "git", "source": "makehuman/data/targets/asym/asymm-breast-1-l.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/asym/asymm-breast-1-r.target", "kind": "git", "source": "makehuman/data/targets/asym/asymm-breast-1-r.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/asym/asymm-trunk-1-l.target", "kind": "git", "source": "makehuman/data/targets/asym/asymm-trunk-1-l.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/asym/asymm-trunk-1-r.target", "kind": "git", "source": "makehuman/data/targets/asym/asymm-trunk-1-r.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/cheek/l-cheek-bones-decr.target", "kind": "git", "source": "makehuman/data/targets/cheek/l-cheek-bones-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/cheek/l-cheek-bones-incr.target", "kind": "git", "source": "makehuman/data/targets/cheek/l-cheek-bones-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/cheek/l-cheek-inner-decr.target", "kind": "git", "source": "makehuman/data/targets/cheek/l-cheek-inner-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/cheek/l-cheek-inner-incr.target", "kind": "git", "source": "makehuman/data/targets/cheek/l-cheek-inner-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/cheek/l-cheek-trans-down.target", "kind": "git", "source": "makehuman/data/targets/cheek/l-cheek-trans-down.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/cheek/l-cheek-trans-up.target", "kind": "git", "source": "makehuman/data/targets/cheek/l-cheek-trans-up.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/cheek/l-cheek-volume-decr.target", "kind": "git", "source": "makehuman/data/targets/cheek/l-cheek-volume-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/cheek/l-cheek-volume-incr.target", "kind": "git", "source": "makehuman/data/targets/cheek/l-cheek-volume-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/cheek/r-cheek-bones-decr.target", "kind": "git", "source": "makehuman/data/targets/cheek/r-cheek-bones-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/cheek/r-cheek-bones-incr.target", "kind": "git", "source": "makehuman/data/targets/cheek/r-cheek-bones-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/cheek/r-cheek-inner-decr.target", "kind": "git", "source": "makehuman/data/targets/cheek/r-cheek-inner-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/cheek/r-cheek-inner-incr.target", "kind": "git", "source": "makehuman/data/targets/cheek/r-cheek-inner-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/cheek/r-cheek-trans-down.target", "kind": "git", "source": "makehuman/data/targets/cheek/r-cheek-trans-down.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/cheek/r-cheek-trans-up.target", "kind": "git", "source": "makehuman/data/targets/cheek/r-cheek-trans-up.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/cheek/r-cheek-volume-decr.target", "kind": "git", "source": "makehuman/data/targets/cheek/r-cheek-volume-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/cheek/r-cheek-volume-incr.target", "kind": "git", "source": "makehuman/data/targets/cheek/r-cheek-volume-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/chin/chin-bones-decr.target", "kind": "git", "source": "makehuman/data/targets/chin/chin-bones-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/chin/chin-bones-incr.target", "kind": "git", "source": "makehuman/data/targets/chin/chin-bones-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/chin/chin-cleft-decr.target", "kind": "git", "source": "makehuman/data/targets/chin/chin-cleft-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/chin/chin-cleft-incr.target", "kind": "git", "source": "makehuman/data/targets/chin/chin-cleft-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/chin/chin-height-decr.target", "kind": "git", "source": "makehuman/data/targets/chin/chin-height-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/chin/chin-height-incr.target", "kind": "git", "source": "makehuman/data/targets/chin/chin-height-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/chin/chin-jaw-drop-decr.target", "kind": "git", "source": "makehuman/data/targets/chin/chin-jaw-drop-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/chin/chin-jaw-drop-incr.target", "kind": "git", "source": "makehuman/data/targets/chin/chin-jaw-drop-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/chin/chin-prognathism-decr.target", "kind": "git", "source": "makehuman/data/targets/chin/chin-prognathism-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/chin/chin-prognathism-incr.target", "kind": "git", "source": "makehuman/data/targets/chin/chin-prognathism-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/chin/chin-prominent-decr.target", "kind": "git", "source": "makehuman/data/targets/chin/chin-prominent-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/chin/chin-prominent-incr.target", "kind": "git", "source": "makehuman/data/targets/chin/chin-prominent-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/chin/chin-triangle.target", "kind": "git", "source": "makehuman/data/targets/chin/chin-triangle.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/chin/chin-width-decr.target", "kind": "git", "source": "makehuman/data/targets/chin/chin-width-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/chin/chin-width-incr.target", "kind": "git", "source": "makehuman/data/targets/chin/chin-width-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/ears/l-ear-flap-decr.target", "kind": "git", "source": "makehuman/data/targets/ears/l-ear-flap-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/ears/l-ear-flap-incr.target", "kind": "git", "source": "makehuman/data/targets/ears/l-ear-flap-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/ears/l-ear-lobe-decr.target", "kind": "git", "source": "makehuman/data/targets/ears/l-ear-lobe-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/ears/l-ear-lobe-incr.target", "kind": "git", "source": "makehuman/data/targets/ears/l-ear-lobe-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/ears/l-ear-rot-backward.target", "kind": "git", "source": "makehuman/data/targets/ears/l-ear-rot-backward.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/ears/l-ear-rot-forward.target", "kind": "git", "source": "makehuman/data/targets/ears/l-ear-rot-forward.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/ears/l-ear-scale-decr.target", "kind": "git", "source": "makehuman/data/targets/ears/l-ear-scale-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/ears/l-ear-scale-depth-decr.target", "kind": "git", "source": "makehuman/data/targets/ears/l-ear-scale-depth-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/ears/l-ear-scale-depth-incr.target", "kind": "git", "source": "makehuman/data/targets/ears/l-ear-scale-depth-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/ears/l-ear-scale-incr.target", "kind": "git", "source": "makehuman/data/targets/ears/l-ear-scale-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/ears/l-ear-scale-vert-decr.target", "kind": "git", "source": "makehuman/data/targets/ears/l-ear-scale-vert-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/ears/l-ear-scale-vert-incr.target", "kind": "git", "source": "makehuman/data/targets/ears/l-ear-scale-vert-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/ears/l-ear-shape-pointed.target", "kind": "git", "source": "makehuman/data/targets/ears/l-ear-shape-pointed.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/ears/l-ear-shape-round.target", "kind": "git", "source": "makehuman/data/targets/ears/l-ear-shape-round.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/ears/l-ear-shape-square.target", "kind": "git", "source": "makehuman/data/targets/ears/l-ear-shape-square.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/ears/l-ear-shape-triangle.target", "kind": "git", "source": "makehuman/data/targets/ears/l-ear-shape-triangle.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/ears/l-ear-trans-backward.target", "kind": "git", "source": "makehuman/data/targets/ears/l-ear-trans-backward.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/ears/l-ear-trans-down.target", "kind": "git", "source": "makehuman/data/targets/ears/l-ear-trans-down.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/ears/l-ear-trans-forward.target", "kind": "git", "source": "makehuman/data/targets/ears/l-ear-trans-forward.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/ears/l-ear-trans-up.target", "kind": "git", "source": "makehuman/data/targets/ears/l-ear-trans-up.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/ears/l-ear-wing-decr.target", "kind": "git", "source": "makehuman/data/targets/ears/l-ear-wing-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/ears/l-ear-wing-incr.target", "kind": "git", "source": "makehuman/data/targets/ears/l-ear-wing-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/ears/r-ear-flap-decr.target", "kind": "git", "source": "makehuman/data/targets/ears/r-ear-flap-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/ears/r-ear-flap-incr.target", "kind": "git", "source": "makehuman/data/targets/ears/r-ear-flap-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/ears/r-ear-lobe-decr.target", "kind": "git", "source": "makehuman/data/targets/ears/r-ear-lobe-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/ears/r-ear-lobe-incr.target", "kind": "git", "source": "makehuman/data/targets/ears/r-ear-lobe-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/ears/r-ear-rot-backward.target", "kind": "git", "source": "makehuman/data/targets/ears/r-ear-rot-backward.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/ears/r-ear-rot-forward.target", "kind": "git", "source": "makehuman/data/targets/ears/r-ear-rot-forward.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/ears/r-ear-scale-decr.target", "kind": "git", "source": "makehuman/data/targets/ears/r-ear-scale-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/ears/r-ear-scale-depth-decr.target", "kind": "git", "source": "makehuman/data/targets/ears/r-ear-scale-depth-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/ears/r-ear-scale-depth-incr.target", "kind": "git", "source": "makehuman/data/targets/ears/r-ear-scale-depth-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/ears/r-ear-scale-incr.target", "kind": "git", "source": "makehuman/data/targets/ears/r-ear-scale-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/ears/r-ear-scale-vert-decr.target", "kind": "git", "source": "makehuman/data/targets/ears/r-ear-scale-vert-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/ears/r-ear-scale-vert-incr.target", "kind": "git", "source": "makehuman/data/targets/ears/r-ear-scale-vert-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/ears/r-ear-shape-pointed.target", "kind": "git", "source": "makehuman/data/targets/ears/r-ear-shape-pointed.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/ears/r-ear-shape-round.target", "kind": "git", "source": "makehuman/data/targets/ears/r-ear-shape-round.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/ears/r-ear-shape-square.target", "kind": "git", "source": "makehuman/data/targets/ears/r-ear-shape-square.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/ears/r-ear-shape-triangle.target", "kind": "git", "source": "makehuman/data/targets/ears/r-ear-shape-triangle.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/ears/r-ear-trans-backward.target", "kind": "git", "source": "makehuman/data/targets/ears/r-ear-trans-backward.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/ears/r-ear-trans-down.target", "kind": "git", "source": "makehuman/data/targets/ears/r-ear-trans-down.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/ears/r-ear-trans-forward.target", "kind": "git", "source": "makehuman/data/targets/ears/r-ear-trans-forward.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/ears/r-ear-trans-up.target", "kind": "git", "source": "makehuman/data/targets/ears/r-ear-trans-up.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/ears/r-ear-wing-decr.target", "kind": "git", "source": "makehuman/data/targets/ears/r-ear-wing-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/ears/r-ear-wing-incr.target", "kind": "git", "source": "makehuman/data/targets/ears/r-ear-wing-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyebrows/eyebrows-angle-down.target", "kind": "git", "source": "makehuman/data/targets/eyebrows/eyebrows-angle-down.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyebrows/eyebrows-angle-up.target", "kind": "git", "source": "makehuman/data/targets/eyebrows/eyebrows-angle-up.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyebrows/eyebrows-trans-backward.target", "kind": "git", "source": "makehuman/data/targets/eyebrows/eyebrows-trans-backward.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyebrows/eyebrows-trans-down.target", "kind": "git", "source": "makehuman/data/targets/eyebrows/eyebrows-trans-down.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyebrows/eyebrows-trans-forward.target", "kind": "git", "source": "makehuman/data/targets/eyebrows/eyebrows-trans-forward.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyebrows/eyebrows-trans-up.target", "kind": "git", "source": "makehuman/data/targets/eyebrows/eyebrows-trans-up.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/l-eye-bag-decr.target", "kind": "git", "source": "makehuman/data/targets/eyes/l-eye-bag-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/l-eye-bag-height-decr.target", "kind": "git", "source": "makehuman/data/targets/eyes/l-eye-bag-height-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/l-eye-bag-height-incr.target", "kind": "git", "source": "makehuman/data/targets/eyes/l-eye-bag-height-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/l-eye-bag-in.target", "kind": "git", "source": "makehuman/data/targets/eyes/l-eye-bag-in.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/l-eye-bag-incr.target", "kind": "git", "source": "makehuman/data/targets/eyes/l-eye-bag-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/l-eye-bag-out.target", "kind": "git", "source": "makehuman/data/targets/eyes/l-eye-bag-out.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/l-eye-corner1-down.target", "kind": "git", "source": "makehuman/data/targets/eyes/l-eye-corner1-down.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/l-eye-corner1-up.target", "kind": "git", "source": "makehuman/data/targets/eyes/l-eye-corner1-up.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/l-eye-corner2-down.target", "kind": "git", "source": "makehuman/data/targets/eyes/l-eye-corner2-down.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/l-eye-corner2-up.target", "kind": "git", "source": "makehuman/data/targets/eyes/l-eye-corner2-up.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/l-eye-epicanthus-in.target", "kind": "git", "source": "makehuman/data/targets/eyes/l-eye-epicanthus-in.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/l-eye-epicanthus-out.target", "kind": "git", "source": "makehuman/data/targets/eyes/l-eye-epicanthus-out.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/l-eye-eyefold-angle-down.target", "kind": "git", "source": "makehuman/data/targets/eyes/l-eye-eyefold-angle-down.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/l-eye-eyefold-angle-up.target", "kind": "git", "source": "makehuman/data/targets/eyes/l-eye-eyefold-angle-up.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/l-eye-eyefold-concave.target", "kind": "git", "source": "makehuman/data/targets/eyes/l-eye-eyefold-concave.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/l-eye-eyefold-convex.target", "kind": "git", "source": "makehuman/data/targets/eyes/l-eye-eyefold-convex.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/l-eye-eyefold-down.target", "kind": "git", "source": "makehuman/data/targets/eyes/l-eye-eyefold-down.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/l-eye-eyefold-up.target", "kind": "git", "source": "makehuman/data/targets/eyes/l-eye-eyefold-up.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/l-eye-height1-decr.target", "kind": "git", "source": "makehuman/data/targets/eyes/l-eye-height1-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/l-eye-height1-incr.target", "kind": "git", "source": "makehuman/data/targets/eyes/l-eye-height1-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/l-eye-height2-decr.target", "kind": "git", "source": "makehuman/data/targets/eyes/l-eye-height2-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/l-eye-height2-incr.target", "kind": "git", "source": "makehuman/data/targets/eyes/l-eye-height2-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/l-eye-height3-decr.target", "kind": "git", "source": "makehuman/data/targets/eyes/l-eye-height3-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/l-eye-height3-incr.target", "kind": "git", "source": "makehuman/data/targets/eyes/l-eye-height3-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/l-eye-push1-in.target", "kind": "git", "source": "makehuman/data/targets/eyes/l-eye-push1-in.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/l-eye-push1-out.target", "kind": "git", "source": "makehuman/data/targets/eyes/l-eye-push1-out.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/l-eye-push2-in.target", "kind": "git", "source": "makehuman/data/targets/eyes/l-eye-push2-in.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/l-eye-push2-out.target", "kind": "git", "source": "makehuman/data/targets/eyes/l-eye-push2-out.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/l-eye-scale-decr.target", "kind": "git", "source": "makehuman/data/targets/eyes/l-eye-scale-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/l-eye-scale-incr.target", "kind": "git", "source": "makehuman/data/targets/eyes/l-eye-scale-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/l-eye-trans-down.target", "kind": "git", "source": "makehuman/data/targets/eyes/l-eye-trans-down.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/l-eye-trans-in.target", "kind": "git", "source": "makehuman/data/targets/eyes/l-eye-trans-in.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/l-eye-trans-out.target", "kind": "git", "source": "makehuman/data/targets/eyes/l-eye-trans-out.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/l-eye-trans-up.target", "kind": "git", "source": "makehuman/data/targets/eyes/l-eye-trans-up.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/r-eye-bag-decr.target", "kind": "git", "source": "makehuman/data/targets/eyes/r-eye-bag-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/r-eye-bag-height-decr.target", "kind": "git", "source": "makehuman/data/targets/eyes/r-eye-bag-height-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/r-eye-bag-height-incr.target", "kind": "git", "source": "makehuman/data/targets/eyes/r-eye-bag-height-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/r-eye-bag-in.target", "kind": "git", "source": "makehuman/data/targets/eyes/r-eye-bag-in.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/r-eye-bag-incr.target", "kind": "git", "source": "makehuman/data/targets/eyes/r-eye-bag-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/r-eye-bag-out.target", "kind": "git", "source": "makehuman/data/targets/eyes/r-eye-bag-out.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/r-eye-corner1-down.target", "kind": "git", "source": "makehuman/data/targets/eyes/r-eye-corner1-down.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/r-eye-corner1-up.target", "kind": "git", "source": "makehuman/data/targets/eyes/r-eye-corner1-up.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/r-eye-corner2-down.target", "kind": "git", "source": "makehuman/data/targets/eyes/r-eye-corner2-down.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/r-eye-corner2-up.target", "kind": "git", "source": "makehuman/data/targets/eyes/r-eye-corner2-up.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/r-eye-epicanthus-in.target", "kind": "git", "source": "makehuman/data/targets/eyes/r-eye-epicanthus-in.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/r-eye-epicanthus-out.target", "kind": "git", "source": "makehuman/data/targets/eyes/r-eye-epicanthus-out.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/r-eye-eyefold-angle-down.target", "kind": "git", "source": "makehuman/data/targets/eyes/r-eye-eyefold-angle-down.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/r-eye-eyefold-angle-up.target", "kind": "git", "source": "makehuman/data/targets/eyes/r-eye-eyefold-angle-up.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/r-eye-eyefold-concave.target", "kind": "git", "source": "makehuman/data/targets/eyes/r-eye-eyefold-concave.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/r-eye-eyefold-convex.target", "kind": "git", "source": "makehuman/data/targets/eyes/r-eye-eyefold-convex.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/r-eye-eyefold-down.target", "kind": "git", "source": "makehuman/data/targets/eyes/r-eye-eyefold-down.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/r-eye-eyefold-up.target", "kind": "git", "source": "makehuman/data/targets/eyes/r-eye-eyefold-up.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/r-eye-height1-decr.target", "kind": "git", "source": "makehuman/data/targets/eyes/r-eye-height1-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/r-eye-height1-incr.target", "kind": "git", "source": "makehuman/data/targets/eyes/r-eye-height1-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/r-eye-height2-decr.target", "kind": "git", "source": "makehuman/data/targets/eyes/r-eye-height2-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/r-eye-height2-incr.target", "kind": "git", "source": "makehuman/data/targets/eyes/r-eye-height2-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/r-eye-height3-decr.target", "kind": "git", "source": "makehuman/data/targets/eyes/r-eye-height3-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/r-eye-height3-incr.target", "kind": "git", "source": "makehuman/data/targets/eyes/r-eye-height3-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/r-eye-push1-in.target", "kind": "git", "source": "makehuman/data/targets/eyes/r-eye-push1-in.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/r-eye-push1-out.target", "kind": "git", "source": "makehuman/data/targets/eyes/r-eye-push1-out.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/r-eye-push2-in.target", "kind": "git", "source": "makehuman/data/targets/eyes/r-eye-push2-in.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/r-eye-push2-out.target", "kind": "git", "source": "makehuman/data/targets/eyes/r-eye-push2-out.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/r-eye-scale-decr.target", "kind": "git", "source": "makehuman/data/targets/eyes/r-eye-scale-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/r-eye-scale-incr.target", "kind": "git", "source": "makehuman/data/targets/eyes/r-eye-scale-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/r-eye-trans-down.target", "kind": "git", "source": "makehuman/data/targets/eyes/r-eye-trans-down.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/r-eye-trans-in.target", "kind": "git", "source": "makehuman/data/targets/eyes/r-eye-trans-in.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/r-eye-trans-out.target", "kind": "git", "source": "makehuman/data/targets/eyes/r-eye-trans-out.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/eyes/r-eye-trans-up.target", "kind": "git", "source": "makehuman/data/targets/eyes/r-eye-trans-up.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/forehead/forehead-nubian-decr.target", "kind": "git", "source": "makehuman/data/targets/forehead/forehead-nubian-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/forehead/forehead-nubian-incr.target", "kind": "git", "source": "makehuman/data/targets/forehead/forehead-nubian-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/forehead/forehead-scale-vert-decr.target", "kind": "git", "source": "makehuman/data/targets/forehead/forehead-scale-vert-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/forehead/forehead-scale-vert-incr.target", "kind": "git", "source": "makehuman/data/targets/forehead/forehead-scale-vert-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/forehead/forehead-temple-decr.target", "kind": "git", "source": "makehuman/data/targets/forehead/forehead-temple-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/forehead/forehead-temple-incr.target", "kind": "git", "source": "makehuman/data/targets/forehead/forehead-temple-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/forehead/forehead-trans-backward.target", "kind": "git", "source": "makehuman/data/targets/forehead/forehead-trans-backward.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/forehead/forehead-trans-forward.target", "kind": "git", "source": "makehuman/data/targets/forehead/forehead-trans-forward.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/head/head-age-decr.target", "kind": "git", "source": "makehuman/data/targets/head/head-age-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/head/head-age-incr.target", "kind": "git", "source": "makehuman/data/targets/head/head-age-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/head/head-angle-in.target", "kind": "git", "source": "makehuman/data/targets/head/head-angle-in.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/head/head-angle-out.target", "kind": "git", "source": "makehuman/data/targets/head/head-angle-out.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/head/head-back-scale-depth-decr.target", "kind": "git", "source": "makehuman/data/targets/head/head-back-scale-depth-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/head/head-back-scale-depth-incr.target", "kind": "git", "source": "makehuman/data/targets/head/head-back-scale-depth-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/head/head-diamond.target", "kind": "git", "source": "makehuman/data/targets/head/head-diamond.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/head/head-fat-decr.target", "kind": "git", "source": "makehuman/data/targets/head/head-fat-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/head/head-fat-incr.target", "kind": "git", "source": "makehuman/data/targets/head/head-fat-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/head/head-invertedtriangular.target", "kind": "git", "source": "makehuman/data/targets/head/head-invertedtriangular.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/head/head-oval.target", "kind": "git", "source": "makehuman/data/targets/head/head-oval.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/head/head-rectangular.target", "kind": "git", "source": "makehuman/data/targets/head/head-rectangular.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/head/head-round.target", "kind": "git", "source": "makehuman/data/targets/head/head-round.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/head/head-scale-depth-decr.target", "kind": "git", "source": "makehuman/data/targets/head/head-scale-depth-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/head/head-scale-depth-incr.target", "kind": "git", "source": "makehuman/data/targets/head/head-scale-depth-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/head/head-scale-horiz-decr.target", "kind": "git", "source": "makehuman/data/targets/head/head-scale-horiz-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/head/head-scale-horiz-incr.target", "kind": "git", "source": "makehuman/data/targets/head/head-scale-horiz-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/head/head-scale-vert-decr.target", "kind": "git", "source": "makehuman/data/targets/head/head-scale-vert-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/head/head-scale-vert-incr.target", "kind": "git", "source": "makehuman/data/targets/head/head-scale-vert-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/head/head-square.target", "kind": "git", "source": "makehuman/data/targets/head/head-square.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/head/head-trans-backward.target", "kind": "git", "source": "makehuman/data/targets/head/head-trans-backward.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/head/head-trans-down.target", "kind": "git", "source": "makehuman/data/targets/head/head-trans-down.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/head/head-trans-forward.target", "kind": "git", "source": "makehuman/data/targets/head/head-trans-forward.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/head/head-trans-in.target", "kind": "git", "source": "makehuman/data/targets/head/head-trans-in.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/head/head-trans-out.target", "kind": "git", "source": "makehuman/data/targets/head/head-trans-out.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/head/head-trans-up.target", "kind": "git", "source": "makehuman/data/targets/head/head-trans-up.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/head/head-triangular.target", "kind": "git", "source": "makehuman/data/targets/head/head-triangular.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/macrodetails/caucasian-female-young.target", "kind": "git", "source": "makehuman/data/targets/macrodetails/caucasian-female-young.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/macrodetails/caucasian-male-young.target", "kind": "git", "source": "makehuman/data/targets/macrodetails/caucasian-male-young.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/macrodetails/universal-female-young-averagemuscle-averageweight.target", "kind": "git", "source": "makehuman/data/targets/macrodetails/universal-female-young-averagemuscle-averageweight.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/macrodetails/universal-male-young-averagemuscle-averageweight.target", "kind": "git", "source": "makehuman/data/targets/macrodetails/universal-male-young-averagemuscle-averageweight.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/mouth/mouth-angles-down.target", "kind": "git", "source": "makehuman/data/targets/mouth/mouth-angles-down.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/mouth/mouth-angles-up.target", "kind": "git", "source": "makehuman/data/targets/mouth/mouth-angles-up.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/mouth/mouth-cupidsbow-decr.target", "kind": "git", "source": "makehuman/data/targets/mouth/mouth-cupidsbow-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/mouth/mouth-cupidsbow-incr.target", "kind": "git", "source": "makehuman/data/targets/mouth/mouth-cupidsbow-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/mouth/mouth-cupidsbow-width-decr.target", "kind": "git", "source": "makehuman/data/targets/mouth/mouth-cupidsbow-width-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/mouth/mouth-cupidsbow-width-incr.target", "kind": "git", "source": "makehuman/data/targets/mouth/mouth-cupidsbow-width-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/mouth/mouth-dimples-in.target", "kind": "git", "source": "makehuman/data/targets/mouth/mouth-dimples-in.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/mouth/mouth-dimples-out.target", "kind": "git", "source": "makehuman/data/targets/mouth/mouth-dimples-out.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/mouth/mouth-laugh-lines-in.target", "kind": "git", "source": "makehuman/data/targets/mouth/mouth-laugh-lines-in.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/mouth/mouth-laugh-lines-out.target", "kind": "git", "source": "makehuman/data/targets/mouth/mouth-laugh-lines-out.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/mouth/mouth-lowerlip-ext-down.target", "kind": "git", "source": "makehuman/data/targets/mouth/mouth-lowerlip-ext-down.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/mouth/mouth-lowerlip-ext-up.target", "kind": "git", "source": "makehuman/data/targets/mouth/mouth-lowerlip-ext-up.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/mouth/mouth-lowerlip-height-decr.target", "kind": "git", "source": "makehuman/data/targets/mouth/mouth-lowerlip-height-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/mouth/mouth-lowerlip-height-incr.target", "kind": "git", "source": "makehuman/data/targets/mouth/mouth-lowerlip-height-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/mouth/mouth-lowerlip-middle-down.target", "kind": "git", "source": "makehuman/data/targets/mouth/mouth-lowerlip-middle-down.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/mouth/mouth-lowerlip-middle-up.target", "kind": "git", "source": "makehuman/data/targets/mouth/mouth-lowerlip-middle-up.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/mouth/mouth-lowerlip-volume-decr.target", "kind": "git", "source": "makehuman/data/targets/mouth/mouth-lowerlip-volume-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/mouth/mouth-lowerlip-volume-incr.target", "kind": "git", "source": "makehuman/data/targets/mouth/mouth-lowerlip-volume-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/mouth/mouth-lowerlip-width-decr.target", "kind": "git", "source": "makehuman/data/targets/mouth/mouth-lowerlip-width-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/mouth/mouth-lowerlip-width-incr.target", "kind": "git", "source": "makehuman/data/targets/mouth/mouth-lowerlip-width-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/mouth/mouth-philtrum-volume-decr.target", "kind": "git", "source": "makehuman/data/targets/mouth/mouth-philtrum-volume-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/mouth/mouth-philtrum-volume-incr.target", "kind": "git", "source": "makehuman/data/targets/mouth/mouth-philtrum-volume-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/mouth/mouth-scale-depth-decr.target", "kind": "git", "source": "makehuman/data/targets/mouth/mouth-scale-depth-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/mouth/mouth-scale-depth-incr.target", "kind": "git", "source": "makehuman/data/targets/mouth/mouth-scale-depth-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/mouth/mouth-scale-horiz-decr.target", "kind": "git", "source": "makehuman/data/targets/mouth/mouth-scale-horiz-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/mouth/mouth-scale-horiz-incr.target", "kind": "git", "source": "makehuman/data/targets/mouth/mouth-scale-horiz-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/mouth/mouth-scale-vert-decr.target", "kind": "git", "source": "makehuman/data/targets/mouth/mouth-scale-vert-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/mouth/mouth-scale-vert-incr.target", "kind": "git", "source": "makehuman/data/targets/mouth/mouth-scale-vert-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/mouth/mouth-trans-backward.target", "kind": "git", "source": "makehuman/data/targets/mouth/mouth-trans-backward.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/mouth/mouth-trans-down.target", "kind": "git", "source": "makehuman/data/targets/mouth/mouth-trans-down.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/mouth/mouth-trans-forward.target", "kind": "git", "source": "makehuman/data/targets/mouth/mouth-trans-forward.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/mouth/mouth-trans-in.target", "kind": "git", "source": "makehuman/data/targets/mouth/mouth-trans-in.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/mouth/mouth-trans-out.target", "kind": "git", "source": "makehuman/data/targets/mouth/mouth-trans-out.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/mouth/mouth-trans-up.target", "kind": "git", "source": "makehuman/data/targets/mouth/mouth-trans-up.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/mouth/mouth-upperlip-ext-down.target", "kind": "git", "source": "makehuman/data/targets/mouth/mouth-upperlip-ext-down.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/mouth/mouth-upperlip-ext-up.target", "kind": "git", "source": "makehuman/data/targets/mouth/mouth-upperlip-ext-up.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/mouth/mouth-upperlip-height-decr.target", "kind": "git", "source": "makehuman/data/targets/mouth/mouth-upperlip-height-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/mouth/mouth-upperlip-height-incr.target", "kind": "git", "source": "makehuman/data/targets/mouth/mouth-upperlip-height-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/mouth/mouth-upperlip-middle-down.target", "kind": "git", "source": "makehuman/data/targets/mouth/mouth-upperlip-middle-down.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/mouth/mouth-upperlip-middle-up.target", "kind": "git", "source": "makehuman/data/targets/mouth/mouth-upperlip-middle-up.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/mouth/mouth-upperlip-volume-decr.target", "kind": "git", "source": "makehuman/data/targets/mouth/mouth-upperlip-volume-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/mouth/mouth-upperlip-volume-incr.target", "kind": "git", "source": "makehuman/data/targets/mouth/mouth-upperlip-volume-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/mouth/mouth-upperlip-width-decr.target", "kind": "git", "source": "makehuman/data/targets/mouth/mouth-upperlip-width-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/mouth/mouth-upperlip-width-incr.target", "kind": "git", "source": "makehuman/data/targets/mouth/mouth-upperlip-width-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/neck/neck-back-scale-depth-decr.target", "kind": "git", "source": "makehuman/data/targets/neck/neck-back-scale-depth-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/neck/neck-back-scale-depth-incr.target", "kind": "git", "source": "makehuman/data/targets/neck/neck-back-scale-depth-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/neck/neck-double-decr.target", "kind": "git", "source": "makehuman/data/targets/neck/neck-double-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/neck/neck-double-incr.target", "kind": "git", "source": "makehuman/data/targets/neck/neck-double-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/neck/neck-scale-depth-decr.target", "kind": "git", "source": "makehuman/data/targets/neck/neck-scale-depth-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/neck/neck-scale-depth-incr.target", "kind": "git", "source": "makehuman/data/targets/neck/neck-scale-depth-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/neck/neck-scale-horiz-decr.target", "kind": "git", "source": "makehuman/data/targets/neck/neck-scale-horiz-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/neck/neck-scale-horiz-incr.target", "kind": "git", "source": "makehuman/data/targets/neck/neck-scale-horiz-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/neck/neck-scale-vert-decr.target", "kind": "git", "source": "makehuman/data/targets/neck/neck-scale-vert-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/neck/neck-scale-vert-incr.target", "kind": "git", "source": "makehuman/data/targets/neck/neck-scale-vert-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/neck/neck-trans-backward.target", "kind": "git", "source": "makehuman/data/targets/neck/neck-trans-backward.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/neck/neck-trans-down.target", "kind": "git", "source": "makehuman/data/targets/neck/neck-trans-down.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/neck/neck-trans-forward.target", "kind": "git", "source": "makehuman/data/targets/neck/neck-trans-forward.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/neck/neck-trans-in.target", "kind": "git", "source": "makehuman/data/targets/neck/neck-trans-in.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/neck/neck-trans-out.target", "kind": "git", "source": "makehuman/data/targets/neck/neck-trans-out.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/neck/neck-trans-up.target", "kind": "git", "source": "makehuman/data/targets/neck/neck-trans-up.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/nose/nose-base-down.target", "kind": "git", "source": "makehuman/data/targets/nose/nose-base-down.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/nose/nose-base-up.target", "kind": "git", "source": "makehuman/data/targets/nose/nose-base-up.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/nose/nose-compression-compress.target", "kind": "git", "source": "makehuman/data/targets/nose/nose-compression-compress.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/nose/nose-compression-uncompress.target", "kind": "git", "source": "makehuman/data/targets/nose/nose-compression-uncompress.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/nose/nose-curve-concave.target", "kind": "git", "source": "makehuman/data/targets/nose/nose-curve-concave.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/nose/nose-curve-convex.target", "kind": "git", "source": "makehuman/data/targets/nose/nose-curve-convex.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/nose/nose-flaring-decr.target", "kind": "git", "source": "makehuman/data/targets/nose/nose-flaring-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/nose/nose-flaring-incr.target", "kind": "git", "source": "makehuman/data/targets/nose/nose-flaring-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/nose/nose-greek-decr.target", "kind": "git", "source": "makehuman/data/targets/nose/nose-greek-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/nose/nose-greek-incr.target", "kind": "git", "source": "makehuman/data/targets/nose/nose-greek-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/nose/nose-hump-decr.target", "kind": "git", "source": "makehuman/data/targets/nose/nose-hump-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/nose/nose-hump-incr.target", "kind": "git", "source": "makehuman/data/targets/nose/nose-hump-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/nose/nose-nostrils-angle-down.target", "kind": "git", "source": "makehuman/data/targets/nose/nose-nostrils-angle-down.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/nose/nose-nostrils-angle-up.target", "kind": "git", "source": "makehuman/data/targets/nose/nose-nostrils-angle-up.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/nose/nose-nostrils-width-decr.target", "kind": "git", "source": "makehuman/data/targets/nose/nose-nostrils-width-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/nose/nose-nostrils-width-incr.target", "kind": "git", "source": "makehuman/data/targets/nose/nose-nostrils-width-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/nose/nose-point-down.target", "kind": "git", "source": "makehuman/data/targets/nose/nose-point-down.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/nose/nose-point-up.target", "kind": "git", "source": "makehuman/data/targets/nose/nose-point-up.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/nose/nose-point-width-decr.target", "kind": "git", "source": "makehuman/data/targets/nose/nose-point-width-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/nose/nose-point-width-incr.target", "kind": "git", "source": "makehuman/data/targets/nose/nose-point-width-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/nose/nose-scale-depth-decr.target", "kind": "git", "source": "makehuman/data/targets/nose/nose-scale-depth-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/nose/nose-scale-depth-incr.target", "kind": "git", "source": "makehuman/data/targets/nose/nose-scale-depth-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/nose/nose-scale-horiz-decr.target", "kind": "git", "source": "makehuman/data/targets/nose/nose-scale-horiz-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/nose/nose-scale-horiz-incr.target", "kind": "git", "source": "makehuman/data/targets/nose/nose-scale-horiz-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/nose/nose-scale-vert-decr.target", "kind": "git", "source": "makehuman/data/targets/nose/nose-scale-vert-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/nose/nose-scale-vert-incr.target", "kind": "git", "source": "makehuman/data/targets/nose/nose-scale-vert-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/nose/nose-septumangle-decr.target", "kind": "git", "source": "makehuman/data/targets/nose/nose-septumangle-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/nose/nose-septumangle-incr.target", "kind": "git", "source": "makehuman/data/targets/nose/nose-septumangle-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/nose/nose-trans-backward.target", "kind": "git", "source": "makehuman/data/targets/nose/nose-trans-backward.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/nose/nose-trans-down.target", "kind": "git", "source": "makehuman/data/targets/nose/nose-trans-down.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/nose/nose-trans-forward.target", "kind": "git", "source": "makehuman/data/targets/nose/nose-trans-forward.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/nose/nose-trans-in.target", "kind": "git", "source": "makehuman/data/targets/nose/nose-trans-in.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/nose/nose-trans-out.target", "kind": "git", "source": "makehuman/data/targets/nose/nose-trans-out.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/nose/nose-trans-up.target", "kind": "git", "source": "makehuman/data/targets/nose/nose-trans-up.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/nose/nose-volume-decr.target", "kind": "git", "source": "makehuman/data/targets/nose/nose-volume-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/nose/nose-volume-incr.target", "kind": "git", "source": "makehuman/data/targets/nose/nose-volume-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/nose/nose-width1-decr.target", "kind": "git", "source": "makehuman/data/targets/nose/nose-width1-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/nose/nose-width1-incr.target", "kind": "git", "source": "makehuman/data/targets/nose/nose-width1-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/nose/nose-width2-decr.target", "kind": "git", "source": "makehuman/data/targets/nose/nose-width2-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/nose/nose-width2-incr.target", "kind": "git", "source": "makehuman/data/targets/nose/nose-width2-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/nose/nose-width3-decr.target", "kind": "git", "source": "makehuman/data/targets/nose/nose-width3-decr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/targets/nose/nose-width3-incr.target", "kind": "git", "source": "makehuman/data/targets/nose/nose-width3-incr.target", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/eyes/low-poly/low-poly.obj", "kind": "release-zip", "source": "data/eyes/low-poly/low-poly.obj", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/eyes/materials/blue_eye.png", "kind": "release-zip", "source": "data/eyes/materials/blue_eye.png", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/eyes/materials/brown.mhmat", "kind": "release-zip", "source": "data/eyes/materials/brown.mhmat", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/eyes/materials/brown_eye.png", "kind": "release-zip", "source": "data/eyes/materials/brown_eye.png", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/eyes/materials/green_eye.png", "kind": "release-zip", "source": "data/eyes/materials/green_eye.png", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/skins/textures/young_lightskinned_female_diffuse.png", "kind": "release-zip", "source": "data/skins/textures/young_lightskinned_female_diffuse.png", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/skins/textures/young_lightskinned_male_diffuse.png", "kind": "release-zip", "source": "data/skins/textures/young_lightskinned_male_diffuse.png", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/skins/young_caucasian_female.mhmat", "kind": "release-zip", "source": "data/skins/young_caucasian_female/young_caucasian_female.mhmat", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/skins/young_caucasian_male.mhmat", "kind": "release-zip", "source": "data/skins/young_caucasian_male/young_caucasian_male.mhmat", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/eyelashes/eyelashes01/eyelashes01.obj", "kind": "release-zip", "source": "data/eyelashes/eyelashes01/eyelashes01.obj", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/eyelashes/eyelashes01/eyelashes01.png", "kind": "release-zip", "source": "data/eyelashes/eyelashes01/eyelashes01.png", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/eyelashes/eyelashes01/eyelashes01.mhclo", "kind": "release-zip", "source": "data/eyelashes/eyelashes01/eyelashes01.mhclo", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/eyelashes/eyelashes01/eyelashes01.mhmat", "kind": "release-zip", "source": "data/eyelashes/eyelashes01/eyelashes01.mhmat", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/eyelashes/eyelashes02/eyelashes02.obj", "kind": "release-zip", "source": "data/eyelashes/eyelashes02/eyelashes02.obj", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/eyelashes/eyelashes02/eyelashes02.png", "kind": "release-zip", "source": "data/eyelashes/eyelashes02/eyelashes02.png", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/eyelashes/eyelashes02/eyelashes02.mhclo", "kind": "release-zip", "source": "data/eyelashes/eyelashes02/eyelashes02.mhclo", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/eyelashes/eyelashes02/eyelashes02.mhmat", "kind": "release-zip", "source": "data/eyelashes/eyelashes02/eyelashes02.mhmat", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/eyelashes/eyelashes04/eyelashes04.obj", "kind": "release-zip", "source": "data/eyelashes/eyelashes04/eyelashes04.obj", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/eyelashes/eyelashes04/eyelashes04.png", "kind": "release-zip", "source": "data/eyelashes/eyelashes04/eyelashes04.png", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/eyelashes/eyelashes04/eyelashes04.mhclo", "kind": "release-zip", "source": "data/eyelashes/eyelashes04/eyelashes04.mhclo", "license": "CC0 1.0", "attribution": ""},
    {"path": "makehuman/eyelashes/eyelashes04/eyelashes04.mhmat", "kind": "release-zip", "source": "data/eyelashes/eyelashes04/eyelashes04.mhmat", "license": "CC0 1.0", "attribution": ""},
]


def sha256_bytes(data):
    return hashlib.sha256(data).hexdigest()


def sha256_file(path):
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def download(url):
    req = urllib.request.Request(url, headers={"User-Agent": "adamandeve-fetch-assets"})
    with urllib.request.urlopen(req, timeout=300) as resp:
        return resp.read()


_zip_cache = None


def download_to_file(url, dest):
    """Stream a large file to disk, resuming with Range requests until
    the byte count matches the server's Content-Length (the release
    zip is ~422 MB and the connection may drop mid-stream without an
    exception, so completeness is checked by size, not by EOF)."""
    import time
    expected = None
    for attempt in range(12):
        have = os.path.getsize(dest) if os.path.exists(dest) else 0
        if expected is not None and have >= expected:
            return have
        headers = {"User-Agent": "adamandeve-fetch-assets"}
        if have:
            headers["Range"] = f"bytes={have}-"
        req = urllib.request.Request(url, headers=headers)
        try:
            with urllib.request.urlopen(req, timeout=120) as resp:
                if have and resp.status == 206:
                    mode = "ab"
                    crange = resp.headers.get("Content-Range", "")
                    if "/" in crange:
                        expected = int(crange.rsplit("/", 1)[1])
                else:
                    mode = "wb"
                    have = 0
                    clen = resp.headers.get("Content-Length")
                    if clen:
                        expected = int(clen)
                with open(dest, mode) as f:
                    while True:
                        chunk = resp.read(1 << 20)
                        if not chunk:
                            break
                        f.write(chunk)
                        have += len(chunk)
        except Exception as e:  # noqa: BLE001 - resume and retry
            print(f"download interrupted at {have:,} bytes ({e}); resuming...")
        if expected is not None and have >= expected:
            return have
        print(f"download incomplete at {have:,}/{expected} bytes; resuming...")
        time.sleep(3)
    raise SystemExit(f"could not download {url} completely")


def zip_member(member_rel):
    """Return the bytes of one member of the release zip, downloading
    and caching the zip on first use."""
    global _zip_cache
    if _zip_cache is None:
        os.makedirs(CACHE_DIR, exist_ok=True)
        cached = os.path.join(CACHE_DIR, RELEASE_ZIP_NAME)
        if os.path.exists(cached) and not zipfile.is_zipfile(cached):
            print("cached release package is incomplete; resuming download...")
            size = download_to_file(RELEASE_ZIP_URL, cached)
            print(f"cached {size:,} bytes at assets/.cache/{RELEASE_ZIP_NAME}")
        elif not os.path.exists(cached):
            print(f"downloading release package -> {RELEASE_ZIP_URL}")
            size = download_to_file(RELEASE_ZIP_URL, cached)
            print(f"cached {size:,} bytes at assets/.cache/{RELEASE_ZIP_NAME}")
        _zip_cache = zipfile.ZipFile(cached)
    name = ZIP_PREFIX + member_rel
    try:
        return _zip_cache.read(name)
    except KeyError:
        raise SystemExit(f"release zip member not found: {name}")


def fetch(item):
    if item["kind"] == "git":
        return download(GIT_RAW + "/" + item["source"])
    if item["kind"] == "release-zip":
        return zip_member(item["source"])
    raise SystemExit(f"unknown kind: {item['kind']}")



def main():
    os.makedirs(ASSETS_DIR, exist_ok=True)
    old = {}
    if os.path.exists(MANIFEST_PATH):
        with open(MANIFEST_PATH, encoding="utf-8") as f:
            for entry in json.load(f).get("assets", []):
                old[entry["path"]] = entry

    results = []
    manifest_assets = []
    failed = 0
    for item in ITEMS:
        rel = item["path"]
        dest = os.path.join(ASSETS_DIR, rel)
        recorded = old.get(rel, {}).get("sha256")
        if os.path.exists(dest) and recorded and sha256_file(dest) == recorded:
            status = "skipped (hash ok)"
            digest, size = recorded, os.path.getsize(dest)
        elif os.path.exists(dest) and not recorded:
            digest, size = sha256_file(dest), os.path.getsize(dest)
            status = "registered (already on disk, first manifest entry)"
        else:
            try:
                data = fetch(item)
            except Exception as e:  # noqa: BLE001 - report and continue
                print(f"FAILED {rel}: {e}")
                failed += 1
                continue
            os.makedirs(os.path.dirname(dest), exist_ok=True)
            with open(dest, "wb") as f:
                f.write(data)
            digest, size = sha256_bytes(data), len(data)
            status = "updated (hash mismatch, re-downloaded)" if recorded else "downloaded (new)"
        manifest_assets.append({
            "path": rel,
            "source_kind": item["kind"],
            "source": (GIT_RAW + "/" + item["source"]) if item["kind"] == "git"
                      else (RELEASE_ZIP_URL + " :: " + ZIP_PREFIX + item["source"]),
            "license": item["license"],
            "attribution": item["attribution"],
            "size": size,
            "sha256": digest,
        })
        results.append((rel, item["license"], size, status))

    manifest = {
        "generated_by": "fetch-assets.py - do not edit by hand; re-run the script",
        "upstream": {
            "project": "MakeHuman (bundled assets, CC0 1.0)",
            "git_commit": MH_COMMIT,
            "release_package": RELEASE_ZIP_URL,
        },
        "assets": manifest_assets,
    }
    with open(MANIFEST_PATH, "w", encoding="utf-8") as f:
        json.dump(manifest, f, indent=2, ensure_ascii=False)
        f.write("\n")

    print()
    print(f"{'asset':70s} {'license':9s} {'size':>10s}  status")
    print("-" * 120)
    for rel, lic, size, status in results:
        print(f"{rel:70s} {lic:9s} {size:>10,}  {status}")
    print("-" * 120)
    total = sum(s for _, _, s, _ in results)
    print(f"{len(results)} assets, {total:,} bytes total; manifest at assets/manifest.json")
    if failed:
        print(f"{failed} FAILED")
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
