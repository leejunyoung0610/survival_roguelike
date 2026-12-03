#!/usr/bin/env python3
"""
Placeholder art for the stage, authored as SVG parts and rasterized to PNG sprites.

Why parts: the game animates characters by moving sprites on a rig (cut-out animation), the same way a
commissioned PSD with one layer per part would be used. Every sprite here has a stable id, canvas and pivot;
replacing the PNG (same id, same pivot) swaps the art without touching code. See docs/ART_SPEC.md.

Style: Korean emoticon / webtoon SD (about 2.3 heads tall), warm dark-brown outlines, soft pastel fills.
Hair is authored in white/grey and tinted at runtime (any hair color from data), with an untinted
highlight overlay ("angel ring").

Usage:
  python3 tools/art/build_art.py            # writes art/src/*.svg, unity/Assets/Resources/Art/*.png, sprites.json
  python3 tools/art/build_art.py --preview  # contact sheet (see tools/art/preview.py; previews go to /tmp or out/, never into git)
Requires: rsvg-convert (librsvg), Pillow (preview only), fonts Pretendard/Jua installed for text in backgrounds.
"""
import json
import math
import os
import shutil
import subprocess
import sys
import tempfile

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
SRC_DIR = os.path.join(ROOT, "art", "src")
OUT_DIR = os.path.join(ROOT, "unity", "Assets", "Resources", "Art")
MANIFEST = os.path.join(OUT_DIR, "sprites.json")

PPU = 300  # art pixels per rig unit (head radius 0.33u ≈ 100px)

# ---------------------------------------------------------------- palette
LINE = "#2A2321"   # one line color for both characters (art guide: same pen for him and her)
SKIN = "#FFE9DD"
SKIN_SH = "#F6CFC0"
BLUSH = "#FF9CA0"
EYE = "#3A2422"
MOUTH_IN = "#A8404A"
TONGUE = "#FF8E8E"
WHITE = "#FFFFFF"
SW = 7  # contour width in art px; inner details use 3–4.5 (line-weight variation)

PARTS = []


def part(pid, w, h, px, py, body, tint=False, group="", note="", wobble=2.4):
    """Register a sprite. (px, py) = pivot inside the w×h canvas; body is drawn with the pivot at (0, 0).
    wobble = hand-drawn jitter in px (0 = exact geometry). Same noise field for every layer of a canvas, so layers
    that must line up (eyes in a face) stay aligned."""
    PARTS.append(dict(id=pid, w=w, h=h, px=px, py=py, body=body, tint=tint, group=group, note=note, wobble=wobble))


def svg_doc(p, scale=1.0):
    W, H = p["w"], p["h"]
    body = p["body"]
    defs = ""
    if p.get("wobble"):
        x0, y0 = -p["px"], -p["py"]
        defs = (f'<defs><filter id="wob" filterUnits="userSpaceOnUse" x="{x0}" y="{y0}" width="{W}" height="{H}">'
                f'<feTurbulence type="fractalNoise" baseFrequency="0.022" numOctaves="2" seed="11" result="n"/>'
                f'<feDisplacementMap in="SourceGraphic" in2="n" scale="{p["wobble"]}" xChannelSelector="R" yChannelSelector="G"/>'
                f'</filter></defs>')
        body = f'<g filter="url(#wob)">{body}</g>'
    return (f'<svg xmlns="http://www.w3.org/2000/svg" width="{W*scale:.0f}" height="{H*scale:.0f}" '
            f'viewBox="{-p["px"]} {-p["py"]} {W} {H}">\n{defs}{body}\n</svg>\n')


def stroke(c=LINE, w=SW):
    return f'stroke="{c}" stroke-width="{w}" stroke-linejoin="round" stroke-linecap="round"'


def path(d, fill="none", st=None, extra=""):
    s = st if st is not None else stroke()
    return f'<path d="{d}" fill="{fill}" {s} {extra}/>'


def mirror_x(d):
    """Mirror a path made only of absolute M/L/C/Q/Z commands with numeric pairs."""
    out, toks = [], d.replace(",", " ").split()
    i, cmd = 0, None
    while i < len(toks):
        t = toks[i]
        if t.isalpha():
            out.append(t)
            cmd = t
            i += 1
            continue
        x, y = float(toks[i]), float(toks[i + 1])
        out.append(f"{-x:g},{y:g}")
        i += 2
    return " ".join(out)


def both(d, fill="none", st=None, extra=""):
    return path(d, fill, st, extra) + path(mirror_x(d), fill, st, extra)


# ================================================================ HEAD (shared canvas)
# Head-local px, y down, head center (0,0), face ≈ x ±98, y -96..+86. Canvas holds long hair down to +300.
HW, HH, HPX, HPY = 400, 520, 200, 200


def head_part(pid, body, tint=False, note=""):
    part(pid, HW, HH, HPX, HPY, body, tint=tint, group="head", note=note)


FACE_D = "M -98,2 C -98,-60 -54,-97 0,-97 C 54,-97 98,-60 98,2 C 98,48 70,86 0,88 C -70,86 -98,48 -98,2 Z"


def face_base(ears=True, neck=True):
    s = ""
    if neck:
        s += path("M -26,70 L -24,112 L 24,112 L 26,70 Z", SKIN, stroke())
        s += path("M -24,80 Q 0,96 24,80 L 24,92 Q 0,104 -24,92 Z", SKIN_SH, 'stroke="none"')
    if ears:
        s += both("M -92,-6 C -112,-14 -118,18 -96,30", SKIN, stroke())
        s += both("M -98,4 C -106,4 -106,16 -98,20", "none", stroke(SKIN_SH, 4))
    s += path(FACE_D, SKIN, stroke())
    # tiny nose
    s += '<ellipse cx="0" cy="32" rx="3.2" ry="2.4" fill="#EBA28F"/>'
    return s


# ---------------------------------------------------------------- her eyes
def her_eye_open(x, y, s=1.0, look=0.0):
    """One big webtoon eye: dark iris oval, two highlights, a lash line with a flick (outer side)."""
    side = -1 if x < 0 else 1
    ix = x + look * 6
    g = (f'<ellipse cx="{ix}" cy="{y}" rx="{12*s}" ry="{16*s}" fill="{EYE}"/>'
         f'<ellipse cx="{ix}" cy="{y+7*s}" rx="{8*s}" ry="{7*s}" fill="#6B4440" opacity="0.9"/>'
         f'<circle cx="{ix-4*side*s - 1}" cy="{y-6*s}" r="{4.6*s}" fill="{WHITE}"/>'
         f'<circle cx="{ix+5*side*s}" cy="{y+7*s}" r="{2.2*s}" fill="{WHITE}" opacity="0.9"/>')
    # upper lash: thick arc + flick at the outer corner
    lx0, lx1 = x - side * 15, x + side * 15
    g += path(f"M {lx0},{y-11} Q {x},{y-24} {lx1},{y-13}", "none", stroke(LINE, 5.5))
    g += path(f"M {lx1},{y-13} L {x+side*21},{y-19}", "none", stroke(LINE, 4))
    return g


def her_brows(kind="soft"):
    if kind == "angry":
        d = "M -54,-26 L -22,-16"
    elif kind == "sad":
        d = "M -52,-16 L -22,-26"
    elif kind == "up":
        d = "M -54,-30 Q -40,-38 -24,-32"
    else:
        d = "M -54,-24 Q -40,-31 -24,-26"
    return both(d, "none", stroke("#6A4A42", 4.5))


def eyes_set(prefix, eye_fn, brows_fn, extra_lash=True):
    """Eyes and brows are separate layers: brows are drawn above the fringe (webtoon convention)."""
    E, B = {}, {}
    E["dot"] = eye_fn(-40, 14) + eye_fn(40, 14)
    B["dot"] = brows_fn("soft")
    E["away"] = eye_fn(-40, 14, look=-1) + eye_fn(40, 14, look=-1)
    B["away"] = brows_fn("soft")
    # ^ ^ happy
    hap = both("M -54,20 Q -40,-2 -26,20", "none", stroke(LINE, 6))
    if extra_lash:
        hap += both("M -54,20 L -60,16", "none", stroke(LINE, 4))
    E["happy"] = hap
    B["happy"] = brows_fn("up")
    # closed (u u)
    clo = both("M -54,10 Q -40,26 -26,10", "none", stroke(LINE, 6))
    if extra_lash:
        clo += both("M -52,14 L -58,20", "none", stroke(LINE, 4))
    E["closed"] = clo
    B["closed"] = brows_fn("soft")
    # half-lidded (tired)
    half = ""
    for x in (-40, 40):
        half += f'<ellipse cx="{x}" cy="{20}" rx="12" ry="9" fill="{EYE}"/><circle cx="{x-3}" cy="18" r="2.6" fill="{WHITE}"/>'
    half += both("M -56,13 L -24,13", "none", stroke(LINE, 6))
    E["half"] = half
    B["half"] = brows_fn("sad")
    # angry: eyes cut by a slanted lid
    ang = eye_fn(-40, 16, 0.92) + eye_fn(40, 16, 0.92)
    ang += both("M -58,0 L -22,10 L -22,-2 L -58,-12 Z", SKIN, 'stroke="none"')
    ang += both("M -56,0 L -22,9", "none", stroke(LINE, 6))
    E["angry"] = ang
    B["angry"] = brows_fn("angry")
    # sad: open eyes, watery bottom shine
    sad = eye_fn(-40, 16) + eye_fn(40, 16)
    sad += both("M -50,30 Q -40,35 -30,30", "none", stroke("#BFE4FF", 3.5))
    E["sad"] = sad
    B["sad"] = brows_fn("sad")
    # wide (shock): white eyes, small pupils
    wide = ""
    for x in (-40, 40):
        wide += (f'<ellipse cx="{x}" cy="12" rx="14" ry="17" fill="{WHITE}" {stroke(LINE, 4.5)}/>'
                 f'<circle cx="{x}" cy="14" r="5" fill="{EYE}"/>')
    E["wide"] = wide
    B["wide"] = brows_fn("up")
    # dizzy spirals
    dz = ""
    for x in (-40, 40):
        dz += path(f"M {x},12 m -2,0 a 2,2 0 1,1 4,0 a 5,5 0 1,1 -10,0 a 8,8 0 1,1 16,0 a 11,11 0 1,1 -22,0",
                   "none", stroke(LINE, 4))
    E["dizzy"] = dz
    B["dizzy"] = brows_fn("sad")
    # love: heart eyes
    lv = ""
    for x in (-40, 40):
        lv += path(f"M {x},28 C {x-22},12 {x-14},-4 {x},6 C {x+14},-4 {x+22},12 {x},28 Z", "#FF5A7A", stroke(LINE, 4))
        lv += f'<circle cx="{x-6}" cy="8" r="3" fill="{WHITE}" opacity="0.9"/>'
    E["love"] = lv
    B["love"] = brows_fn("up")
    for k, v in E.items():
        head_part(f"{prefix}_eyes_{k}", v)
        head_part(f"{prefix}_brows_{k}", B[k])


# ---------------------------------------------------------------- mouths (shared)
def mouths(prefix, lip=None):
    ink = lip or LINE
    M = {}
    M["smile"] = path("M -11,50 Q 0,60 11,50", "none", stroke(ink, 5))
    M["bigsmile"] = (path("M -17,47 Q 0,50 17,47 Q 15,70 0,70 Q -15,70 -17,47 Z", MOUTH_IN, stroke(ink, 5))
                     + path("M -9,64 Q 0,58 9,64 Q 6,69 0,69 Q -6,69 -9,64 Z", TONGUE, 'stroke="none"'))
    M["flat"] = path("M -9,54 L 9,54", "none", stroke(ink, 5))
    M["frown"] = path("M -11,58 Q 0,49 11,58", "none", stroke(ink, 5))
    M["o"] = f'<ellipse cx="0" cy="56" rx="7" ry="8.5" fill="{MOUTH_IN}" {stroke(ink, 4.5)}/>'
    M["wavy"] = path("M -16,55 Q -10,49 -5,55 Q 0,61 5,55 Q 10,49 16,55", "none", stroke(ink, 4.5))
    M["grit"] = (f'<rect x="-15" y="47" width="30" height="16" rx="6" fill="{WHITE}" {stroke(ink, 4.5)}/>'
                 + path("M -13,55 L 13,55", "none", stroke(ink, 3)))
    M["pout"] = path("M -6,50 Q 3,53 -2,56 Q 5,59 -6,62", "none", stroke(ink, 4.5))
    suffix = "_lip" if lip else ""
    for k, v in M.items():
        head_part(f"{prefix}_mouth_{k}{suffix}", v)


def blush_part(pid):
    s = ""
    for x in (-60, 60):
        s += f'<ellipse cx="{x}" cy="38" rx="17" ry="9" fill="{BLUSH}" opacity="0.75"/>'
        for k in (-7, 0, 7):
            s += path(f"M {x+k-3},{43} L {x+k+3},{33}", "none", stroke("#F2707E", 2.6))
    head_part(pid, s)


# Hair is tinted at runtime: color ids used by her_gen.json → multiply color (white art × color = color).
HAIR_COLORS = {"black": "#2A2220", "dark_brown": "#4E3226", "ash_brown": "#7D6D63", "milk_brown": "#B98B66"}

# ================================================================ HER HAIR (tintable: white/grey + dark line)
HAIR = "#FFFFFF"
HAIR_SH = "#C8C3C0"
HAIR_LN = "#3A2A28"
HAIR_STR = "#B9B2AE"


def hst(w=SW):
    return stroke(HAIR_LN, w)


# Crown shared by every front style. Only the outer silhouette is stroked; the hairline is hidden under bangs.
CROWN_OUT = "M -116,16 C -126,-78 -72,-134 0,-134 C 72,-134 126,-78 116,16"
CROWN_FILL = CROWN_OUT + " C 104,-40 62,-88 0,-88 C -62,-88 -104,-40 -116,16 Z"


def crown():
    return path(CROWN_FILL, HAIR, 'stroke="none"') + path(CROWN_OUT, "none", hst())


def _split(p0, p1, p2, p3, t):
    """de Casteljau: return (first, second) halves of a cubic as point quads."""
    lerp = lambda a, b: (a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t)
    a, b, c = lerp(p0, p1), lerp(p1, p2), lerp(p2, p3)
    d, e = lerp(a, b), lerp(b, c)
    f = lerp(d, e)
    return (p0, a, d, f), (f, e, c, p3)


def _c(q):
    return f"M {q[0][0]:.1f},{q[0][1]:.1f} C {q[1][0]:.1f},{q[1][1]:.1f} {q[2][0]:.1f},{q[2][1]:.1f} {q[3][0]:.1f},{q[3][1]:.1f}"


def strand(xc, yt, xtip, ytip, w, fill=HAIR, sw=4.5, stroke_from=0.45):
    """Leaf-shaped lock. Filled whole; only the lower part of each long side is stroked, so the roots melt
    into the crown instead of drawing a comb of lines over it."""
    L = ytip - yt
    lq = ((xc - w, yt), (xc - w, yt + L * 0.55), (xtip - w * 0.55, ytip - L * 0.28), (xtip, ytip))
    rq = ((xtip, ytip), (xtip + w * 0.55, ytip - L * 0.28), (xc + w, yt + L * 0.55), (xc + w, yt))
    body = _c(lq) + " " + _c(rq)[1 + _c(rq).index("C") - 1:] + " Z"
    s = path(body, fill, 'stroke="none"')
    s += path(_c(_split(*lq, stroke_from)[1]), "none", hst(sw))
    s += path(_c(_split(*rq, 1 - stroke_from)[0]), "none", hst(sw))
    return s


def see_through_bangs():
    """시스루뱅: soft leaf-shaped strands rooted inside the crown, parting near the tips."""
    s = ""
    # (root x, tip x, tip y, half width) — drawn outside-in so the center strands sit on top
    spec = [(-80, -92, -6, 20), (80, 92, -6, 20), (-58, -64, -20, 21), (58, 64, -22, 21),
            (-34, -35, -26, 21), (34, 33, -28, 21), (-10, -11, -24, 20), (14, 16, -30, 19)]
    for xc, xt, yt_, w in spec:
        root = -104 + (xc / 100.0) ** 2 * 34   # follow the crown's curve
        s += strand(xc, root, xt, yt_, w)
    return s


def side_swept_bangs():
    """Short cut: one big swoop from the part, forehead showing on the other side."""
    d = ("M -104,-60 C -70,-104 40,-108 100,-58 C 92,-34 74,-22 50,-26 C 24,-30 0,-44 -20,-46 "
         "C -46,-48 -70,-30 -96,-16 C -102,-30 -106,-44 -104,-60 Z")
    s = path(d, HAIR, hst(5))
    s += path("M -60,-74 C -30,-62 10,-50 40,-36", "none", stroke(HAIR_STR, 3))
    s += path("M -40,-90 C 0,-76 40,-64 80,-52", "none", stroke(HAIR_STR, 3))
    return s


def side_lock(top, length, curl=0, width=26, wave=False):
    """Face-framing lock on the left (mirrored for the right): from the temple down to `length`."""
    x0 = -118
    x1 = x0 + width
    if wave:
        d = (f"M {x0},{top} C {x0-10},{top+40} {x0+8},{top+80} {x0-6},{top+120} "
             f"C {x0-16},{length-40} {x0+2},{length-20} {x0+6+curl},{length} "
             f"C {x1-2},{length-26} {x1+8},{length-70} {x1-2},{top+110} "
             f"C {x1-12},{top+70} {x1+6},{top+40} {x1},{top-6} Z")
    else:
        d = (f"M {x0},{top} C {x0-6},{top+60} {x0-2},{length-40} {x0+4+curl},{length} "
             f"C {x1-4+curl*0.5},{length-18} {x1+2},{length-60} {x1+2},{top+50} "
             f"C {x1+2},{top+30} {x1},{top+10} {x1},{top-6} Z")
    s = both(d, HAIR, hst(5))
    s += both(f"M {x0+12},{top+24} C {x0+10},{top+70} {x0+12},{length-50} {x0+14},{length-22}", "none", stroke(HAIR_STR, 2.6))
    return s


def her_hair_front(style):
    s = ""
    if style == "short_cut":
        s += side_lock(-30, 58, curl=10, width=22)
        s += crown()
        s += side_swept_bangs()
    elif style == "bob":
        s += side_lock(-34, 98, curl=14, width=28)
        s += crown() + see_through_bangs()
    elif style == "ponytail":
        s += both("M -112,-20 C -118,10 -114,40 -102,62 C -98,40 -96,14 -94,-6 Z", HAIR, hst(4.5))
        s += crown() + see_through_bangs()
    elif style == "long_wave":
        s += side_lock(-34, 160, curl=6, width=28, wave=True)
        s += crown() + see_through_bangs()
    else:  # long_straight
        s += side_lock(-34, 176, width=26)
        s += crown() + see_through_bangs()
    return s


def feather_bottom(x0, x1, y, n, depth):
    """Soft scalloped bottom edge from right to left (strand tips)."""
    pts = []
    for i in range(n + 1):
        x = x1 + (x0 - x1) * i / n
        pts.append(x)
    d = ""
    for i in range(n):
        xa, xb = pts[i], pts[i + 1]
        xm = (xa + xb) / 2
        tip = y + (depth if i % 2 == 0 else depth * 0.55)
        d += f" Q {xm},{tip} {xb},{y}"
    return d


def her_hair_back(style):
    if style == "long_straight":
        d = ("M -118,-50 C -130,30 -126,140 -116,236" + feather_bottom(-116, 116, 236, 8, 14)[::1].replace("", "")
             + " C 126,140 130,30 118,-50 Z")
        # feather_bottom walks right→left; build left→right instead
        d = ("M -118,-50 C -130,30 -126,140 -116,236" + feather_bottom(116, -116, 236, 8, 14)
             + " C 126,140 130,30 118,-50 Z")
        s = path(d, HAIR, hst())
        for x in (-80, -30, 30, 80):
            s += path(f"M {x},140 C {x*1.02},180 {x*1.03},210 {x*1.02},234", "none", stroke(HAIR_STR, 3))
        return s
    if style == "long_wave":
        d = ("M -118,-50 C -136,20 -118,70 -136,120 C -152,166 -126,200 -140,236"
             + feather_bottom(140, -140, 236, 8, 18)
             + " C 126,200 152,166 136,120 C 118,70 136,20 118,-50 Z")
        s = path(d, HAIR, hst())
        for sx in (-1, 1):
            s += path(f"M {sx*104},110 C {sx*120},150 {sx*96},180 {sx*114},226", "none", stroke(HAIR_STR, 3))
            s += path(f"M {sx*46},160 C {sx*58},190 {sx*38},210 {sx*50},236", "none", stroke(HAIR_STR, 3))
        return s
    if style == "bob":
        d = ("M -120,-50 C -132,10 -134,70 -122,102 C -110,118 -86,118 -74,106 "
             "C -40,112 40,112 74,106 C 86,118 110,118 122,102 C 134,70 132,10 120,-50 Z")
        return path(d, HAIR, hst())
    if style == "short_cut":
        d = "M -116,-50 C -126,0 -122,40 -110,64 C -60,74 60,74 110,64 C 122,40 126,0 116,-50 Z"
        return path(d, HAIR, hst())
    if style == "ponytail":
        s = path("M -114,-50 C -124,0 -118,36 -106,52 C -60,60 60,60 106,52 C 118,36 124,0 114,-50 Z", HAIR, hst())
        tail = ("M 92,-84 C 150,-100 190,-50 182,20 C 176,80 194,130 172,186 C 164,206 150,214 140,212 "
                "C 150,190 140,170 136,150 C 128,110 140,60 130,20 C 124,-10 112,-40 88,-50 Z")
        t = path(tail, HAIR, hst())
        t += path("M 162,-10 C 160,50 172,100 160,160", "none", stroke(HAIR_STR, 3))
        t += path("M 140,20 C 146,70 144,110 150,150", "none", stroke(HAIR_STR, 3))
        return s + f'<g transform="scale(-1,1)">{t}</g>'
    return ""


def her_hair_highlight(style):
    """Untinted overlay: angel ring on the crown (+ a streak for 'just dyed' is drawn by code via alpha)."""
    s = path("M -62,-106 C -34,-122 34,-122 62,-106", "none", 'stroke="#FFFFFF" stroke-width="9" stroke-linecap="round" opacity="0.5"')
    s += path("M -44,-114 L -36,-118 M 38,-118 L 46,-114", "none", 'stroke="#FFFFFF" stroke-width="5" stroke-linecap="round" opacity="0.65"')
    return s


def scrunchie():
    return '<g transform="scale(-1,1)">' + (f'<ellipse cx="100" cy="-74" rx="17" ry="22" fill="#F5C34B" {stroke(LINE, 4.5)} transform="rotate(-24 100 -74)"/>'
            + path("M 92,-90 Q 102,-74 94,-58", "none", stroke("#D99E2B", 3))) + '</g>'


# ---------------------------------------------------------------- accessories (head canvas)
def acc_earring(big=False):
    s = ""
    for x in (-98, 98):
        if big:
            s += path(f"M {x},28 L {x},52", "none", stroke("#C9962E", 3.5))
            s += path(f"M {x},50 C {x-12},62 {x-8},78 {x},80 C {x+8},78 {x+12},62 {x},50 Z", "#F5C34B", stroke(LINE, 3.5))
        else:
            s += f'<circle cx="{x}" cy="32" r="6" fill="#F5C34B" {stroke(LINE, 3)}/>'
    return s


def acc_glasses():
    s = ""
    for x in (-40, 40):
        s += f'<circle cx="{x}" cy="14" r="25" fill="#FFFFFF" fill-opacity="0.18" {stroke("#5A4038", 4.5)}/>'
    s += path("M -15,10 Q 0,2 15,10", "none", stroke("#5A4038", 4.5))
    s += both("M -65,8 L -94,0", "none", stroke("#5A4038", 4.5))
    return s


def acc_hairpin():
    """On the side facing the partner (+x)."""
    return (f'<rect x="38" y="-60" width="38" height="11" rx="5.5" fill="#FF9CB8" {stroke(LINE, 4)} transform="rotate(-24 57 -54)"/>'
            f'<circle cx="80" cy="-70" r="7" fill="#FFE07A" {stroke(LINE, 3.5)}/>')


# ================================================================ HERO (졸라맨: pen line, white round head, red snapback)
# Head canvas, head radius 100 px (the game scales it to Rig.HeadRadius). Black pen + one accent (red cap).
HERO_HAIR = "#2A2321"
HERO_SHAVE = "#B3ACA8"
CAP = "#E5483B"
CAP_SH = "#B93429"


def hero_head():
    """White round head; the outline is thicker at the bottom (a pen pressing down), not a perfect ring."""
    return (f'<circle cx="0" cy="0" r="101" fill="{LINE}"/>'
            f'<circle cx="0.6" cy="-2.6" r="95" fill="#FFFFFF"/>')


def hero_eyes():
    E, B = {}, {}
    dot = lambda x, y=6, rx=7.5, ry=10.5: f'<ellipse cx="{x}" cy="{y}" rx="{rx}" ry="{ry}" fill="{LINE}"/>'
    E["dot"] = dot(-34) + dot(34)
    E["away"] = dot(-42) + dot(26)
    E["happy"] = both("M -46,12 Q -34,-6 -22,12", "none", stroke(LINE, 6.5))
    E["closed"] = both("M -46,4 Q -34,16 -22,4", "none", stroke(LINE, 6.5))
    E["half"] = (dot(-34, 10, 7.5, 6) + dot(34, 10, 7.5, 6)) + both("M -46,4 L -22,4", "none", stroke(LINE, 6))
    E["angry"] = dot(-34, 8) + dot(34, 8)
    E["sad"] = dot(-34, 8) + dot(34, 8) + both("M -40,26 Q -34,30 -28,26", "none", stroke("#7EC8F2", 3.5))
    E["wide"] = "".join(f'<circle cx="{x}" cy="4" r="14" fill="#FFFFFF" {stroke(LINE, 4.5)}/><circle cx="{x}" cy="5" r="4" fill="{LINE}"/>' for x in (-34, 34))
    E["dizzy"] = "".join(path(f"M {x},6 m -2,0 a 2,2 0 1,1 4,0 a 5,5 0 1,1 -10,0 a 8,8 0 1,1 16,0 a 11,11 0 1,1 -22,0", "none", stroke(LINE, 3.8)) for x in (-34, 34))
    E["love"] = "".join(path(f"M {x},20 C {x-20},6 {x-12},-10 {x},0 C {x+12},-10 {x+20},6 {x},20 Z", CAP, stroke(LINE, 3.5)) for x in (-34, 34))
    B["angry"] = both("M -50,-18 L -22,-6", "none", stroke(LINE, 7))
    B["sad"] = both("M -48,-8 L -22,-18", "none", stroke(LINE, 7))
    B["wide"] = both("M -48,-24 Q -36,-30 -22,-24", "none", stroke(LINE, 6))
    B["half"] = both("M -48,-10 L -22,-12", "none", stroke(LINE, 6))
    for k, v in E.items():
        head_part(f"hero_eyes_{k}", v)
        head_part(f"hero_brows_{k}", B.get(k, ""))


def hero_mouths():
    M = {}
    M["smile"] = path("M -12,44 Q 0,54 12,44", "none", stroke(LINE, 5.5))
    M["bigsmile"] = (path("M -18,40 Q 0,43 18,40 Q 16,64 0,64 Q -16,64 -18,40 Z", LINE, stroke(LINE, 4))
                     + path("M -8,58 Q 0,52 8,58 Q 5,62 0,62 Q -5,62 -8,58 Z", CAP, 'stroke="none"'))
    M["flat"] = path("M -10,48 L 10,48", "none", stroke(LINE, 5.5))
    M["frown"] = path("M -12,54 Q 0,44 12,54", "none", stroke(LINE, 5.5))
    M["o"] = f'<ellipse cx="0" cy="50" rx="7" ry="9" fill="{LINE}"/>'
    M["wavy"] = path("M -16,50 Q -10,44 -5,50 Q 0,56 5,50 Q 10,44 16,50", "none", stroke(LINE, 4.5))
    M["grit"] = (f'<rect x="-15" y="41" width="30" height="16" rx="5" fill="#FFFFFF" {stroke(LINE, 4.5)}/>'
                 + path("M -13,49 L 13,49 M -5,42 L -5,56 M 5,42 L 5,56", "none", stroke(LINE, 2.6)))
    M["pout"] = path("M -6,44 Q 4,47 -2,50 Q 5,53 -6,56", "none", stroke(LINE, 4.5))
    for k, v in M.items():
        head_part(f"hero_mouth_{k}", v)
    s = ""
    for x in (-58, 58):
        for k in (-8, 0, 8):
            s += path(f"M {x+k-4},{36} L {x+k+4},{24}", "none", stroke(CAP, 3.2))
    head_part("hero_blush", s)


def hero_hair(style):
    """Hair is read OUTSIDE the cap (art guide): each style has its own silhouette at the temples, on the forehead
    and through the snapback hole. Full tops are drawn too, for the moments the cap is off."""
    ink = stroke(LINE, 5)
    top = "M -102,-20 C -110,-96 -60,-134 0,-134 C 60,-134 110,-96 102,-20 Z"
    if style == "dandy":
        # neat sides hugging the head + one heavy fringe down to the brows
        s = path(top, HERO_HAIR, ink)
        s += both("M -104,-44 C -116,-10 -114,24 -106,44 C -100,52 -92,50 -90,42 C -94,20 -94,-10 -90,-44 Z", HERO_HAIR, ink)
        s += path("M -88,-46 C -60,-62 50,-66 92,-44 C 88,-26 74,-16 56,-18 C 34,-20 12,-14 -10,-14 "
                  "C -36,-14 -64,-22 -88,-30 Z", HERO_HAIR, ink)
        s += path("M -60,-40 C -30,-30 10,-26 50,-28", "none", stroke("#5B514D", 2.6))
        return s
    if style == "twoblock":
        # shaved sides (grey, stubble) under a heavy top; short fringe through the strap
        s = both("M -104,-40 C -110,-10 -106,14 -98,26 L -90,22 C -94,4 -94,-18 -90,-42 Z", HERO_SHAVE, stroke(LINE, 4))
        for y in (-24, -10, 4, 16):
            s += both(f"M -100,{y} l 3,1", "none", stroke("#8B837F", 2.4))
        s += path("M -96,-38 C -104,-100 -58,-140 0,-140 C 58,-140 104,-100 96,-38 C 70,-46 40,-50 0,-50 C -40,-50 -70,-46 -96,-38 Z", HERO_HAIR, ink)
        s += path("M -26,-56 L -18,-30 L -6,-48 L 4,-28 L 14,-48 L 26,-34 L 30,-56 Z", HERO_HAIR, ink)
        return s
    if style == "perm":
        # 가르마펌: volume bursting out of the snapback hole + wavy parted fringe + curls at the temples
        s = path(top, HERO_HAIR, ink)
        s += path("M -24,-60 C -40,-90 -30,-126 0,-128 C 34,-130 48,-104 36,-84 C 30,-74 18,-72 12,-80 "
                  "C 22,-88 20,-104 6,-106 C -10,-106 -16,-88 -6,-74 C 0,-64 -10,-56 -24,-60 Z", HERO_HAIR, ink)
        s += path("M -10,-52 C 10,-60 50,-58 82,-40 C 96,-30 98,-12 86,-4 C 82,-18 70,-26 54,-24 "
                  "C 40,-22 30,-30 22,-36 C 10,-44 0,-44 -10,-40 Z", HERO_HAIR, ink)
        for (x, y, r) in ((-108, -30, 17), (-110, -2, 16), (-100, 22, 13), (108, -30, 17), (110, -2, 16), (100, 22, 13)):
            s += f'<circle cx="{x}" cy="{y}" r="{r}" fill="{HERO_HAIR}" {ink}/>'
            s += path(f"M {x-6},{y-2} q 6,-7 12,0", "none", stroke("#5B514D", 2.4))
        s += path("M 40,-40 C 52,-38 62,-32 66,-24", "none", stroke("#5B514D", 2.6))
        return s
    if style == "disaster":
        # 망한 버섯머리: a wide flat bowl rim sticking out all around, blunt bangs straight across
        s = path(top, HERO_HAIR, ink)
        s += path("M -128,-6 C -134,-40 -118,-62 -96,-66 L 96,-66 C 118,-62 134,-40 128,-6 "
                  "C 120,-2 108,-2 100,-6 L 100,-10 L -100,-10 L -100,-6 C -108,-2 -120,-2 -128,-6 Z", HERO_HAIR, ink)
        s += path("M -92,-12 L 92,-12", "none", stroke("#5B514D", 2.6))
        return s
    # basic (덥수룩): messy tufts poking out at the temples + a few strands on the forehead
    s = path(top, HERO_HAIR, ink)
    s += both("M -100,-44 L -128,-40 L -108,-26 L -132,-14 L -104,-6 L -116,8 L -96,6 Z", HERO_HAIR, ink)
    s += path("M -40,-58 L -34,-30 L -20,-52 L -10,-26 L 2,-52 L 14,-30 L 22,-54 L 36,-34 L 40,-58 Z", HERO_HAIR, ink)
    return s


def cap_front():
    """Backwards snapback seen from the front: red dome, the strap opening (a real hole: hair shows through) on the
    forehead, seams, top button."""
    dome = ("M -108,-34 C -114,-100 -64,-142 0,-142 C 64,-142 114,-100 108,-34 C 74,-48 36,-56 0,-56 "
            "C -36,-56 -74,-48 -108,-34 Z")
    hole = "M -24,-56 C -24,-80 -12,-90 0,-90 C 12,-90 24,-80 24,-56 Z"
    s = f'<path d="{dome} {hole}" fill="{CAP}" fill-rule="evenodd" {stroke(LINE, 7)}/>'
    s += path("M 108,-34 C 114,-100 64,-142 0,-142 C 50,-120 84,-90 90,-46 Z", CAP_SH, 'stroke="none" opacity="0.55"')
    s += path("M 0,-142 C -36,-120 -56,-90 -60,-52", "none", stroke(CAP_SH, 3.5))
    s += path("M 0,-142 C 36,-120 56,-90 60,-52", "none", stroke(CAP_SH, 3.5))
    s += f'<rect x="-34" y="-66" width="68" height="12" rx="4" fill="#33333B" {stroke(LINE, 3.5)}/>'
    for x in (-18, -5, 8):
        s += f'<circle cx="{x}" cy="-60" r="2.4" fill="#C9CBD3"/>'
    s += f'<circle cx="0" cy="-142" r="8" fill="{CAP}" {stroke(LINE, 4.5)}/>'
    return s


def cap_brim():
    """The bill sits at the cap's bottom rim at the back of the head, so behind a front-facing head it pokes out on
    the side away from the partner at rim height, pointing back and a little down. Thick at the root, rounded tip,
    with its darker underside: a bill, not a ribbon."""
    top = "M -84,-74 C -112,-84 -146,-82 -168,-70 C -178,-64 -176,-52 -164,-50 C -140,-52 -110,-56 -86,-52 Z"
    under = "M -164,-50 C -140,-52 -110,-56 -86,-52 L -86,-42 C -112,-44 -140,-40 -160,-40 C -170,-41 -172,-46 -164,-50 Z"
    return path(under, "#8E261E", stroke(LINE, 5)) + path(top, CAP_SH, stroke(LINE, 6.5))


# ================================================================ HER BUST (card standing, visual-novel style)
# Same pivot as the head canvas (head center), so head layers and the bust line up without offsets.
# Adult proportions: shoulders ≈ 2.3 face widths, long neck, sloped shoulders, waist, arms apart from the torso
# (background shows between arm and waist). The card frame crops the bust around y ≈ +420.
BUW, BUH, BUPX, BUPY = 900, 860, 450, 240


def bust_part(pid, body, tint=False):
    part(pid, BUW, BUH, BUPX, BUPY, body, tint=tint, group="bust")


def bust_neck():
    s = path("M -22,58 C -22,90 -26,118 -30,140 L 30,140 C 26,118 22,90 22,58 Z", SKIN, stroke(LINE, 5))
    s += path("M -22,70 Q 0,96 22,70 L 22,88 Q 0,110 -22,88 Z", SKIN_SH, 'stroke="none"')
    return s


TORSO_R = "C 70,142 140,150 178,176 C 196,190 198,214 192,236 C 176,300 160,380 150,440 C 152,500 160,560 168,640"


def torso_path():
    """Collar line to the shoulders, down the sides to the waist and hips (mirrored)."""
    right = "M 0,138 C 20,138 40,138 " + TORSO_R.split("C", 1)[1].strip() if False else None
    return ("M -30,132 C -60,146 -110,164 -152,186 C -172,198 -180,220 -176,244 C -164,300 -150,380 -140,440 "
            "C -142,500 -150,560 -158,640 L 158,640 C 150,560 142,500 140,440 C 150,380 164,300 176,244 "
            "C 180,220 172,198 152,186 C 110,164 60,146 30,132 Z")


def arm_path(side, crossed=False):
    """Hanging arm from the shoulder; crossed = upper arm only (ends at the elbow, forearm drawn by the overlay)."""
    sx = side
    if crossed:
        return (f"M {sx*146},184 C {sx*178},190 {sx*196},218 {sx*198},256 C {sx*200},300 {sx*198},350 {sx*192},398 "
                f"C {sx*184},424 {sx*152},428 {sx*146},402 C {sx*146},350 {sx*150},300 {sx*156},252 Z")
    return (f"M {sx*146},184 C {sx*178},190 {sx*196},218 {sx*198},256 C {sx*202},330 {sx*202},400 {sx*196},460 "
            f"C {sx*192},520 {sx*190},580 {sx*188},640 L {sx*152},640 C {sx*154},580 {sx*156},520 {sx*158},460 "
            f"C {sx*154},400 {sx*152},330 {sx*156},252 Z")


def forearms_crossed(fill, sh):
    """Two forearms crossing under the chest, elbows at the sides, hands tucked at the opposite upper arm."""
    back = (f'<path d="M 176,380 C 110,366 0,356 -130,340 C -156,336 -166,368 -142,374 C 0,392 110,408 176,424 Z" '
            f'fill="{fill}" {stroke()}/>')
    front = (f'<path d="M -176,392 C -110,380 0,378 130,358 C 156,352 168,384 144,392 C 0,418 -110,430 -176,436 Z" '
             f'fill="{fill}" {stroke()}/>')
    fold = path("M -140,420 C -40,410 60,396 124,382", "none", stroke(sh, 3.5))
    hands = (f'<path d="M 130,358 C 150,344 180,348 182,368 C 183,384 162,390 146,390 Z" fill="{SKIN}" {stroke(LINE, 5)}/>'
             f'<path d="M -130,340 C -152,330 -180,336 -180,354 C -180,368 -162,374 -144,372 Z" fill="{SKIN}" {stroke(LINE, 5)}/>')
    return back + front + fold + hands


def bust_body(col, sh, line_in, crossed=False, sleeve=None, skin_arms=False):
    """Torso + both arms in one outfit color (sleeves), shading on the far side, inner lines thin."""
    s = bust_neck()
    s += path(torso_path(), col, stroke())
    s += path("M 150,440 C 152,500 160,560 168,640 L 120,640 C 118,560 118,500 124,440 C 130,360 150,280 170,220 "
              "C 190,236 176,300 150,440 Z", sh, 'stroke="none" opacity="0.45"')
    arm_col = SKIN if skin_arms else (sleeve or col)
    for side in (-1, 1):
        s += path(arm_path(side, crossed), arm_col, stroke())
    if not crossed:
        s += both("M -172,470 C -172,520 -170,580 -168,640", "none", stroke(line_in, 3.5))
    else:
        s += forearms_crossed(arm_col, SKIN_SH if skin_arms else sh)
    return s


def bust_casual(crossed=False):
    col, sh, dk = "#C8B8F2", "#A996DE", "#8A76C6"
    s = bust_body(col, sh, dk, crossed)
    s += path("M -42,136 C -26,160 26,160 42,136", "none", stroke(dk, 5))
    s += path("M -36,142 C -22,164 22,164 36,142", "none", stroke(dk, 2.6))
    if not crossed:
        s += path("M 0,330 C -26,306 -22,276 0,292 C 22,276 26,306 0,330 Z", "#FF7C9C", stroke(LINE, 4))
    else:
        s += path("M 0,320 C -22,300 -18,274 0,288 C 18,274 22,300 0,320 Z", "#FF7C9C", stroke(LINE, 4))
    s += both("M -150,200 C -160,222 -164,244 -164,262", "none", stroke(dk, 3))
    return s


def bust_feminine(crossed=False):
    col, sh = "#F8B9CB", "#EE97B0"
    s = bust_body(col, sh, sh, crossed, skin_arms=True)
    for side in (-1, 1):            # puff sleeves over the shoulders
        x = side * 168
        s += f'<ellipse cx="{x}" cy="222" rx="40" ry="36" fill="{col}" {stroke()}/>'
        s += path(f"M {x-30},236 Q {x},250 {x+30},236", "none", stroke(sh, 3.5))
    s += path("M -42,134 C -50,166 -20,178 0,154 C 20,178 50,166 42,134 C 20,144 -20,144 -42,134 Z", "#FFFFFF", stroke(LINE, 5))
    for y in (214, 262, 310):
        s += f'<circle cx="0" cy="{y}" r="5" fill="#FFFFFF" {stroke(LINE, 3)}/>'
    if not crossed:
        s += path("M -150,436 C -60,452 60,452 150,436 L 152,462 C 60,476 -60,476 -152,462 Z", "#FFFFFF", stroke(LINE, 4.5))
    return s


def bust_street(crossed=False):
    col, sh, dk = "#4C4D5C", "#3C3D4A", "#2E2F3A"
    s = path("M -92,104 C -108,150 -64,186 0,186 C 64,186 108,150 92,104 C 64,124 -64,124 -92,104 Z", sh, stroke())
    s += bust_body(col, sh, "#6A6B7A", crossed)
    s += path("M -92,104 C -108,150 -64,186 0,186 C 64,186 108,150 92,104 C 74,140 42,160 0,160 C -42,160 -74,140 -92,104 Z", sh, stroke(LINE, 5))
    for x in (-18, 18):
        s += path(f"M {x},164 L {x*1.12:.0f},254", "none", stroke("#ECECF2", 5))
        s += f'<rect x="{x*1.12-4:.0f}" y="250" width="8" height="14" rx="3" fill="#9EA0AE"/>'
    if not crossed:
        s += f'<rect x="-40" y="300" width="80" height="26" rx="6" fill="#F5C34B" {stroke(LINE, 4)}/>'
        s += path("M -26,313 L 26,313", "none", stroke(LINE, 3))
    return s


def bust_minimal(crossed=False):
    col, sh, dk = "#DCC6A2", "#C6AC84", "#9E8360"
    s = bust_body(col, sh, dk, crossed)
    s += path("M -32,134 L 0,262 L 32,134 C 14,128 -14,128 -32,134 Z", "#F7F1E6", stroke(LINE, 4.5))
    s += path("M -24,140 L 0,236 L 24,140", "none", stroke("#E3D8C6", 2.6))
    s += both("M -32,134 C -48,170 -66,210 -78,250 L -44,268 L -2,266 C -10,214 -20,170 -32,134 Z", sh, stroke(LINE, 4.5))
    for y in (300, 356):
        s += f'<circle cx="-40" cy="{y}" r="6" fill="{dk}"/><circle cx="40" cy="{y}" r="6" fill="{dk}"/>'
    s += both("M -150,188 L -104,170 L -98,186 L -144,206 Z", sh, stroke(LINE, 4))
    if not crossed:
        s += path("M -152,440 L 152,440 L 152,464 L -152,464 Z", sh, stroke(LINE, 4.5))
        s += f'<rect x="44" y="436" width="26" height="32" rx="3" fill="none" {stroke(dk, 3.5)}/>'
    return s


BUST_SLEEVES = {"casual": "#C8B8F2", "feminine": None, "street": "#4C4D5C", "minimal": "#DCC6A2"}


def build_bust():
    for name, fn in (("casual", bust_casual), ("feminine", bust_feminine), ("street", bust_street), ("minimal", bust_minimal)):
        bust_part(f"bust_{name}", fn(False))
        bust_part(f"bust_{name}_crossed", fn(True))


# ================================================================ FX + PROPS
def fx_part(pid, size, body):
    part(pid, size, size, size / 2, size / 2, body, group="fx", wobble=1.2)


HEART = "M 0,26 C -30,4 -34,-20 -18,-28 C -8,-33 0,-26 0,-16 C 0,-26 8,-33 18,-28 C 34,-20 30,4 0,26 Z"


def build_fx():
    fx_part("fx_heart", 80, path(HEART, "#FF5C7C", stroke(LINE, 4.5)) +
            '<ellipse cx="-12" cy="-16" rx="6" ry="4" fill="#FFFFFF" opacity="0.8" transform="rotate(-30 -12 -16)"/>')
    crack = (path("M 0,26 C -30,4 -34,-20 -18,-28 C -8,-33 0,-26 0,-16 L -6,-4 L 4,6 L -2,24 Z", "#FF5C7C", stroke(LINE, 4.5),
                  'transform="translate(-6,4) rotate(-10)"')
             + path("M 0,-16 C 0,-26 8,-33 18,-28 C 34,-20 30,4 0,26 L 6,8 L -4,-2 Z", "#FF5C7C", stroke(LINE, 4.5),
                    'transform="translate(6,4) rotate(10)"'))
    fx_part("fx_heart_crack", 90, crack)
    star = "M 0,-30 C 3,-8 8,-3 30,0 C 8,3 3,8 0,30 C -3,8 -8,3 -30,0 C -8,-3 -3,-8 0,-30 Z"
    fx_part("fx_sparkle", 70, path(star, "#FFD45A", stroke("#C99A1E", 3)))
    drop = "M 0,-24 C 10,-8 16,2 16,10 C 16,20 8,26 0,26 C -8,26 -16,20 -16,10 C -16,2 -10,-8 0,-24 Z"
    fx_part("fx_sweat", 60, path(drop, "#8FD3FF", stroke("#3E8FC7", 3.5)) + '<ellipse cx="-5" cy="10" rx="3.5" ry="5" fill="#FFFFFF" opacity="0.9"/>')
    fx_part("fx_tear", 40, path("M 0,-14 C 6,-4 9,2 9,7 C 9,13 5,16 0,16 C -5,16 -9,13 -9,7 C -9,2 -6,-4 0,-14 Z", "#9EDBFF", stroke("#3E8FC7", 2.5)))
    anger = ""
    for a in (0, 90, 180, 270):
        anger += path("M 6,-22 C 6,-10 10,-6 22,-6", "none", stroke("#E5483B", 7), f'transform="rotate({a})"')
    fx_part("fx_anger", 70, anger)
    fx_part("fx_bang", 90, f'<text x="0" y="28" font-family="Jua" font-size="84" text-anchor="middle" fill="#FF5A4E" stroke="{LINE}" stroke-width="4" paint-order="stroke">!</text>')
    fx_part("fx_zzz", 90, f'<text x="0" y="22" font-family="Jua" font-size="54" text-anchor="middle" fill="#8EA2D8" stroke="#FFFFFF" stroke-width="5" paint-order="stroke">Z</text>')


def prop_part(pid, w, h, px, py, body):
    part(pid, w, h, px, py, body, group="prop", wobble=1.6)


def build_props():
    prop_part("prop_phone", 60, 90, 30, 45,
              f'<rect x="-17" y="-32" width="34" height="62" rx="8" fill="#3A3A44" {stroke()}/>'
              '<rect x="-12" y="-25" width="24" height="44" rx="4" fill="#9FD8FF"/>')
    prop_part("prop_phone_text", 70, 100, 35, 50,
              f'<rect x="-20" y="-36" width="40" height="70" rx="9" fill="#3A3A44" {stroke()}/>'
              '<rect x="-14" y="-28" width="28" height="50" rx="4" fill="#FFF4C7"/>'
              '<rect x="-10" y="-22" width="16" height="7" rx="3.5" fill="#FFE04D"/><rect x="-4" y="-10" width="14" height="7" rx="3.5" fill="#FFFFFF"/>'
              '<rect x="-10" y="2" width="12" height="7" rx="3.5" fill="#FFE04D"/>')
    prop_part("prop_book", 130, 90, 65, 45,
              path("M -56,-30 C -30,-38 -10,-34 0,-26 C 10,-34 30,-38 56,-30 L 56,30 C 30,22 10,26 0,34 C -10,26 -30,22 -56,30 Z", "#FFFFFF", stroke())
              + path("M 0,-26 L 0,34", "none", stroke())
              + path("M -46,-18 L -12,-16 M -46,-6 L -12,-4 M -46,6 L -16,8 M 12,-16 L 46,-18 M 12,-4 L 46,-6 M 14,8 L 40,6", "none", stroke("#B7C1D9", 3)))
    prop_part("prop_box", 160, 110, 80, 55,
              f'<rect x="-70" y="-44" width="140" height="88" rx="6" fill="#D9A877" {stroke()}/>'
              + path("M -70,-10 L 70,-10", "none", stroke("#B48352", 4)) + f'<rect x="-14" y="-44" width="28" height="34" fill="#F2D7B0" {stroke(LINE, 4)}/>')
    for pid, col, sh in (("prop_bag_a", "#FF9FB2", "#E77F95"), ("prop_bag_b", "#9CCBFF", "#78A9E2")):
        prop_part(pid, 100, 120, 50, 8,
                  path("M -16,0 C -16,-6 16,-6 16,0 L 16,26 M -16,0 L -16,26", "none", stroke())
                  + f'<rect x="-36" y="24" width="72" height="66" rx="8" fill="{col}" {stroke()}/>'
                  + path("M -28,32 L 28,32", "none", stroke(sh, 4))
                  + f'<circle cx="0" cy="58" r="10" fill="#FFFFFF" opacity="0.7"/>')
    prop_part("prop_glass", 70, 100, 30, 40,
              f'<rect x="-20" y="-30" width="40" height="64" rx="7" fill="#FFC94A" {stroke()}/>'
              + path("M -20,-22 C -24,-40 24,-40 20,-22 Z", "#FFFFFF", stroke(LINE, 4.5))
              + path("M 20,-14 C 38,-14 38,18 20,18", "none", stroke(LINE, 6))
              + '<circle cx="-6" cy="4" r="3" fill="#FFF3C4"/><circle cx="4" cy="16" r="2.4" fill="#FFF3C4"/>')
    prop_part("prop_pocket", 60, 70, 30, 20,
              path("M -20,-14 L 20,-14 L 16,26 C 8,34 -8,34 -16,26 Z", "#FFFFFF", stroke(LINE, 4.5))
              + path("M -12,14 L -6,10 M 6,18 L 12,14", "none", stroke("#B9B2AE", 3)))
    prop_part("prop_scissors", 120, 120, 60, 60,
              path("M -6,0 L 52,-18", "none", stroke("#9AA3AD", 9)) + path("M -6,0 L 52,18", "none", stroke("#B7BFC8", 9))
              + f'<circle cx="-24" cy="-12" r="13" fill="none" {stroke("#E5483B", 7)}/><circle cx="-24" cy="12" r="13" fill="none" {stroke("#E5483B", 7)}/>'
              + f'<circle cx="-4" cy="0" r="4" fill="{LINE}"/>')
    # furniture (pivot = floor contact, bottom center)
    prop_part("prop_table_cafe", 260, 220, 130, 210,
              f'<rect x="-8" y="-150" width="16" height="146" fill="#7A5A44" {stroke()}/>'
              + f'<ellipse cx="0" cy="-6" rx="42" ry="8" fill="#7A5A44" {stroke()}/>'
              + f'<ellipse cx="0" cy="-152" rx="96" ry="16" fill="#C69A72" {stroke()}/>'
              + f'<rect x="-52" y="-196" width="30" height="40" rx="6" fill="#FFFFFF" {stroke(LINE, 4.5)}/>'
              + path("M -22,-186 C -10,-186 -10,-168 -22,-168", "none", stroke(LINE, 4.5))
              + f'<rect x="24" y="-206" width="26" height="50" rx="4" fill="#E9D2B8" {stroke(LINE, 4.5)}/>'
              + f'<rect x="24" y="-206" width="26" height="12" rx="4" fill="#5C3B2E" {stroke(LINE, 4.5)}/>'
              + path("M 40,-206 L 46,-226", "none", stroke("#FF8FA8", 4)))
    prop_part("prop_table_grill", 300, 240, 150, 230,
              f'<rect x="-120" y="-128" width="240" height="124" rx="10" fill="#9A6B4A" {stroke()}/>'
              + path("M -120,-100 L 120,-100", "none", stroke("#7C5236", 4))
              + f'<ellipse cx="0" cy="-138" rx="70" ry="18" fill="#5A5A64" {stroke()}/>'
              + f'<ellipse cx="0" cy="-142" rx="56" ry="12" fill="#2E2E36"/>'
              + path("M -40,-146 L 40,-140 M -44,-138 L 36,-132", "none", stroke("#8C8C96", 3))
              + f'<rect x="-26" y="-152" width="22" height="9" rx="4" fill="#F28B7A" {stroke(LINE, 3)}/><rect x="6" y="-150" width="22" height="9" rx="4" fill="#E8735F" {stroke(LINE, 3)}/>'
              + f'<rect x="78" y="-196" width="18" height="58" rx="5" fill="#4CB86A" {stroke(LINE, 4.5)}/><rect x="82" y="-212" width="10" height="18" rx="3" fill="#4CB86A" {stroke(LINE, 4)}/>'
              + f'<rect x="80" y="-176" width="14" height="14" fill="#FFFFFF" opacity="0.85"/>'
              + f'<rect x="-104" y="-160" width="16" height="22" rx="3" fill="#FFFFFF" fill-opacity="0.7" {stroke(LINE, 4)}/>'
              + f'<rect x="-80" y="-160" width="16" height="22" rx="3" fill="#FFFFFF" fill-opacity="0.7" {stroke(LINE, 4)}/>')


# ================================================================ BACKGROUNDS
# 1200×640, floor line at y = 540 (ground 0.844). Softer, lighter lines than the characters so they pop.
BW, BH, BG_GROUND = 1200, 640, 540
BL = "#8C716A"


def bst(w=3.5, c=BL):
    return stroke(c, w)


def rect(x, y, w, h, fill, rx=0, st=None, extra=""):
    st = st if st is not None else bst()
    return f'<rect x="{x}" y="{y}" width="{w}" height="{h}" rx="{rx}" fill="{fill}" {st} {extra}/>'


def text(x, y, t, size, fill, font="Jua", anchor="middle", weight="400", extra=""):
    return (f'<text x="{x}" y="{y}" font-family="{font}" font-size="{size}" font-weight="{weight}" text-anchor="{anchor}" '
            f'fill="{fill}" {extra}>{t}</text>')


def bg_part(pid, body, ground=BG_GROUND):
    part(pid, BW, BH, 0, 0, body, group="bg", wobble=0)
    PARTS[-1]["ground"] = ground / BH


def floor_planks(y0, color, line):
    s = rect(0, y0, BW, BH - y0, color, st='stroke="none"')
    for i in range(0, BW + 1, 150):
        s += path(f"M {i},{y0} L {i - 60},{BH}", "none", stroke(line, 2.5))
    s += path(f"M 0,{y0} L {BW},{y0}", "none", stroke(line, 4))
    return s


def bg_default():
    """동네 골목: 빌라 벽, 전봇대와 전선, 편의점 간판, 화분, 오후 하늘."""
    s = '<defs><linearGradient id="skyD" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#BFE3FF"/><stop offset="1" stop-color="#FFF1E2"/></linearGradient></defs>'
    s += rect(0, 0, BW, BH, "url(#skyD)", st='stroke="none"')
    for (cx, cy, r) in [(180, 90, 34), (226, 82, 44), (280, 96, 32), (880, 70, 30), (920, 60, 40), (968, 74, 28)]:
        s += f'<circle cx="{cx}" cy="{cy}" r="{r}" fill="#FFFFFF" opacity="0.9"/>'
    # left: brick villa
    s += rect(-10, 150, 420, 400, "#E9B9A0")
    for row in range(160, 540, 28):
        off = 0 if (row // 28) % 2 == 0 else 30
        for x in range(-10 + off, 410, 60):
            s += rect(x, row, 56, 24, "#E3AC91", rx=3, st='stroke="#D49A80" stroke-width="2"')
    for (x, y) in [(40, 200), (230, 200), (40, 340), (230, 340)]:
        s += rect(x, y, 130, 96, "#CFE9FF", rx=4, st=bst(4))
        s += path(f"M {x+65},{y} L {x+65},{y+96} M {x},{y+48} L {x+130},{y+48}", "none", bst(3))
        s += rect(x - 6, y + 96, 142, 10, "#F6E6DA", rx=3)
    # 빌라 name plate
    s += rect(130, 160, 150, 34, "#FFFFFF", rx=6) + text(205, 186, "행복빌라", 24, "#7E6560")
    # right: convenience store
    s += rect(760, 200, 460, 350, "#F7F4EF")
    s += rect(760, 200, 460, 70, "#6CC3A8") + text(990, 248, "24시 편의점", 40, "#FFFFFF")
    s += rect(800, 300, 380, 200, "#D6F0FF", rx=6, st=bst(4))
    for x in range(840, 1180, 76):
        s += rect(x, 330, 56, 150, "#FFFFFF", rx=4, st='stroke="#C9DCE8" stroke-width="2"')
        for y in range(345, 470, 30):
            s += rect(x + 8, y, 40, 18, ["#FFB7C5", "#FFE08A", "#B5E3B0", "#C9C2FF"][(x // 76 + y // 30) % 4], rx=3, st='stroke="none"')
    s += path("M 800,400 L 1180,400", "none", bst(3))
    s += rect(1000, 470, 120, 30, "#6CC3A8", rx=6) + text(1060, 492, "1+1 행사", 20, "#FFFFFF")
    # utility pole + wires
    s += rect(560, 40, 22, 500, "#B9AFA6", rx=4)
    s += rect(530, 90, 82, 12, "#A39990", rx=3)
    s += path("M 0,70 Q 300,130 571,96 Q 860,70 1200,130", "none", stroke("#6E5E58", 3))
    s += path("M 0,110 Q 290,160 571,100 Q 880,110 1200,170", "none", stroke("#6E5E58", 2.5))
    s += rect(540, 260, 62, 90, "#FFF8E7", rx=4) + text(571, 300, "전단지", 16, "#B07A6A") + path("M 552,316 L 590,316 M 552,330 L 584,330", "none", bst(2))
    # pots
    for (x, c) in [(440, "#7CC48C"), (690, "#8FD19A")]:
        s += path(f"M {x-30},{BG_GROUND} L {x-36},{BG_GROUND-50} L {x+36},{BG_GROUND-50} L {x+30},{BG_GROUND} Z", "#E0A07E", bst(3.5))
        s += f'<ellipse cx="{x}" cy="{BG_GROUND-62}" rx="44" ry="30" fill="{c}" {bst(3.5)}/>'
    # asphalt + curb
    s += rect(0, BG_GROUND, BW, BH - BG_GROUND, "#C9C2BC", st='stroke="none"')
    s += rect(0, BG_GROUND, BW, 14, "#DDD6CF", st='stroke="none"')
    s += path(f"M 0,{BG_GROUND} L {BW},{BG_GROUND}", "none", bst(4))
    for x in range(40, BW, 180):
        s += rect(x, BG_GROUND + 60, 90, 10, "#F2EEE9", rx=5, st='stroke="none"')
    return s


def bg_cafe():
    s = rect(0, 0, BW, BH, "#F3E3CF", st='stroke="none"')
    # wainscoting
    s += rect(0, 330, BW, 210, "#E2C6A5", st='stroke="none"')
    for x in range(0, BW, 60):
        s += path(f"M {x},336 L {x},540", "none", stroke("#D4B38E", 3))
    s += path("M 0,330 L 1200,330", "none", bst(4))
    # big window with plants, left
    s += rect(40, 60, 330, 240, "#DDF1FF", rx=14, st=bst(5))
    s += path("M 205,60 L 205,300 M 40,180 L 370,180", "none", bst(4))
    s += f'<circle cx="300" cy="110" r="26" fill="#FFFFFF" opacity="0.9"/><circle cx="330" cy="104" r="20" fill="#FFFFFF" opacity="0.9"/>'
    for (x, h) in [(80, 70), (130, 50), (300, 64)]:
        s += path(f"M {x-22},300 L {x-18},{300-36} L {x+18},{300-36} L {x+22},300 Z", "#F2B48C", bst(3))
        s += f'<ellipse cx="{x}" cy="{300-36-h/2}" rx="28" ry="{h/2}" fill="#7DC58A" {bst(3)}/>'
    # menu board (center back)
    s += rect(470, 50, 300, 210, "#4E5B52", rx=12, st=stroke("#6B4E3E", 8))
    s += text(620, 98, "MENU", 30, "#FFE9B0")
    items = [("아메리카노", "4,500"), ("카페라떼", "5,000"), ("딸기라떼", "6,000"), ("크로플", "5,500")]
    for i, (n, pr) in enumerate(items):
        y = 140 + i * 32
        s += text(500, y, n, 22, "#FFFFFF", font="Pretendard", anchor="start", weight="600")
        s += text(740, y, pr, 22, "#FFE9B0", font="Pretendard", anchor="end", weight="600")
    # pendant lamps
    for x in (430, 820):
        s += path(f"M {x},0 L {x},70", "none", stroke("#6B4E3E", 3))
        s += path(f"M {x-34},104 Q {x},52 {x+34},104 Z", "#F5C34B", bst(3.5))
        s += f'<ellipse cx="{x}" cy="108" rx="20" ry="8" fill="#FFF3C2"/>'
    # counter with espresso machine, right
    s += rect(860, 250, 340, 290, "#B88A63", rx=4)
    s += rect(850, 240, 360, 22, "#D7AE86", rx=6)
    s += rect(930, 160, 130, 82, "#C9CED6", rx=10, st=bst(4)) + rect(950, 176, 90, 24, "#8E96A3", rx=6)
    s += rect(965, 214, 14, 26, "#5D6470") + rect(1011, 214, 14, 26, "#5D6470")
    s += rect(1090, 190, 36, 52, "#FFFFFF", rx=4) + rect(1136, 200, 36, 42, "#FFFFFF", rx=4)
    s += path("M 880,320 L 1190,320 M 880,420 L 1190,420", "none", stroke("#A07752", 3))
    # shelf with cups
    s += rect(860, 90, 300, 14, "#A07752", rx=4)
    for i, c in enumerate(["#FFB7C5", "#B5E3B0", "#FFE08A", "#C9C2FF", "#FFFFFF"]):
        s += rect(880 + i * 54, 58, 34, 32, c, rx=6)
    s += floor_planks(BG_GROUND, "#C99D74", "#B08460")
    return s


def bg_restaurant():
    """고깃집: 메뉴판, 은색 연통 후드, 타일 벽, 따뜻한 조명."""
    s = rect(0, 0, BW, BH, "#F6E0C8", st='stroke="none"')
    # tile wall lower
    s += rect(0, 300, BW, 240, "#FFF6EA", st='stroke="none"')
    for x in range(0, BW, 40):
        s += path(f"M {x},300 L {x},540", "none", stroke("#EAD9C4", 2))
    for y in range(300, 540, 40):
        s += path(f"M 0,{y} L {BW},{y}", "none", stroke("#EAD9C4", 2))
    s += rect(0, 290, BW, 16, "#B5653F", st='stroke="none"')
    # exhaust hoods (iconic)
    for x in (300, 900):
        s += rect(x - 14, 0, 28, 230, "#C9CFD8", st=bst(3))
        for y in range(20, 230, 26):
            s += path(f"M {x-14},{y} L {x+14},{y}", "none", stroke("#AAB2BE", 2))
        s += path(f"M {x-70},300 L {x-24},230 L {x+24},230 L {x+70},300 Z", "#D7DCE3", bst(3.5))
    # menu board strip (wood) across the top
    s += rect(60, 40, 1080, 150, "#9C5B37", rx=10, st=stroke("#7A4529", 6))
    menu = [("삼겹살", "15,000"), ("목살", "16,000"), ("된장찌개", "7,000"), ("냉면", "8,000"), ("소주·맥주", "5,000")]
    for i, (n, pr) in enumerate(menu):
        x = 120 + i * 210
        s += rect(x - 20, 60, 190, 112, "#FFF3DD", rx=8, st=stroke("#7A4529", 3))
        s += text(x + 75, 112, n, 30, "#7A3B22")
        s += text(x + 75, 152, pr, 22, "#B5653F", font="Pretendard", weight="700")
    # poster + lanterns
    s += rect(560, 210, 110, 76, "#FFFFFF", rx=6) + text(615, 244, "오늘도", 20, "#4CB86A") + text(615, 272, "한 잔!", 24, "#E5483B")
    for x in (120, 1080):
        s += f'<ellipse cx="{x}" cy="240" rx="28" ry="36" fill="#F7735E" {bst(3.5)}/>' + path(f"M {x-28},240 L {x+28},240", "none", stroke("#D9553F", 3))
        s += text(x, 252, "福", 22, "#FFE7A0")
    s += floor_planks(BG_GROUND, "#B98C6A", "#9E7253")
    return s


def bg_movie():
    """영화관 로비: 네온 간판, 포스터, 팝콘 기계, 매표소."""
    s = '<defs><linearGradient id="mv" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#3D2F5C"/><stop offset="1" stop-color="#5D4A86"/></linearGradient></defs>'
    s += rect(0, 0, BW, BH, "url(#mv)", st='stroke="none"')
    s += text(600, 96, "CINEMA", 74, "#FF8FC8", extra='stroke="#FFD8EC" stroke-width="2" letter-spacing="8"')
    s += text(600, 130, "3관 · 19:40", 26, "#FFE38A", font="Pretendard", weight="700")
    # posters (generic, no real titles)
    posters = [(30, "#FF9F7A", "로맨스", "#FFE0D4"), (180, "#7AC4FF", "액션", "#D8EEFF"), (880, "#B79CFF", "공포", "#EDE3FF"), (1040, "#8FE0B0", "코미디", "#E3FFF0")]
    for (x, c, t, c2) in posters:
        s += rect(x, 170, 120, 170, "#2A2140", rx=6, st=stroke("#F5C34B", 6))
        s += rect(x + 10, 180, 100, 150, c, rx=4, st='stroke="none"')
        s += f'<circle cx="{x+60}" cy="240" r="30" fill="{c2}"/>'
        s += text(x + 60, 316, t, 24, "#2A2140")
    # ticket counter
    s += rect(430, 300, 340, 240, "#2F2548", rx=8, st=stroke("#8C7AC0", 4))
    s += rect(450, 240, 300, 50, "#FFE38A", rx=10) + text(600, 275, "매표소 · 매점", 28, "#3D2F5C")
    s += rect(470, 330, 120, 70, "#463A6A", rx=6) + text(530, 372, "팝콘", 24, "#FFE38A")
    s += rect(610, 330, 120, 70, "#463A6A", rx=6) + text(670, 372, "콜라", 24, "#8FD8FF")
    # popcorn machine
    s += rect(330, 300, 80, 120, "#FFFFFF", rx=8, st=stroke("#E5483B", 6))
    for (cx, cy) in [(352, 380), (372, 370), (392, 382), (362, 396), (384, 398), (350, 402)]:
        s += f'<circle cx="{cx}" cy="{cy}" r="9" fill="#FFF1B8"/>'
    s += rect(320, 286, 100, 20, "#E5483B", rx=6)
    # carpet floor
    s += rect(0, BG_GROUND, BW, BH - BG_GROUND, "#7A2F4A", st='stroke="none"')
    for x in range(-40, BW, 80):
        s += path(f"M {x},{BG_GROUND+30} l 20,-14 l 20,14 l 20,-14 l 20,14", "none", stroke("#9A4566", 3))
    s += path(f"M 0,{BG_GROUND} L {BW},{BG_GROUND}", "none", stroke("#B98AD0", 4))
    # rope barriers
    for x in (130, 1070):
        s += rect(x - 6, BG_GROUND - 90, 12, 90, "#F5C34B", rx=4) + f'<circle cx="{x}" cy="{BG_GROUND-94}" r="10" fill="#F5C34B"/>'
    return s


def bg_hangang():
    """한강공원 밤: 다리 조명, 강물 반사, 도시 불빛, 남산의 탑, 돗자리와 라면."""
    s = ('<defs><linearGradient id="hg" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#2E3A72"/>'
         '<stop offset="0.6" stop-color="#6A63A8"/><stop offset="1" stop-color="#F2A6A0"/></linearGradient>'
         '<linearGradient id="rv" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#4C5A9A"/><stop offset="1" stop-color="#2E3A72"/></linearGradient></defs>')
    s += rect(0, 0, BW, 380, "url(#hg)", st='stroke="none"')
    for (x, y, r) in [(80, 60, 2.5), (200, 30, 2), (330, 80, 2.2), (520, 40, 2), (700, 70, 2.5), (860, 30, 2), (1000, 90, 2.2), (1130, 50, 2.5), (620, 110, 1.8)]:
        s += f'<circle cx="{x}" cy="{y}" r="{r}" fill="#FFFFFF" opacity="0.9"/>'
    s += '<circle cx="1050" cy="110" r="38" fill="#FFF3C8"/><circle cx="1066" cy="100" r="34" fill="#4A4F8E" opacity="0.35"/>'
    # hill + tower
    s += path("M 760,330 Q 900,220 1060,330 Z", "#3B3F78", 'stroke="none"')
    s += rect(902, 160, 8, 100, "#2A2D5E", st='stroke="none"') + path("M 892,230 L 920,230 L 914,260 L 898,260 Z", "#2A2D5E", 'stroke="none"')
    s += f'<ellipse cx="906" cy="200" rx="16" ry="8" fill="#2A2D5E"/><circle cx="906" cy="158" r="4" fill="#FF8FB0"/>'
    # skyline with lit windows
    import random
    rnd = random.Random(7)
    x = 0
    while x < BW:
        w = rnd.choice([50, 70, 90, 60])
        h = rnd.choice([80, 120, 150, 100, 170])
        s += rect(x, 330 - h, w, h, "#33386E", st='stroke="none"')
        for wy in range(330 - h + 12, 322, 18):
            for wx in range(x + 8, x + w - 8, 14):
                if rnd.random() < 0.45:
                    s += rect(wx, wy, 7, 9, "#FFE08A", st='stroke="none"', extra='opacity="0.85"')
        x += w + rnd.choice([0, 6, 12])
    # river
    s += rect(0, 330, BW, 140, "url(#rv)", st='stroke="none"')
    # bridge
    s += rect(0, 300, BW, 16, "#8A8FC0", st='stroke="none"')
    for x in range(60, BW, 160):
        s += rect(x - 8, 316, 16, 50, "#7479AE", st='stroke="none"')
        s += path(f"M {x-80},316 Q {x},250 {x+80},316", "none", stroke("#A9AEDB", 4))
    for x in range(20, BW, 40):
        s += f'<circle cx="{x}" cy="298" r="3.5" fill="#FFE9A8"/>'
    # reflections
    for x in range(40, BW, 80):
        s += rect(x, 360 + (x % 3) * 22, 36, 4, "#FFE08A", rx=2, st='stroke="none"', extra='opacity="0.55"')
    # grass bank
    s += path(f"M 0,470 Q 600,440 1200,470 L 1200,{BH} L 0,{BH} Z", "#5E8C5A", 'stroke="none"')
    s += rect(0, BG_GROUND, BW, BH - BG_GROUND, "#6FA06A", st='stroke="none"')
    s += path(f"M 0,{BG_GROUND} L {BW},{BG_GROUND}", "none", stroke("#4E7A4B", 4))
    # picnic mat + ramen + chicken box (left corner)
    s += path(f"M 40,{BG_GROUND+10} L 300,{BG_GROUND+10} L 330,{BG_GROUND+80} L 10,{BG_GROUND+80} Z", "#7FB6E8", bst(3))
    for i in range(1, 6):
        s += path(f"M {40+i*45},{BG_GROUND+10} L {10+i*53},{BG_GROUND+80}", "none", stroke("#FFFFFF", 4))
    s += rect(90, BG_GROUND - 6, 44, 34, "#FFFFFF", rx=6, st=bst(3)) + rect(90, BG_GROUND - 6, 44, 10, "#E5483B", rx=4, st='stroke="none"')
    s += path(f"M 104,{BG_GROUND-10} q 4,-16 0,-26 M 118,{BG_GROUND-10} q 4,-16 0,-26", "none", stroke("#FFFFFF", 3), 'opacity="0.8"')
    s += rect(170, BG_GROUND, 90, 40, "#F5C34B", rx=6, st=bst(3)) + text(215, BG_GROUND + 28, "치킨", 22, "#7A3B22")
    # lamp post right
    s += rect(1100, 330, 12, 210, "#3C416F", rx=4) + f'<circle cx="1106" cy="326" r="18" fill="#FFF3C2"/>'
    s += f'<circle cx="1106" cy="326" r="40" fill="#FFF3C2" opacity="0.25"/>'
    return s


def build_backgrounds():
    bg_part("bg_default", bg_default())
    bg_part("bg_cafe", bg_cafe())
    bg_part("bg_restaurant", bg_restaurant())
    bg_part("bg_movie", bg_movie())
    bg_part("bg_hangang", bg_hangang())


# ================================================================ build list
def build_her_head():
    head_part("her_face", face_base(neck=False))
    eyes_set("her", her_eye_open, her_brows)
    mouths("her")
    mouths("her", lip="#E23D58")
    blush_part("blush")
    for st in ("long_straight", "long_wave", "bob", "ponytail", "short_cut"):
        head_part(f"her_hair_{st}_front", her_hair_front(st), tint=True)
        head_part(f"her_hair_{st}_back", her_hair_back(st), tint=True)
    head_part("her_hair_highlight", her_hair_highlight(None))
    head_part("her_scrunchie", scrunchie())
    head_part("acc_earring", acc_earring())
    head_part("acc_earring_big", acc_earring(True))
    head_part("acc_glasses", acc_glasses())
    head_part("acc_hairpin", acc_hairpin())


def build_hero_head():
    head_part("hero_head", hero_head())
    hero_eyes()
    hero_mouths()
    for st in ("basic", "dandy", "twoblock", "perm", "disaster"):
        head_part(f"hero_hair_{st}", hero_hair(st))
    head_part("hero_cap", cap_front())
    head_part("hero_cap_brim", cap_brim())


# ================================================================ output
def rasterize(p, out_png, scale=1.0):
    with tempfile.NamedTemporaryFile("w", suffix=".svg", delete=False) as f:
        f.write(svg_doc(p, scale))
        tmp = f.name
    subprocess.run(["rsvg-convert", tmp, "-o", out_png], check=True)
    os.unlink(tmp)


def main():
    preview = "--preview" in sys.argv
    only = [a for a in sys.argv[1:] if not a.startswith("--")]
    for fn in BUILDERS:
        fn()
    os.makedirs(SRC_DIR, exist_ok=True)
    os.makedirs(OUT_DIR, exist_ok=True)
    manifest = {"schema": 1, "ppu": PPU, "sprites": {}}
    for p in PARTS:
        if only and not any(p["id"].startswith(o) for o in only):
            continue
        with open(os.path.join(SRC_DIR, p["id"] + ".svg"), "w") as f:
            f.write(svg_doc(p))
        rasterize(p, os.path.join(OUT_DIR, p["id"] + ".png"), p.get("scale", 1.0))
        manifest["sprites"][p["id"]] = {
            "w": p["w"], "h": p["h"], "px": p["px"], "py": p["py"],
            "tint": p["tint"], "group": p["group"],
        }
        if "ground" in p:
            manifest["sprites"][p["id"]]["ground"] = round(p["ground"], 4)
    manifest["sleeves"] = dict(BUST_SLEEVES)  # None → null = bare arms
    manifest["hairColors"] = HAIR_COLORS
    manifest["palette"] = {"line": LINE, "skin": SKIN, "lineWidth": SW}
    if not only:
        with open(MANIFEST, "w") as f:
            json.dump(manifest, f, ensure_ascii=False, indent=1, sort_keys=True)
    print(f"{len(manifest['sprites'])} sprites -> {OUT_DIR}")


BUILDERS = [build_her_head, build_hero_head, build_bust, build_fx, build_props, build_backgrounds]

if __name__ == "__main__":
    main()
