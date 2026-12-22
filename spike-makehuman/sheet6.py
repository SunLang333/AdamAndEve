#!/usr/bin/env python3
"""Round-6 sheets: (1) eye fit before/after + jaw-open mouth close-up,
(2) expression set (neutral + the six mainline drivers) with the three
vowel mouth shapes as a second row block."""
from PIL import Image, ImageDraw

R6 = "renders6"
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


# --- sheet 1: eyes + mouth ---
rows = [
    hstack([
        labelled(f"{R6}/eye-before-front.png", "Eyes front - round 5 fit (IPD-ratio scale, no cornea)"),
        labelled(f"{R6}/eye-after-front.png", "Eyes front - round 6 fit (aperture-fitted ball + cornea + tear line)"),
    ]),
    hstack([
        labelled(f"{R6}/eye-before-tq.png", "Eyes three-quarter - round 5 fit"),
        labelled(f"{R6}/eye-after-tq.png", "Eyes three-quarter - round 6 fit"),
    ]),
    hstack([
        labelled(f"{R6}/mouth-open.png", "Jaw-open close-up - teeth, tongue, oral cavity (round 6)"),
        labelled(f"{R6}/detail-before.png", "Cheek close-up - round 5 material (MH diffuse only, 2.1 px/mm)"),
        labelled(f"{R6}/detail-after.png", "Cheek close-up - round 6 + tileable pore detail layer"),
    ]),
]
vstack(rows).save("contact-sheet-round6.png")
print("wrote contact-sheet-round6.png")

# --- sheet 2: expressions + vowels ---
exprs = ["neutral", "blink", "smile", "jaw-open", "brow-raise", "brow-lower", "squint"]
row1 = hstack([labelled(f"{R6}/expr-{e}.png", e) for e in exprs[:4]])
row2 = hstack([labelled(f"{R6}/expr-{e}.png", e) for e in exprs[4:]] +
              [labelled(f"{R6}/eve-r6-front.png", "round 6 front (detail on)")])
vowels = hstack([
    labelled(f"{R6}/vowel-a.png", "vowel /a/ - jaw 0.85"),
    labelled(f"{R6}/vowel-i.png", "vowel /i/ - smile 0.7 + jaw 0.22"),
    labelled(f"{R6}/vowel-u.png", "vowel /u/ - lip-round + jaw 0.30"),
])
vstack([row1, row2, vowels]).save("expressions-round6.png")
print("wrote expressions-round6.png")
