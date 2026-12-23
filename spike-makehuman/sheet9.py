#!/usr/bin/env python3
"""Round-9 sheet: identity heads (front + three-quarter), old-face
baselines, eye repaint old/new close-ups, cheek mid-band off/on,
foot seam fix before/after with ear/chest SSS controls, backs.
Also rebuilds full-body-current.png from the round-9 full-body
renders (Adam left, Eve right, both with hair)."""
from PIL import Image, ImageDraw

R9 = "renders9"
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
        labelled(f"{R9}/adam9-front.png", "Adam9 front - identity face + crop, eyes open (EyeHeight/brow fix)"),
        labelled(f"{R9}/adam9-tq.png", "Adam9 three-quarter"),
        labelled(f"{R9}/eve9-front.png", "Eve9 front - identity face + true long hair, blockers 0"),
        labelled(f"{R9}/eve9-tq.png", "Eve9 three-quarter"),
    ]),
    hstack([
        labelled(f"{R9}/adam-old-front.png", "Adam OLD (round-7 face, bald) - baseline"),
        labelled(f"{R9}/eve-old-front.png", "Eve OLD (round-7 face, bald) - baseline"),
        labelled(f"{R9}/eye-eve-old.png", "Eve eye OLD texture (MH photo iris, pupil 0.44)"),
        labelled(f"{R9}/eye-eve-new.png", "Eve eye NEW (IrisPaint 2048, fibres + limbal ring, pupil 0.32)"),
    ]),
    hstack([
        labelled(f"{R9}/eye-adam-old.png", "Adam eye OLD texture + heavy lid (EyeSize 0.10 era)"),
        labelled(f"{R9}/eye-adam-new.png", "Adam eye NEW texture, lid opened by parameters"),
        labelled(f"{R9}/cheek-mid-off.png", "Eve cheek mid-band OFF (0.5-3 mm band empty)"),
        labelled(f"{R9}/cheek-mid-on.png", "Eve cheek mid-band ON (regional strength, nose 0.8)"),
    ]),
    hstack([
        labelled(f"{R9}/foot-before.png", "foot BEFORE (collapsed seam UVs - pale strap)"),
        labelled(f"{R9}/foot-after.png", "foot AFTER (SeamSplit - strap gone)"),
        labelled(f"{R9}/ear-before.png", "ear BEFORE (SSS translucency control)"),
        labelled(f"{R9}/ear-after.png", "ear AFTER (SSS kept - fix touches UVs only)"),
    ]),
    hstack([
        labelled(f"{R9}/eve9-back.png", "Eve9 back - hair mass past shoulders (1689/2398 tips below)"),
        labelled(f"{R9}/adam9-back.png", "Adam9 back - crop"),
        labelled(f"{R9}/chest-before.png", "chest BEFORE (SSS control)"),
        labelled(f"{R9}/chest-after.png", "chest AFTER (SSS kept)"),
    ]),
]

sheet = vstack(rows)
sheet.save("contact-sheet-round9.png")
print("wrote contact-sheet-round9.png", sheet.size)

# Full-body portrait update: Adam left, Eve right.
adam = Image.open("renders_portrait/adam-full.png").convert("RGB")
eve = Image.open("renders_portrait/eve-full.png").convert("RGB")
full = Image.new("RGB", (adam.width + eve.width + 8, max(adam.height, eve.height)), (128, 128, 128))
full.paste(adam, (0, 0))
full.paste(eve, (adam.width + 8, 0))
full.save("full-body-current.png")
print("wrote full-body-current.png", full.size)
