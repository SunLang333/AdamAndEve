#!/usr/bin/env python3
"""Round-3 contact sheets (PIL). Layout mirrors the round-2 sheet so the
rounds read against each other: columns are pipeline stages, rows are
characters/views."""
from PIL import Image, ImageDraw
import os

HERE = os.path.dirname(os.path.abspath(__file__))
R2 = os.path.join(HERE, "renders2")
R3 = os.path.join(HERE, "renders3")
BG = (24, 25, 28)
FG = (225, 225, 225)


def label_bar(draw, x, y, w, text, h=34):
    draw.rectangle([x, y, x + w, y + h], fill=BG)
    draw.text((x + 8, y + 10), text, fill=FG)


def sheet_grid(cols, rows, out):
    cw = max(Image.open(p).width for _, p in cols[0][1]) if False else None
    # cell size from first image
    first = Image.open(rows[0][1][0][1])
    cw, ch = first.width, first.height
    header_h, label_w = 34, 92
    W = label_w + cw * len(cols)
    H = header_h + ch * len(rows)
    img = Image.new("RGB", (W, H), BG)
    d = ImageDraw.Draw(img)
    for ci, (title, _) in enumerate(cols):
        label_bar(d, label_w + ci * cw, 0, cw, title)
    for ri, (rlabel, cells) in enumerate(rows):
        y = header_h + ri * ch
        d.rectangle([0, y, label_w, y + ch], fill=BG)
        d.text((8, y + ch // 2 - 6), rlabel, fill=FG)
        for ci, (_, path) in enumerate(cells):
            im = Image.open(path).convert("RGB")
            if im.size != (cw, ch):
                im = im.resize((cw, ch))
            img.paste(im, (label_w + ci * cw, y))
    img.save(out)
    print("wrote", out, img.size)


def pair(left, right, llabel, rlabel, out):
    a = Image.open(left).convert("RGB")
    b = Image.open(right).convert("RGB")
    header_h = 34
    img = Image.new("RGB", (a.width + b.width, a.height + header_h), BG)
    d = ImageDraw.Draw(img)
    label_bar(d, 0, 0, a.width, llabel)
    label_bar(d, a.width, 0, b.width, rlabel)
    img.paste(a, (0, header_h))
    img.paste(b, (a.width, header_h))
    img.save(out)
    print("wrote", out, img.size)


cols = [
    ("Round 2: MH + our layers (static cap hair)", None),
    ("Round 3: strand physics + GGX / SSS / normal", None),
    ("Round 3, collision OFF (control)", None),
]
rows = [
    ("Eve front", [("r2", f"{R2}/eve-ours-front.png"),
                   ("r3", f"{R3}/eve-r3-front.png"),
                   ("nc", f"{R3}/eve-r3-nocoll-front.png")]),
    ("Adam front", [("r2", f"{R2}/adam-ours-front.png"),
                    ("r3", f"{R3}/adam-r3-front.png"),
                    ("nc", f"{R3}/adam-r3-nocoll-front.png")]),
    ("Eve 3/4", [("r2", f"{R2}/eve-ours-three-quarter.png"),
                 ("r3", f"{R3}/eve-r3-three-quarter.png"),
                 ("nc", f"{R3}/eve-r3-nocoll-three-quarter.png")]),
]
sheet_grid(cols, rows, os.path.join(HERE, "contact-sheet-round3.png"))
pair(f"{R3}/eve-sss3-off-three-quarter.png", f"{R3}/eve-sss3-on-three-quarter.png",
     "SSS off: plain Lambert, no transmission", "SSS on: wrap 0.5 + thickness transmission",
     os.path.join(HERE, "sss-pair-round3.png"))
pair(f"{R3}/eve-normal-off-front.png", f"{R3}/eve-normal-on-front.png",
     "Derived normal map OFF", "Derived normal map ON (strength 0.5)",
     os.path.join(HERE, "normal-pair-round3.png"))
