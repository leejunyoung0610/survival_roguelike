#!/usr/bin/env python3
"""Compose sprite layers into contact sheets for review (the same layering the game uses)."""
import json
import os
import sys

from PIL import Image, ImageChops, ImageDraw, ImageFont

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
ART = os.path.join(ROOT, "unity", "Assets", "Resources", "Art")
_cache = {}


def load(pid):
    if pid not in _cache:
        _cache[pid] = Image.open(os.path.join(ART, pid + ".png")).convert("RGBA")
    return _cache[pid]


def tint(img, hexcol):
    r, g, b = int(hexcol[1:3], 16), int(hexcol[3:5], 16), int(hexcol[5:7], 16)
    solid = Image.new("RGBA", img.size, (r, g, b, 255))
    rgb = ImageChops.multiply(img.convert("RGB"), solid.convert("RGB"))
    out = rgb.convert("RGBA")
    out.putalpha(img.getchannel("A"))
    return out


def stack(layers, size=None):
    base = None
    for pid, col in layers:
        if pid is None:
            continue
        im = load(pid)
        if col:
            im = tint(im, col)
        if base is None:
            base = Image.new("RGBA", im.size, (0, 0, 0, 0))
        base.alpha_composite(im)
    return base


HAIR_COLORS = {"black": "#2A2220", "dark_brown": "#4E3226", "ash_brown": "#7D6D63", "milk_brown": "#B98B66"}


def her_head(hair="bob", color="dark_brown", eyes="dot", mouth="smile", blush=True, acc=None, lip=False):
    c = HAIR_COLORS.get(color, color)
    layers = [(f"her_hair_{hair}_back", c), ("her_face", None), (f"her_eyes_{eyes}", None),
              (f"her_mouth_{mouth}{'_lip' if lip else ''}", None)]
    if blush:
        layers.append(("blush", None))
    if acc == "glasses":
        layers.append(("acc_glasses", None))
    layers.append((f"her_hair_{hair}_front", c))
    layers.append(("her_hair_highlight", None))
    layers.append((f"her_brows_{eyes}", None))
    if hair == "ponytail":
        layers.append(("her_scrunchie", None))
    if acc in ("earring", "earring_big", "hairpin"):
        layers.append((f"acc_{acc}", None))
    return stack(layers)


def her_bust(hair="long_straight", color="black", style="casual", eyes="dot", mouth="smile", blush=0.6, acc=None, crossed=False):
    """Bust canvas is 760×820 with the head center at (380, 240); head layers are 400×520 centered at (200, 200)."""
    c = HAIR_COLORS.get(color, color)
    canvas = Image.new("RGBA", (900, 860), (0, 0, 0, 0))
    def put(pid, tint_col=None, alpha=1.0, head=True):
        im = load(pid)
        if tint_col:
            im = tint(im, tint_col)
        if alpha < 1:
            a = im.getchannel("A").point(lambda v: int(v * alpha))
            im = im.copy(); im.putalpha(a)
        canvas.alpha_composite(im, (450 - 200, 240 - 200) if head else (0, 0))
    put(f"her_hair_{hair}_back", c)
    put(f"bust_{style}{'_crossed' if crossed else ''}", head=False)
    put("her_face"); put(f"her_eyes_{eyes}"); put(f"her_mouth_{mouth}")
    if blush:
        put("blush", alpha=blush)
    if acc == "glasses":
        put("acc_glasses")
    put(f"her_hair_{hair}_front", c); put("her_hair_highlight", alpha=0.85)
    if hair == "ponytail":
        put("her_scrunchie")
    if acc in ("earring", "hairpin"):
        put(f"acc_{acc}")
    put(f"her_brows_{eyes}")
    return canvas.crop((150, 0, 750, 680))


def sheet(images, labels, cols, out, bg=(255, 246, 240), cell_scale=0.5):
    w, h = images[0].size
    w2, h2 = int(w * cell_scale), int(h * cell_scale)
    rows = (len(images) + cols - 1) // cols
    pad = 30
    S = Image.new("RGBA", (cols * w2, rows * (h2 + pad)), bg + (255,))
    try:
        font = ImageFont.truetype(os.path.expanduser("~/.fonts/Pretendard-SemiBold.ttf"), 18)
    except OSError:
        font = ImageFont.load_default()
    d = ImageDraw.Draw(S)
    for i, (im, lab) in enumerate(zip(images, labels)):
        x, y = (i % cols) * w2, (i // cols) * (h2 + pad)
        S.alpha_composite(im.resize((w2, h2), Image.LANCZOS), (x, y))
        d.text((x + w2 / 2, y + h2 + 4), lab, fill=(80, 60, 55), font=font, anchor="ma")
    S.convert("RGB").save(out)
    print("wrote", out)


def hero_head(hair="basic", cap=True, eyes="dot", mouth="smile", blush=False):
    layers = []
    if cap:
        layers.append(("hero_cap_brim", None))
    layers += [("hero_head", None), (f"hero_eyes_{eyes}", None), (f"hero_mouth_{mouth}", None)]
    if blush:
        layers.append(("hero_blush", None))
    layers.append((f"hero_hair_{hair}", None))
    if cap:
        layers.append(("hero_cap", None))
    layers.append((f"hero_brows_{eyes}", None))
    return stack(layers)


def silhouette(im, color=(30, 26, 25)):
    a = im.getchannel("A")
    out = Image.new("RGBA", im.size, color + (0,))
    out.putalpha(a.point(lambda v: 255 if v > 40 else 0))
    return out


if __name__ == "__main__":
    what = sys.argv[1] if len(sys.argv) > 1 else "her"
    out = sys.argv[2] if len(sys.argv) > 2 else "/tmp/preview.png"
    if what == "her":
        ims, labs = [], []
        for hair, col in [("long_straight", "black"), ("long_wave", "milk_brown"), ("bob", "dark_brown"),
                          ("ponytail", "ash_brown"), ("short_cut", "black")]:
            ims.append(her_head(hair, col)); labs.append(hair)
        sheet(ims, labs, 5, out)
    elif what == "bust":
        ims, labs = [], []
        for hair, col, st, e, m, acc, cr in [("long_straight", "black", "casual", "dot", "smile", None, False),
                                            ("long_wave", "milk_brown", "feminine", "happy", "bigsmile", "earring", False),
                                            ("bob", "dark_brown", "street", "angry", "frown", None, True),
                                            ("ponytail", "ash_brown", "minimal", "love", "bigsmile", "hairpin", False),
                                            ("short_cut", "black", "casual", "away", "pout", "glasses", True),
                                            ("long_straight", "dark_brown", "feminine", "sad", "wavy", None, True)]:
            ims.append(her_bust(hair, col, st, e, m, 0.7, acc, cr)); labs.append(f"{hair}·{st}·{e}")
        sheet(ims, labs, 3, out, cell_scale=0.6)
    elif what == "hero_sil":
        ims, labs = [], []
        styles = ("basic", "dandy", "twoblock", "perm", "disaster")
        for hair in styles:
            ims.append(hero_head(hair, True)); labs.append(hair + " +cap")
        for hair in styles:
            ims.append(silhouette(hero_head(hair, True))); labs.append(hair + " (실루엣)")
        for hair in styles:
            ims.append(hero_head(hair, False)); labs.append(hair + " 모자 벗음")
        sheet(ims, labs, 5, out, cell_scale=0.55)
    elif what == "hero":
        ims, labs = [], []
        for hair in ("basic", "dandy", "twoblock", "perm", "disaster"):
            ims.append(hero_head(hair, True)); labs.append(hair + " +cap")
        for hair in ("basic", "dandy", "twoblock", "perm", "disaster"):
            ims.append(hero_head(hair, False)); labs.append(hair)
        for e, m in [("happy", "bigsmile"), ("wide", "wavy"), ("sad", "frown"), ("half", "flat"), ("closed", "grit")]:
            ims.append(hero_head("basic", True, e, m)); labs.append(f"{e}/{m}")
        sheet(ims, labs, 5, out)
    elif what == "her_faces":
        ims, labs = [], []
        for e, m in [("dot", "smile"), ("happy", "bigsmile"), ("closed", "smile"), ("half", "flat"), ("angry", "frown"),
                     ("sad", "wavy"), ("wide", "o"), ("dizzy", "wavy"), ("love", "bigsmile"), ("away", "pout")]:
            ims.append(her_head("bob", "dark_brown", e, m)); labs.append(f"{e}/{m}")
        sheet(ims, labs, 5, out)
