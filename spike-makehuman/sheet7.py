#!/usr/bin/env python3
"""Round-7 sheets: (1) interpolation bands for smile / blink / jaw-open
(weights 0, .25, .5, .75, 1) + the two jaw-open mouth close-ups,
(2) the expression set (neutral + six drivers) with the round-7
neutral front for the surgery regression check."""
from PIL import Image, ImageDraw

R7 = "renders7"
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


W = ["0", "0.25", "0.5", "0.75", "1.0"]

# --- sheet 1: interpolation bands + mouth close-ups ---
rows = []
for driver in ["smile", "blink", "jaw"]:
    rows.append(hstack([
        labelled(f"{R7}/band-{driver}-{i}.png", f"{driver} {W[i]}")
        for i in range(5)
    ]))
rows.append(hstack([
    labelled(f"{R7}/mouth-open-50.png", "jaw-open 0.5 close-up - teeth, tongue low, cavity"),
    labelled(f"{R7}/mouth-open-100.png", "jaw-open 1.0 close-up - sight path lip > teeth > tongue > cavity"),
    labelled(f"{R7}/mouth-open-front.png", "jaw-open 1.0 front"),
]))
vstack(rows).save("contact-sheet-round7.png")
print("wrote contact-sheet-round7.png")

# --- sheet 2: expressions ---
exprs = ["neutral", "blink", "smile", "jaw-open", "brow-raise", "brow-lower", "squint"]
row1 = hstack([labelled(f"{R7}/expr-{e}.png", e) for e in exprs[:4]])
row2 = hstack([labelled(f"{R7}/expr-{e}.png", e) for e in exprs[4:]] +
              [labelled(f"{R7}/eve-r7-front.png", "round 7 neutral front (surgery regression check)")])
vstack([row1, row2]).save("expressions-round7.png")
print("wrote expressions-round7.png")
