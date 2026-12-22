#!/usr/bin/env python3
"""Round-8 sheet: soft-tissue strap sequence (before / mid / deep /
after), jiggle tiers at their own measured peaks (soft / mid /
stiff), skirt turntable sequence (settled / mid-turn / overshoot /
final)."""
from PIL import Image, ImageDraw

R8 = "renders8"
BAND = 26


def labelled(path, text):
    img = Image.open(path).convert("RGB")
    out = Image.new("RGB", (img.width, img.height + BAND), (24, 24, 28))
    out.paste(img, (0, BAND))
    d = ImageDraw.Draw(out)
    d.text((8, 7), text, fill=(235, 235, 235))
    return out


def hstack(items, gap=6):
    w = sum(i.width for i in items) + gap * (len(items) - 1)
    h = max(i.height for i in items)
    out = Image.new("RGB", (w, h), (16, 16, 18))
    x = 0
    for i in items:
        out.paste(i, (x, 0))
        x += i.width + gap
    return out


def vstack(items, gap=6):
    w = max(i.width for i in items)
    h = sum(i.height for i in items) + gap * (len(items) - 1)
    out = Image.new("RGB", (w, h), (16, 16, 18))
    y = 0
    for i in items:
        out.paste(i, (0, y))
        y += i.height + gap
    return out


rows = [
    hstack([
        labelled(f"{R8}/strap-before.png", "strap: before (depth 0)"),
        labelled(f"{R8}/strap-mid.png", "strap: cinching (depth ~0.15 dm)"),
        labelled(f"{R8}/strap-deep.png", "strap: deepest (0.30 dm) - pinch + bulge above/below"),
        labelled(f"{R8}/strap-after.png", "strap: released - recovered"),
    ]),
    hstack([
        labelled(f"{R8}/jiggle-soft.png", "jiggle SOFT 1.9Hz z0.05 - peak 0.288 dm @0.59s, settle 0.72s"),
        labelled(f"{R8}/jiggle-mid.png", "jiggle MID 2.8Hz z0.16 - peak 0.210 dm @0.50s, settle 0.77s"),
        labelled(f"{R8}/jiggle-stiff.png", "jiggle STIFF 4.6Hz z0.40 - peak 0.115 dm @0.43s, settle 0.58s"),
        labelled(f"{R8}/neutral-torso.png", "neutral regression: sim on, idle 1.0s, max deviation 0.0000 dm"),
    ]),
    hstack([
        labelled(f"{R8}/skirt-settled.png", "skirt: settled (minSdf 0.045, pinned -0.001)"),
        labelled(f"{R8}/skirt-midturn.png", "skirt: mid-turn 55deg - lag + folds"),
        labelled(f"{R8}/skirt-overshoot.png", "skirt: 0.25s after stop - overshoot swing"),
        labelled(f"{R8}/skirt-final.png", "skirt: final settle"),
    ]),
]
vstack(rows).save("contact-sheet-round8.png")
print("wrote contact-sheet-round8.png")
