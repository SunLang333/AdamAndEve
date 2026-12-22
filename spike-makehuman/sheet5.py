#!/usr/bin/env python3
"""Round-5 sheet composition: main contact sheet (round 4 / round 5),
the SSS three-way (off / round-4 wrap approximation / pre-integrated
profile), the computed-vs-MH albedo comparison, the specular
calibration pair, and the six-tile parameter panel (all six maps
cropped to the same face-strip region of the atlas, u 0.72-1.0)."""
from PIL import Image, ImageDraw

R5 = "renders5"
D = "renders5/derived"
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


# --- main contact sheet ---
rows = []
for view, r4name, r5name in [
    ("Eve front close-up", f"{R5}/eve-r5-r4-front.png", f"{R5}/eve-r5-front.png"),
    ("Eve three-quarter", f"{R5}/eve-r5-r4-three-quarter.png", f"{R5}/eve-r5-three-quarter.png"),
]:
    rows.append(hstack([
        labelled(r4name, f"{view} - round 4 (wrap SSS, old spec)"),
        labelled(r5name, f"{view} - round 5 (pre-integrated SSS, computed-optics coupling, calibrated spec)"),
    ]))
vstack(rows).save("contact-sheet-round5.png")
print("wrote contact-sheet-round5.png")

# --- SSS three-way ---
hstack([
    labelled(f"{R5}/sss-off.png", "SSS off (Lambert + GGX only)"),
    labelled(f"{R5}/sss-wrap4.png", "Round-4 approximation (wrap + travelled tint, formula verbatim)"),
    labelled(f"{R5}/sss-preint.png", "Round 5: pre-integrated profile SSS (Penner LUT)"),
]).save("sss-comparison-round5.png")
print("wrote sss-comparison-round5.png")

# --- computed albedo vs MH diffuse, identical shading ---
rows = []
for view, mh, comp in [
    ("front", f"{R5}/eve-r5-front.png", f"{R5}/eve-r5-computed-front.png"),
    ("three-quarter", f"{R5}/eve-r5-three-quarter.png", f"{R5}/eve-r5-computed-three-quarter.png"),
]:
    rows.append(hstack([
        labelled(mh, f"Eve {view} - MH photographic diffuse"),
        labelled(comp, f"Eve {view} - computed albedo (Kubelka-Munk two-layer optics)"),
    ]))
vstack(rows).save("skin-source-comparison-round5.png")
print("wrote skin-source-comparison-round5.png")

# --- specular calibration pair ---
hstack([
    labelled(f"{R5}/spec-before.png", "Specular before (round 4: lobes 0.60/0.55, env 0.55)"),
    labelled(f"{R5}/spec-after.png", "Specular after (round 5: lobes 0.32/0.38, env 0.30, F0 0.028)"),
]).save("spec-comparison-round5.png")
print("wrote spec-comparison-round5.png")

# --- parameter panel: six maps, same face-strip crop ---
def panel_tile(path, text, gain=1.0):
    img = Image.open(path).convert("RGB")
    w, h = img.size
    img = img.crop((int(w * 0.72), 0, w, h))
    if gain != 1.0:
        img = img.point(lambda v: min(255, int(v * gain)))
    img = img.resize((336, 512))
    out = Image.new("RGB", (img.width, img.height + BAND), (24, 24, 28))
    out.paste(img, (0, BAND))
    d = ImageDraw.Draw(out)
    d.text((8, 7), text, fill=(235, 235, 235))
    return out


tiles = [
    panel_tile(f"{D}/skin_melanin.png", "melanin fm (0..0.16)"),
    panel_tile(f"{D}/skin_haemoglobin.png", "haemoglobin fh (display x2)", gain=2.0),
    panel_tile(f"{D}/skin_albedo_computed.png", "computed albedo (KM two-layer)"),
    panel_tile(f"{D}/skin_roughness_computed.png", "roughness (sebum model)"),
    panel_tile(f"{D}/skin_curvature.png", "curvature radius (log mm)"),
    panel_tile(f"{D}/skin_thickness.png", "thickness (measured, round 3)"),
]
vstack([hstack(tiles[0:3]), hstack(tiles[3:6])]).save("skin-params-round5.png")
print("wrote skin-params-round5.png")
