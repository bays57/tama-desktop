"""Paint れお, the red counterpart of 「星雲の子」, over the art of the blue one.

usage: python3 art/build_reo.py
Reads Star.png and writes Reo.png, ReoJoy.png, ReoRest.png and ReoThink.png beside this file.
The outline stays that of Star.png, so れお fits the same rig (Tama.mesh). Needs numpy and Pillow.
"""
import os

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

ART = os.path.dirname(os.path.abspath(__file__))
SIZE = 1254
# The other expressions are saved as this part of the picture only. Familiar.FaceArea has to match.
FACE = (120, 440, 640, 730)
rad = np.radians


def ease(u):
    u = np.clip(u, 0, 1)
    return u * u * (3 - 2 * u)


# ---------------------------------------------------------------- colour

def to_lab(rgb):
    c = rgb / 255.0
    c = np.where(c <= .04045, c / 12.92, ((c + .055) / 1.055) ** 2.4)
    l = np.cbrt(.4122214708 * c[..., 0] + .5363325363 * c[..., 1] + .0514459929 * c[..., 2])
    m = np.cbrt(.2119034982 * c[..., 0] + .6806995451 * c[..., 1] + .1073969566 * c[..., 2])
    s = np.cbrt(.0883024619 * c[..., 0] + .2817188376 * c[..., 1] + .6299787005 * c[..., 2])
    return np.stack((.2104542553 * l + .7936177850 * m - .0040720468 * s,
                     1.9779984951 * l - 2.4285922050 * m + .4505937099 * s,
                     .0259040371 * l + .7827717662 * m - .8086757660 * s), -1)


def linear(L, a, b):
    l = (L + .3963377774 * a + .2158037573 * b) ** 3
    m = (L - .1055613458 * a - .0638541728 * b) ** 3
    s = (L - .0894841775 * a - 1.2914855480 * b) ** 3
    return np.stack((4.0767416621 * l - 3.3077115913 * m + .2309699292 * s,
                     -1.2684380046 * l + 2.6097574011 * m - .3413193965 * s,
                     -.0041960863 * l - .7034186147 * m + 1.7076147010 * s), -1)


def to_rgb(lab):
    """Back to sRGB. A colour that does not fit gives up chroma, not hue or lightness."""
    L, a, b = lab[..., 0], lab[..., 1], lab[..., 2]
    low, high = np.zeros_like(L), np.ones_like(L)
    for i in range(8):
        k = high if i == 0 else (low + high) / 2
        c = linear(L, a * k, b * k)
        fits = ((c >= -1e-4) & (c <= 1.0001)).all(-1)
        low, high = np.where(fits, k, low), np.where(fits, high, k)
    c = np.clip(linear(L, a * low, b * low), 0, 1)
    return 255 * np.where(c <= .0031308, c * 12.92, 1.055 * np.power(c, 1 / 2.4) - .055)


def lch(L, C, h):
    return np.stack((L, C * np.cos(rad(h)), C * np.sin(rad(h))), -1)


def hexrgb(text):
    return np.array([int(text[i:i + 2], 16) for i in (1, 3, 5)], np.float32)


def ramp(value, stops):
    """Colours along a gradient given as (position, '#rrggbb') pairs."""
    at = [s[0] for s in stops]
    rgb = np.array([hexrgb(s[1]) for s in stops])
    return np.stack([np.interp(value, at, rgb[:, i]) for i in range(3)], -1)


# ---------------------------------------------------------------- shapes

def curve(points, n=16, closed=False):
    p = np.array(points, float)
    last = len(p) if closed else len(p) - 1
    if not closed:
        p = np.vstack((2 * p[0] - p[1], p, 2 * p[-1] - p[-2]))
    out = []
    for i in range(last):
        a, b, c, d = (p[(i + k - 1) % len(p)] for k in range(4)) if closed else p[i:i + 4]
        for k in range(n):
            t = k / n
            out.append(.5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t ** 3))
    if not closed:
        out.append(p[-2])
    return np.array(out)


def fill(polygon, blur=0, zoom=4):
    """Coverage of an outline, painted at four times the size."""
    p = np.array(polygon)
    pad = 4 + 3 * blur
    x0, y0 = np.floor(np.maximum(0, p.min(0) - pad)).astype(int)
    x1, y1 = np.ceil(np.minimum(SIZE, p.max(0) + pad)).astype(int)
    big = Image.new("L", ((x1 - x0) * zoom, (y1 - y0) * zoom), 0)
    ImageDraw.Draw(big).polygon([((x - x0) * zoom, (y - y0) * zoom) for x, y in p], fill=255)
    small = big.resize((x1 - x0, y1 - y0), Image.BOX)
    if blur:
        small = small.filter(ImageFilter.GaussianBlur(blur))
    out = np.zeros((SIZE, SIZE), np.float32)
    out[y0:y1, x0:x1] = np.asarray(small, np.float32) / 255
    return out


def stroke(points, widths, blur=0):
    """A brush stroke. Widths are spread evenly along the curve and the ends are round."""
    c = curve(points)
    w = np.interp(np.linspace(0, 1, len(c)), np.linspace(0, 1, len(widths)), widths) / 2
    d = np.gradient(c, axis=0)
    d /= np.maximum(1e-6, np.hypot(d[:, 0], d[:, 1]))[:, None]
    n = np.stack((-d[:, 1], d[:, 0]), -1) * w[:, None]
    def cap(at, r, direction):
        a = np.arctan2(direction[1], direction[0]) + np.linspace(-np.pi / 2, np.pi / 2, 9)[1:-1]
        return at + r * np.stack((np.cos(a), np.sin(a)), -1)
    ring = np.vstack((c - n, cap(c[-1], w[-1], d[-1]), (c + n)[::-1], cap(c[0], w[0], -d[0])))
    return fill(ring, blur)


def paint(image, cover, colour):
    colour = np.asarray(colour, np.float32)
    ys, xs = np.nonzero(cover > 0)
    if not len(ys):
        return
    s = np.s_[ys.min():ys.max() + 1, xs.min():xs.max() + 1]
    k = cover[s][..., None]
    c = colour if colour.ndim == 1 else colour[s]
    image[s] = image[s] * (1 - k) + c * k


def soften(field, blur):
    return np.asarray(Image.fromarray((field * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(blur)), np.float32) / 255


def heal(image, hole):
    """Fill a hole smoothly from the coat around it."""
    ys, xs = np.nonzero(hole > .001)
    x0, x1, y0, y1 = max(0, xs.min() - 40), min(SIZE, xs.max() + 41), max(0, ys.min() - 40), min(SIZE, ys.max() + 41)
    part, w = image[y0:y1, x0:x1], (hole[y0:y1, x0:x1] <= .001).astype(np.float32)
    levels = [(part * w[..., None], w)]
    while min(levels[-1][1].shape) > 3 and (levels[-1][1] == 0).any():
        c, k = levels[-1]
        h, v = (k.shape[0] + 1) // 2, (k.shape[1] + 1) // 2
        c = np.pad(c, ((0, 2 * h - k.shape[0]), (0, 2 * v - k.shape[1]), (0, 0)), "edge").reshape(h, 2, v, 2, 3).sum((1, 3))
        k = np.pad(k, ((0, 2 * h - k.shape[0]), (0, 2 * v - k.shape[1])), "edge").reshape(h, 2, v, 2).sum((1, 3))
        levels.append((c / np.maximum(k, 1e-6)[..., None] * (k > 0)[..., None], (k > 0).astype(np.float32)))
    full = levels[-1][0]
    for c, k in levels[-2::-1]:
        up = np.stack([np.asarray(Image.fromarray(full[..., i].astype(np.float32)).resize((k.shape[1], k.shape[0]), Image.BICUBIC)) for i in range(3)], -1)
        full = c * k[..., None] + up * (1 - k[..., None])
    inside = w == 0
    for _ in range(160):
        q = np.pad(full, ((1, 1), (1, 1), (0, 0)), "edge")
        full[inside] = ((q[:-2, 1:-1] + q[2:, 1:-1] + q[1:-1, :-2] + q[1:-1, 2:]) / 4)[inside]
    k = hole[y0:y1, x0:x1][..., None]
    image[y0:y1, x0:x1] = part * (1 - k) + full * k


# ---------------------------------------------------------------- body

Y, X = np.mgrid[0:SIZE, 0:SIZE].astype(np.float32)

# Cream light, apricot, scarlet, crimson, maroon: (lightness in the blue art, L, C, h).
FIRE = np.array([(0, .05, .02, 20), (.25, .17, .08, 20), (.40, .27, .13, 22), (.55, .39, .175, 25), (.70, .49, .20, 26),
                 (.80, .575, .21, 28), (.87, .655, .195, 30), (.92, .755, .155, 35), (.96, .895, .075, 55), (1, .985, .02, 84)])
PAWS = ([(200, 838), (240, 828), (300, 840), (312, 872), (290, 905), (245, 922), (205, 900), (186, 868)],
        [(392, 870), (430, 846), (490, 850), (528, 880), (505, 925), (450, 966), (395, 955), (368, 910)],
        [(672, 925), (720, 905), (800, 890), (790, 925), (740, 975), (690, 978)])


def body(rgb):
    lab = to_lab(rgb)
    L, C = lab[..., 0], np.hypot(lab[..., 1], lab[..., 2])
    h = np.degrees(np.arctan2(lab[..., 2], lab[..., 1])) % 360
    fire = lch(*(np.interp(L, FIRE[:, 0], FIRE[:, i]) for i in (1, 2, 3)))
    pink = ease((C - .022) / .05) * ease((52 - np.abs((h + 180) % 360 - 180 - 15)) / 20)
    ivory = lch(L + .034 * pink, .014 + .3 * np.maximum(0, .965 - L) * (1 - pink) + .030 * pink, 64 - 24 * pink)
    # The face stays light. The fluff around it becomes a mane that runs into the body.
    u = ((X - 392) * np.cos(.13) + (Y - 612) * np.sin(.13)) / 372
    v = ((Y - 612) * np.cos(.13) - (X - 392) * np.sin(.13)) / 262
    mane = ease((np.hypot(u, v) - .60) / .50)
    paws = np.max([fill(curve(p, closed=True), 5) for p in PAWS], 0)
    red = mane * (1 - .95 * paws)
    out = ivory * (1 - red[..., None]) + fire * red[..., None]
    # Pads and the inside of the ears keep their own colour, only stronger.
    pads = paws * ease((C - .032) / .03) * pink
    out += (lch(L - .10, C * 1.75, np.full_like(L, 26)) - out) * pads[..., None]
    gold = soften(ease((h - 38) / 16) * ease((122 - h) / 14) * ease((C - .028) / .03), 2) * mane
    out += (lch(L, C * 1.55 + .012, 74 + (h - 74) * .45) - out) * gold[..., None]
    out = to_rgb(out)
    paint(out, ellipse(366, 597, 19, 15, 1.5), ramp(L, [(0, "#1A0708"), (.35, "#471618"), (.6, "#8E4A44"), (.8, "#E9C5B8"), (.95, "#FBF0E6")]))
    return out


# ---------------------------------------------------------------- face

INK, BROWN = hexrgb("#35100F"), hexrgb("#7C332A")
EYES = ((256.5, 565, 42.5, 39), (498.5, 598.5, 43.5, 41))          # centre and radii in the blue art
LIDS = ([(207, 534), (230, 532), (262, 541), (288, 556), (304, 573)],
        [(452, 602), (468, 585), (496, 573), (526, 569), (551, 574)])
CREST = (421, 437)


def ellipse(cx, cy, rx, ry, blur=0):
    t = np.linspace(0, 2 * np.pi, 90, endpoint=False)
    return fill(np.stack((cx + rx * np.cos(t), cy + ry * np.sin(t)), -1), blur)


def blank(art):
    """The coat without its moon, eyes and mouth, for new ones to be painted on."""
    art = art.copy()
    for cx, cy, rx, ry in EYES:
        heal(art, ellipse(cx, cy, rx + 19, ry + 17, 2))
    heal(art, stroke([(318, 634), (345, 640), (364, 634), (384, 646), (411, 648)], [30] * 5, 2))
    heal(art, ellipse(421, 440, 74, 68, 3))
    return art


def ink(image, points, widths, dark=INK, light=BROWN, rim=True):
    """A painted line: a faint light rim in the fur, a dark edge and a warmer middle."""
    w = np.array(widths, float)
    if rim:
        paint(image, .55 * stroke(points, w + 6, 2.2), hexrgb("#FFF8EC"))
    paint(image, stroke(points, w, .5), dark)
    paint(image, .8 * stroke(points, np.maximum(1, w * .42), 1.3), light)


def sun(image):
    """The moon's opposite number: a gold sun with an ember opal, turned with the head."""
    cx, cy = CREST
    rays = np.zeros((SIZE, SIZE), np.float32)
    wide = np.zeros_like(rays)
    for i in range(8):
        a = rad(8) + i * np.pi / 4 - np.pi / 2
        near, far, half = (29, 60, 9.5) if i % 2 == 0 else (30, 47, 7)
        d, n = np.array((np.cos(a), np.sin(a))), np.array((-np.sin(a), np.cos(a)))
        def flame(g):
            side = [(near, half * .92), (near + (far - near) * .30, half * .74), (near + (far - near) * .64, half * .30), (far, 0)]
            left = [d * (r + g * (r > near)) + n * (w + g) for r, w in side[:-1]]
            right = [d * (r + g * (r > near)) - n * (w + g) for r, w in side[:-1]]
            return np.array(left + [d * (far + 2.2 * g)] + right[::-1]) + CREST
        rays = np.maximum(rays, fill(flame(0)))
        wide = np.maximum(wide, fill(flame(1.3), .4))
    ring, hole = ellipse(cx, cy, 31, 31), ellipse(cx, cy, 24, 24)
    gold = np.maximum(rays, ring)
    paint(image, .40 * soften(np.roll(gold, (4, 3), (0, 1)), 4), hexrgb("#8E3A22"))
    paint(image, np.maximum(wide, ellipse(cx, cy, 32.3, 32.3, .4)), hexrgb("#7E430F"))
    gy, gx = np.gradient(soften(gold * (1 - hole), 1.8) * 5 + soften(rays, 3) * 4)
    light = np.clip(.60 + .62 * gx + .95 * gy, 0, 1)
    paint(image, gold, ramp(light, [(0, "#8F4E12"), (.3, "#CF8A26"), (.55, "#F0B647"), (.78, "#FFE08A"), (1, "#FFFBE0")]))
    paint(image, ellipse(cx, cy, 25.4, 25.4, .4), hexrgb("#8A3A0E"))
    x, y = (X - cx) / 24, (Y - cy) / 24
    d = np.hypot(x, y)
    swirl = np.sin(2 * np.arctan2(y, x) + 4 * d + .6)
    gem = ramp(np.clip(d * .92 + .10 * swirl + .10 * (x + y), 0, 1), [(0, "#FFF3B8"), (.28, "#FFC24F"), (.55, "#FF7A30"), (.8, "#E2331F"), (1, "#8E0F1A")])
    paint(image, ellipse(cx, cy, 23.4, 23.4, .5), gem)
    paint(image, .85 * ellipse(cx - 8, cy - 10, 6.5, 4.2, 1), hexrgb("#FFFFFF"))
    for px, py, r in ((10, -4, 1.5), (-5, 9, 1.7), (7, 11, 1.1), (-14, 2, 1.1)):
        paint(image, .9 * ellipse(cx + px, cy + py, r, r, .5), hexrgb("#FFF6D8"))


def eye(image, star, i, look=0, lid=None):
    """One eye of the blue art, pressed under a slanted lid and lit like an ember."""
    cx, cy, rx, ry = EYES[i]
    line, widths = lid or LIDS[i], [4, 9, 12, 10, 5] if i == 0 else [5, 10, 12, 9, 4]
    paint(image, .55 * stroke(line, np.array(widths) + 6., 2.2), hexrgb("#FFF8EC"))
    lid = curve(line)
    k = np.sqrt(np.maximum(0, 1 - ((X - cx) / rx) ** 2))
    top, bottom = cy - ry * k, cy + ry * k
    edge = np.maximum(top, np.interp(X, lid[:, 0], lid[:, 1]))
    t = np.clip((Y - edge) / np.maximum(1, bottom - edge), 0, 1)
    sy = np.clip(np.maximum(top + 4, top + t * (bottom - top) - look), 0, SIZE - 2)
    y0 = sy.astype(int)
    f = (sy - y0)[..., None]
    x0 = np.clip(cx + (X - cx) * .96, 0, SIZE - 1).round().astype(int)
    light = to_lab(star[y0, x0] * (1 - f) + star[y0 + 1, x0] * f)[..., 0]
    rim = np.hypot((X - cx) / rx, (Y - cy) / ry)
    light = light * (.25 + .75 * ease((1.0 - rim) / .16))
    glow = ramp(light, [(0, "#14060A"), (.24, "#2C0A10"), (.36, "#5E1218"), (.50, "#A8231F"), (.62, "#E4572B"), (.76, "#FFA64A"),
                        (.90, "#FFE3A0"), (1, "#FFFFFF")])
    under = np.clip((Y - edge) / 1.2 + .5, 0, 1)
    paint(image, .5 * ellipse(cx, cy, rx + 4, ry + 4, 2) * under, hexrgb("#FFF8EC"))
    paint(image, ellipse(cx, cy, rx + 1, ry + 1, .5) * under, hexrgb("#3A0E12"))
    paint(image, ellipse(cx, cy, rx - 1.5, ry - 1.5, .8) * under, glow)
    ink(image, line, widths, rim=False)


BROWS = ([(210, 499), (238, 502), (268, 514), (292, 530)], [(462, 555), (487, 542), (519, 533), (548, 534)])


def brow(face, i, points=None):
    ink(face, points or BROWS[i], [6, 13, 17, 15] if i == 0 else [15, 17, 13, 6], hexrgb("#7E1519"), hexrgb("#C2352B"))


def fang(face, x, y):
    paint(face, fill([(x - 7.6, y), (x + 7.6, y - 2), (x + 1, y + 17), (x - 2, y + 17)], .5), INK)
    paint(face, fill([(x - 5.2, y), (x + 5.2, y - 2), (x + .2, y + 13), (x - 1, y + 13)], .3), hexrgb("#FFFFFF"))


SMIRK = [(330, 631), (344, 641), (362, 636), (382, 647), (403, 642), (418, 625)]


def smirk(face):
    fang(face, 393, 646)
    ink(face, SMIRK, [5, 6.5, 6.5, 6.5, 6.5, 5])


def awake(coat, star):
    face = coat.copy()
    for i in (0, 1):
        eye(face, star, i)
        brow(face, i)
    smirk(face)
    return face


def rest(coat, star):
    # Also shown for a blink, so everything but the eyes has to stay where it is.
    face = coat.copy()
    ink(face, [(213, 562), (236, 574), (262, 579), (288, 577), (303, 570)], [4, 9, 11, 8, 4])
    ink(face, [(455, 602), (472, 611), (498, 613), (524, 605), (545, 590)], [4, 8, 11, 9, 4])
    for i in (0, 1):
        brow(face, i)
    smirk(face)
    return face


def joy(coat, star):
    face = coat.copy()
    ink(face, [(213, 578), (232, 555), (258, 548), (284, 560), (302, 582)], [4, 11, 14, 11, 4])
    ink(face, [(455, 607), (474, 588), (500, 582), (526, 592), (546, 614)], [4, 11, 14, 11, 4])
    for i in (0, 1):
        brow(face, i, [(x, y - 7) for x, y in BROWS[i]])
    lip = curve([(326, 628), (342, 640), (364, 637), (386, 646), (406, 643), (422, 628)])
    jaw = curve([(422, 628), (412, 664), (386, 686), (358, 681), (336, 660), (326, 628)])
    shape = np.vstack((lip, jaw[1:-1]))
    paint(face, .55 * fill(shape, 3), hexrgb("#FFF8EC"))
    paint(face, fill(shape, .4), hexrgb("#4A1014"))
    inside = fill(shape)
    paint(face, inside * ellipse(372, 688, 30, 22, 1), hexrgb("#E8685C"))
    paint(face, inside * .7 * ellipse(368, 684, 14, 7, 3), hexrgb("#FF9C8C"))
    for x, y in ((345, 641), (403, 645)):
        paint(face, inside * fill(curve([(x - 6.5, y - 6), (x + 6.5, y - 6), (x + 1, y + 13), (x - 1, y + 13)], closed=True), .3), hexrgb("#FFFFFF"))
    ink(face, [tuple(p) for p in jaw[::8]], [4, 5, 6, 6, 6, 6, 6, 5, 4], rim=False)
    ink(face, [(320, 622), (328, 632), (344, 640), (364, 637), (386, 646), (406, 643), (420, 632), (428, 620)], [4, 6, 6.5, 6.5, 6.5, 6.5, 6, 4], rim=False)
    return face


def think(coat, star):
    """One brow down, one brow up: not convinced yet."""
    face = coat.copy()
    eye(face, star, 0, 5)
    brow(face, 0, [(x, y + 5) for x, y in BROWS[0]])
    eye(face, star, 1, 7, [(453, 585), (469, 565), (496, 555), (525, 557), (547, 573)])
    brow(face, 1, [(466, 529), (488, 510), (518, 501), (549, 511)])
    ink(face, [(340, 646), (356, 639), (376, 638), (396, 644), (408, 652)], [5, 6.5, 6.5, 6.5, 5])
    return face


def save(name, colour, alpha, box=None):
    art = Image.fromarray(np.clip(np.dstack((colour, alpha)) + .5, 0, 255).astype(np.uint8), "RGBA")
    if box:
        art = art.crop(box)
        assert art.getextrema()[3] == (255, 255), "a face has to cover the one below it"
    art.save(os.path.join(ART, name))


if __name__ == "__main__":
    star = np.asarray(Image.open(os.path.join(ART, "Star.png")).convert("RGBA")).astype(np.float32)
    star, alpha = star[..., :3], star[..., 3]
    alpha = np.where(alpha > 248, 255, alpha)  # The body of the blue one is a hair short of opaque.
    coat = body(blank(star))
    sun(coat)
    save("Reo.png", awake(coat, star), alpha)
    for name, draw in (("Joy", joy), ("Rest", rest), ("Think", think)):
        save("Reo%s.png" % name, draw(coat, star), alpha, FACE)
