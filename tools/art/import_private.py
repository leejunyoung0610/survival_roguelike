#!/usr/bin/env python3
"""
Imports the private character art (one whole illustration per expression) into Unity.

    art_private/her/her_<preset>_<expression>.png   (private repo, git-ignored here)
        → unity/Assets/Resources/ArtPrivate/her_<preset>_<expression>.png + sprites.json   (git-ignored)

Why a tool and not a copy: every expression is generated separately, so the figure drifts a few pixels and a few
percent in size between images. The game swaps neutral ↔ blink ↔ talk several times a second, and any drift shows as
jitter. So for each preset:

  1. neutral is the reference. It is cropped to the figure (top of the head = top of the image, horizontally centred
     on the head), resized to a fixed height, and given pivot = top-centre (HerCard.cs places that pivot).
  2. every other expression is aligned to neutral: scale + translation, coarse search on the silhouette, then
     sub-pixel refinement by phase correlation on the face region. The result is warped into neutral's frame.
  3. blink and talk are only allowed to change the face: the aligned image is patched onto neutral inside the face
     box where the two differ, so hair and clothes can never flicker.
  4. alpha is cleaned (a white/flat background is keyed out if the image has none; specks removed; colour bled under
     transparent pixels so bilinear filtering doesn't draw dark halos).

    python3 tools/art/import_private.py                 # import, print an alignment report
    python3 tools/art/import_private.py --preview out.png   # + a contact sheet of every result (for review)
    python3 tools/art/import_private.py --selftest      # synthetic figure with known drift → checks recovery (CI)
"""
import argparse
import json
import os
import re
import sys

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
SRC = os.path.join(ROOT, "art_private", "her")
OUT = os.path.join(ROOT, "unity", "Assets", "Resources", "ArtPrivate")

EXPRESSIONS = ["neutral", "happy", "shy", "pout", "angry", "sad", "surprised", "cold", "blink", "talk",
               "changed_hair", "changed_glasses", "changed_earring", "changed_lip"]
FACE_ONLY = {"blink", "talk"}       # patched onto neutral inside the face box
OUT_H = 1400                        # output height in px (the card shows ~70% of it)
FACE_BOX = (0.30, 0.70, 0.10, 0.34)  # x0, x1, y0, y1 as fractions of the output frame (head region)
NAME = re.compile(r"^her_([a-z0-9]+)_([a-z_]+)\.png$")


# ---------------------------------------------------------------- alpha

def ensure_alpha(im, tol=18):
    """RGBA with a real background removed. Images without transparency get their border-connected flat
    background (usually white) keyed out by flood fill."""
    im = im.convert("RGBA")
    a = np.asarray(im)[..., 3]
    if (a < 250).mean() > 0.02:
        return im, False
    rgb = np.asarray(im.convert("RGB")).astype(np.int16)
    h, w, _ = rgb.shape
    border = np.concatenate([rgb[0], rgb[-1], rgb[:, 0], rgb[:, -1]])
    bg = np.median(border, axis=0)
    close = (np.abs(rgb - bg).max(axis=2) <= tol)
    # flood fill from the border through "close to background" pixels
    from scipy import ndimage
    lab, _ = ndimage.label(close)
    edge_labels = set(np.unique(np.concatenate([lab[0], lab[-1], lab[:, 0], lab[:, -1]]))) - {0}
    bgmask = np.isin(lab, list(edge_labels))
    alpha = np.where(bgmask, 0, 255).astype(np.uint8)
    # soften the cut edge by one pixel
    alpha = np.asarray(Image.fromarray(alpha).filter(ImageFilter.GaussianBlur(0.8)))
    out = np.dstack([rgb.astype(np.uint8), alpha])
    return Image.fromarray(out, "RGBA"), True


def clean_alpha(im):
    """Drop near-invisible specks, then bleed colour under transparent pixels (no dark fringes when filtered)."""
    from scipy import ndimage
    arr = np.asarray(im).astype(np.float32)
    a = arr[..., 3]
    a[a < 10] = 0
    # remove tiny islands (stray pixels GPT leaves around the figure)
    lab, n = ndimage.label(a > 0)
    if n > 1:
        sizes = ndimage.sum(np.ones_like(a), lab, range(1, n + 1))
        keep = np.zeros(n + 1, bool)
        keep[1:] = sizes >= max(64, 0.0005 * a.size)
        a[~keep[lab]] = 0
    arr[..., 3] = a
    # colour bleed: transparent pixels take the colour of the nearest opaque pixel
    opaque = a > 0
    if opaque.any() and (~opaque).any():
        _, (iy, ix) = ndimage.distance_transform_edt(~opaque, return_indices=True)
        for c in range(3):
            ch = arr[..., c]
            ch[~opaque] = ch[iy[~opaque], ix[~opaque]]
    return Image.fromarray(np.clip(arr, 0, 255).astype(np.uint8), "RGBA")


# ---------------------------------------------------------------- geometry

def frame_of(neutral):
    """Crop box (in neutral's pixels) and scale to the output frame: top of the head at y=0, centred on the head."""
    a = np.asarray(neutral)[..., 3] > 127
    ys, xs = np.nonzero(a)
    top, bottom = ys.min(), a.shape[0]
    head = a[top: top + max(8, int(0.30 * (bottom - top)))]
    hx = np.nonzero(head)[1]
    cx = (hx.min() + hx.max()) / 2.0
    half = max(cx - xs.min(), xs.max() - cx) + 4
    k = OUT_H / float(bottom - top)
    w = int(round(2 * half * k))
    w += w % 2
    return {"x0": cx - half, "y0": float(top), "k": k, "w": w, "h": OUT_H}


def warp(im, fr, s=1.0, tx=0.0, ty=0.0):
    """Render `im` into the output frame. A source pixel p maps to neutral pixels as (p * s + t), then to the frame.
    Premultiplied resampling so edges don't pick up the colour of transparent pixels."""
    arr = np.asarray(im.convert("RGBA")).astype(np.float32)
    pm = arr.copy()
    pm[..., :3] *= arr[..., 3:4] / 255.0
    src = Image.fromarray(np.clip(pm, 0, 255).astype(np.uint8), "RGBA")
    # frame (u,v) → neutral (x,y) = (x0 + u/k, y0 + v/k) → source = ((x - tx)/s, (y - ty)/s)
    a = 1.0 / (fr["k"] * s)
    c = (fr["x0"] - tx) / s
    f = (fr["y0"] - ty) / s
    out = src.transform((fr["w"], fr["h"]), Image.AFFINE, (a, 0, c, 0, a, f), resample=Image.BICUBIC)
    o = np.asarray(out).astype(np.float32)
    alpha = o[..., 3:4]
    rgb = np.where(alpha > 0, o[..., :3] * 255.0 / np.maximum(alpha, 1), 0)
    return Image.fromarray(np.clip(np.dstack([rgb, alpha]), 0, 255).astype(np.uint8), "RGBA")


def _small(mask, width):
    h, w = mask.shape
    sh = max(8, int(round(h * width / float(w))))
    return np.asarray(Image.fromarray((mask * 255).astype(np.uint8)).resize((width, sh), Image.BILINEAR)).astype(np.float32) / 255.0


def _xcorr(a, b):
    """Circular cross-correlation via FFT; peak index = shift to apply to b to match a."""
    F = np.fft.rfft2(a) * np.conj(np.fft.rfft2(b))
    return np.fft.irfft2(F, s=a.shape)


def _phase(a, b):
    """Sub-pixel translation of b relative to a by phase correlation (parabolic peak fit)."""
    win = np.outer(np.hanning(a.shape[0]), np.hanning(a.shape[1]))
    A, B = np.fft.fft2(a * win), np.fft.fft2(b * win)
    R = A * np.conj(B)
    R /= np.maximum(np.abs(R), 1e-9)
    r = np.real(np.fft.ifft2(R))
    py, px = np.unravel_index(np.argmax(r), r.shape)

    def fit(m, c, p):
        d = m - 2 * c + p
        return 0.0 if abs(d) < 1e-12 else 0.5 * (m - p) / d

    H, W = r.shape
    dy = fit(r[(py - 1) % H, px], r[py, px], r[(py + 1) % H, px])
    dx = fit(r[py, (px - 1) % W], r[py, px], r[py, (px + 1) % W])
    sy = py + dy
    sx = px + dx
    if sy > H / 2: sy -= H
    if sx > W / 2: sx -= W
    return sx, sy, float(r[py, px])


def align(neutral, other, fr):
    """Scale s and translation (tx, ty) that put `other` onto `neutral` (neutral pixels = other * s + t)."""
    na = np.asarray(neutral)[..., 3].astype(np.float32) / 255.0
    oa = np.asarray(other)[..., 3].astype(np.float32) / 255.0
    H = max(na.shape[0], oa.shape[0])
    W = max(na.shape[1], oa.shape[1])
    pad = lambda m: np.pad(m, ((0, 2 * H - m.shape[0]), (0, 2 * W - m.shape[1])))
    # 1) coarse: silhouette, weighted to the upper body (the hair and face; hands and hems drift more)
    sw = 192
    f = sw / float(2 * W)
    wy = np.linspace(1.0, 0.25, 2 * H)[:, None]
    ref = _small(pad(na) * wy, sw)
    best = None
    for s in np.linspace(0.90, 1.10, 41):
        scaled = Image.fromarray((oa * 255).astype(np.uint8)).resize(
            (max(1, int(round(oa.shape[1] * s))), max(1, int(round(oa.shape[0] * s)))), Image.BILINEAR)
        m = np.zeros((2 * H, 2 * W), np.float32)
        sm = np.asarray(scaled).astype(np.float32)[:2 * H, :2 * W] / 255.0
        m[:sm.shape[0], :sm.shape[1]] = sm
        mov = _small(m * wy, sw)
        c = _xcorr(ref, mov)
        iy, ix = np.unravel_index(np.argmax(c), c.shape)
        if iy > ref.shape[0] / 2: iy -= ref.shape[0]
        if ix > ref.shape[1] / 2: ix -= ref.shape[1]
        inter = c.max()
        score = inter / (ref.sum() + mov.sum() - inter + 1e-9)
        if best is None or score > best[0]:
            best = (score, s, ix / f, iy / f)
    _, s, tx, ty = best
    # 2) refine translation (sub-pixel) and scale (fine) on the face region in the output frame
    def face_gray(img):
        arr = np.asarray(img).astype(np.float32)
        g = (arr[..., :3] @ np.array([0.299, 0.587, 0.114], np.float32)) * (arr[..., 3] / 255.0)
        x0, x1, y0, y1 = FACE_BOX
        h, w = g.shape
        return g[int(y0 * h * 0.6): int(y1 * h * 1.3), int(x0 * w * 0.8): int(x1 * w * 1.1)]

    ref_face = face_gray(warp(neutral, fr))
    for _ in range(2):
        cands = []
        for ds in np.linspace(-0.01, 0.01, 9):
            img = face_gray(warp(other, fr, s + ds, tx, ty))
            dx, dy, peak = _phase(ref_face, img)
            cands.append((peak, ds, dx, dy))
        peak, ds, dx, dy = max(cands)
        s += ds
        tx += dx / fr["k"]
        ty += dy / fr["k"]
    final = warp(other, fr, s, tx, ty)
    a = np.asarray(warp(neutral, fr))[..., 3] > 127
    b = np.asarray(final)[..., 3] > 127
    iou = (a & b).sum() / float(max(1, (a | b).sum()))
    return s, tx, ty, iou, final


def patch_face(neutral_f, other_f, thresh=28):
    """neutral with only the changed pixels of the face box taken from `other` (soft-edged)."""
    from scipy import ndimage
    n = np.asarray(neutral_f).astype(np.float32)
    o = np.asarray(other_f).astype(np.float32)
    h, w, _ = n.shape
    x0, x1, y0, y1 = FACE_BOX
    box = np.zeros((h, w), bool)
    box[int(y0 * h): int(y1 * h), int(x0 * w): int(x1 * w)] = True
    diff = np.abs(n - o).max(axis=2) > thresh
    m = ndimage.binary_dilation(diff & box, iterations=6)
    m = ndimage.binary_closing(m, iterations=4)
    soft = np.asarray(Image.fromarray((m * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(3))).astype(np.float32) / 255.0
    soft *= box
    out = n * (1 - soft[..., None]) + o * soft[..., None]
    return Image.fromarray(np.clip(out, 0, 255).astype(np.uint8), "RGBA"), float(m.mean())


# ---------------------------------------------------------------- import

def scan(src):
    presets = {}
    if not os.path.isdir(src):
        return presets
    for fn in sorted(os.listdir(src)):
        m = NAME.match(fn)
        if not m:
            continue
        p, e = m.groups()
        if e not in EXPRESSIONS:
            print(f"  ? {fn}: unknown expression '{e}' (known: {', '.join(EXPRESSIONS)})")
            continue
        presets.setdefault(p, {})[e] = os.path.join(src, fn)
    return presets


def import_all(src, out, preview=None):
    presets = scan(src)
    if not presets:
        print(f"no her_<preset>_<expression>.png in {src} — nothing to import (the game uses placeholder art)")
        return 0
    os.makedirs(out, exist_ok=True)
    sprites, sheet, problems = {}, [], 0
    for p, files in sorted(presets.items()):
        if "neutral" not in files:
            print(f"  ✗ preset {p}: her_{p}_neutral.png is required (it is the alignment reference) — skipped")
            problems += 1
            continue
        neutral, keyed = ensure_alpha(Image.open(files["neutral"]))
        neutral = clean_alpha(neutral)
        fr = frame_of(neutral)
        nf = clean_alpha(warp(neutral, fr))
        results = {"neutral": nf}
        print(f"preset {p}: frame {fr['w']}×{fr['h']}" + (" (background keyed out)" if keyed else ""))
        for e in EXPRESSIONS[1:]:
            if e not in files:
                continue
            im, keyed = ensure_alpha(Image.open(files[e]))
            im = clean_alpha(im)
            s, tx, ty, iou, aligned = align(neutral, im, fr)
            note = ""
            if e in FACE_ONLY:
                aligned, cover = patch_face(nf, aligned)
                note = f" · face patch {cover * 100:.1f}% of frame"
            flag = "✓" if iou >= 0.90 else "!" if iou >= 0.80 else "✗"
            if iou < 0.80:
                problems += 1
            print(f"  {flag} {e:16s} scale {s:.3f}  shift ({tx:+.1f}, {ty:+.1f}) px  overlap {iou:.3f}{note}"
                  + (" (background keyed out)" if keyed else ""))
            results[e] = clean_alpha(aligned)
        missing = [e for e in EXPRESSIONS if e not in results]
        if missing:
            print(f"  · missing (falls back to neutral or a nearby expression): {', '.join(missing)}")
        for e, img in results.items():
            sid = f"her_{p}_{e}"
            img.save(os.path.join(out, sid + ".png"), optimize=True)
            sprites[sid] = {"w": img.width, "h": img.height, "px": img.width / 2.0, "py": 0.0,
                            "group": "her_preset", "tint": False}
            sheet.append((sid, img))
    with open(os.path.join(out, "sprites.json"), "w", encoding="utf-8") as f:
        json.dump({"schema": 1, "source": "tools/art/import_private.py", "sprites": sprites}, f, indent=1, sort_keys=True)
    print(f"{len(sprites)} sprites → {os.path.relpath(out, ROOT)}" + (f", {problems} problem(s)" if problems else ""))
    if preview and sheet:
        contact(sheet, preview)
        print(f"preview → {preview}")
    return 1 if problems else 0


def contact(sheet, path, cell=220):
    cols = 7
    rows = (len(sheet) + cols - 1) // cols
    W, H = cols * cell, rows * (cell + 24)
    out = Image.new("RGB", (W, H), (243, 230, 218))
    d = ImageDraw.Draw(out)
    for i, (sid, img) in enumerate(sheet):
        x, y = (i % cols) * cell, (i // cols) * (cell + 24)
        # show the top 60% (what the card shows) — the face is where drift would be visible
        crop = img.crop((0, 0, img.width, int(img.height * 0.6)))
        k = min((cell - 8) / crop.width, (cell - 8) / crop.height)
        th = crop.resize((max(1, int(crop.width * k)), max(1, int(crop.height * k))), Image.LANCZOS)
        out.paste(th, (x + (cell - th.width) // 2, y + 4), th)
        d.text((x + 6, y + cell + 4), sid, fill=(74, 50, 48))
    out.save(path)


# ---------------------------------------------------------------- selftest

def _synthetic(eyes_closed=False, mouth_open=False, hair_shift=0):
    """A figure good enough to test alignment: hair, face, eyes, mouth, shoulders. 900×1300, transparent."""
    im = Image.new("RGBA", (900, 1300), (0, 0, 0, 0))
    d = ImageDraw.Draw(im)
    d.ellipse((260, 120, 640, 560), fill=(40, 32, 30, 255))                       # back hair
    d.rectangle((150, 640, 750, 1300), fill=(220, 205, 180, 255))                 # body
    d.ellipse((150, 560, 750, 820), fill=(220, 205, 180, 255))                    # shoulders
    d.rectangle((410, 520, 490, 660), fill=(250, 226, 210, 255))                  # neck
    d.ellipse((300, 200, 600, 560), fill=(250, 226, 210, 255))                    # face
    d.polygon([(280 + hair_shift, 140), (620 + hair_shift, 140), (600, 300), (300, 300)], fill=(40, 32, 30, 255))  # bangs
    for ex in (390, 510):
        if eyes_closed:
            d.line((ex - 26, 400, ex + 26, 400), fill=(30, 20, 20, 255), width=6)
        else:
            d.ellipse((ex - 20, 375, ex + 20, 425), fill=(60, 40, 35, 255))
            d.ellipse((ex - 6, 385, ex + 4, 397), fill=(255, 255, 255, 255))
    if mouth_open:
        d.ellipse((430, 470, 470, 505), fill=(170, 70, 70, 255))
    else:
        d.arc((420, 460, 480, 495), 20, 160, fill=(150, 60, 60, 255), width=5)
    for i in range(6):                                                              # texture for phase correlation
        d.line((330 + i * 45, 210, 340 + i * 45, 290), fill=(70, 55, 50, 255), width=3)
    return im


def _drift(im, s, tx, ty, size=(1000, 1400)):
    """Apply the drift the importer must undo: neutral = other * s + t  ⇒  other = (neutral - t) / s."""
    a = s
    return im.transform(size, Image.AFFINE, (a, 0, tx, 0, a, ty), resample=Image.BICUBIC)


def selftest():
    neutral = _synthetic()
    cases = [("happy", 1.000, 0.0, 0.0, {}),
             ("blink", 1.040, 14.0, -9.0, {"eyes_closed": True}),
             ("talk", 0.962, -11.5, 6.25, {"mouth_open": True}),
             ("surprised", 1.075, 22.0, 17.0, {"hair_shift": 10})]
    fr = frame_of(neutral)
    nf = warp(neutral, fr)
    fails = 0
    for name, s, tx, ty, kw in cases:
        other = _drift(_synthetic(**kw), s, tx, ty)
        rs, rtx, rty, iou, aligned = align(neutral, other, fr)
        # What matters is where face features land, not s and t separately (a small scale error is absorbed by t):
        # map points across the face (eyes, mouth, face edges, in the drifted image) with the true and found transforms.
        pts = [(450 + dx - tx, 400 + dy - ty) for dx, dy in ((-60, 0), (60, 0), (0, 85), (-150, -40), (150, -40))]
        pts = [(x / s, y / s) for x, y in pts]
        err_px = max(max(abs(x * rs + rtx - (x * s + tx)), abs(y * rs + rty - (y * s + ty))) for x, y in pts)
        ok = err_px <= 1.0 and iou >= 0.97
        if name in FACE_ONLY:
            patched, cover = patch_face(nf, aligned)
            # outside the face box the patched image must equal neutral exactly
            pn, pp = np.asarray(nf), np.asarray(patched)
            h, w, _ = pn.shape
            x0, x1, y0, y1 = FACE_BOX
            outside = np.ones((h, w), bool)
            outside[int(y0 * h): int(y1 * h), int(x0 * w): int(x1 * w)] = False
            ok = ok and np.array_equal(pn[outside], pp[outside]) and cover > 0
        fails += 0 if ok else 1
        print(f"  {'PASS' if ok else 'FAIL'} {name:10s} true s={s:.3f} t=({tx:+.2f},{ty:+.2f})  "
              f"found s={rs:.3f} t=({rtx:+.2f},{rty:+.2f})  face error {err_px:.2f}px  overlap {iou:.3f}")
    # background keying for images without transparency
    flat = Image.new("RGB", (900, 1300), (255, 255, 255))
    flat.paste(neutral, (0, 0), neutral)
    keyed, did = ensure_alpha(flat)
    agree = (np.asarray(keyed)[..., 3] > 127) == (np.asarray(neutral)[..., 3] > 127)
    ok = did and agree.mean() > 0.995
    fails += 0 if ok else 1
    print(f"  {'PASS' if ok else 'FAIL'} white background keyed out ({agree.mean() * 100:.2f}% of pixels agree)")
    print("import_private selftest " + ("OK" if fails == 0 else f"FAILED: {fails}"))
    return 0 if fails == 0 else 1


if __name__ == "__main__":
    ap = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    ap.add_argument("--src", default=SRC)
    ap.add_argument("--out", default=OUT)
    ap.add_argument("--preview")
    ap.add_argument("--selftest", action="store_true")
    a = ap.parse_args()
    sys.exit(selftest() if a.selftest else import_all(a.src, a.out, a.preview))
