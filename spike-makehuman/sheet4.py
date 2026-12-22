#!/usr/bin/env python3
"""Round-4 sheet composition: main contact sheet (rows = views,
columns = round 3 / round 4) plus the eye and material before/after
comparison sheets. Labels are drawn on a dark band so the comparison is
self-explanatory without a caption."""
from PIL import Image, ImageDraw

R3 = "renders3"
R4 = "renders4"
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


rows = []
for view, r3name, r4name in [
    ("Eve front", f"{R3}/eve-r3-front.png", f"{R4}/eve-r4-front.png"),
    ("Eve three-quarter", f"{R3}/eve-r3-three-quarter.png", f"{R4}/eve-r4-three-quarter.png"),
    ("Adam front", f"{R3}/adam-r3-front.png", f"{R4}/adam-r4-front.png"),
]:
    rows.append(hstack([
        labelled(r3name, f"{view} - round 3"),
        labelled(r4name, f"{view} - round 4 (groomed hair, fitted lashes, PBR skin)"),
    ]))
vstack(rows).save("contact-sheet-round4.png")
print("wrote contact-sheet-round4.png")

hstack([
    labelled(f"{R4}/eye-before.png", "Eyes - round 3 (helper layer 1 only, opaque black)"),
    labelled(f"{R4}/eye-after.png", "Eyes - round 4 (fitted eyelashes01 proxy, alpha lashes)"),
]).save("eye-comparison-round4.png")
print("wrote eye-comparison-round4.png")

hstack([
    labelled(f"{R4}/mat-before.png", "Skin - round 3 (scalar roughness, derived normal)"),
    labelled(f"{R4}/mat-after.png", "Skin - round 4 (roughness map, dual-lobe GGX, micro normal, env, SSS profile)"),
]).save("material-comparison-round4.png")
print("wrote material-comparison-round4.png")
