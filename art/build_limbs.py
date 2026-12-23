# Cuts the paws of れお out of the paintings, and paints the coat that is behind them.
#
#   python art/build_limbs.py [preview.png]
#
# Solar.png, SolarPaws.png and SolarFold.png -> SolarLimbs.png
# Needs NumPy and Pillow. All coordinates are those of the 1254-square paintings.
import os
import sys
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
N = 1254
CELL = 256                      # one paw, with its pivot in the middle
COAT = (232, 984, 832, 148)     # the coat without feet: x, y, width, height
DIMPLE = (123, 719, 400, 246)   # where the folded paws lie
Y, X = np.mgrid[0:N, 0:N].astype(np.float32)


def load(name):
    picture = Image.open(os.path.join(HERE, name)).convert('RGBA')
    assert picture.size == (N, N), name
    return np.asarray(picture).astype(np.float32)


def ease(t):
    t = np.clip(t, 0, 1)
    return t * t * (3 - 2 * t)


def outline(points, steps=24):
    """A smooth closed curve through the points."""
    p = np.array(points, float)
    before, after, later = np.roll(p, 1, 0), np.roll(p, -1, 0), np.roll(p, -2, 0)
    curve = []
    for a, b, c, d in zip(before, p, after, later):
        for t in np.arange(steps) / steps:
            curve.append(.5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t ** 3))
    return np.array(curve)


def fill(curve, grow=0.):
    """Coverage of the inside of the curve, 0 to 1."""
    big = Image.new('L', (N * 2, N * 2), 0)
    dots = [tuple(q) for q in curve * 2 + 1]
    draw = ImageDraw.Draw(big)
    draw.polygon(dots, fill=255)
    if grow:
        draw.line(dots + dots[:2], fill=255, width=int(round(grow * 4)), joint='curve')
    return np.asarray(big.resize((N, N), Image.BOX)).astype(np.float32) / 255


def blur(a, sigma):
    picture = Image.fromarray(np.uint8(np.clip(a * 255, 0, 255) + .5))
    return np.asarray(picture.filter(ImageFilter.GaussianBlur(sigma))).astype(np.float32) / 255


def run_on(paint, known, hole):
    """Let the colours around a hole run on into it, as in a stretched skin."""
    sizes = []
    while min(hole.shape) >> len(sizes) > 12:
        sizes.append(len(sizes))
    guess = None
    for level in reversed(sizes):
        k = 1 << level
        h, w = hole.shape[0] // k * k, hole.shape[1] // k * k
        pool = lambda a: a[:h, :w].reshape(h // k, k, w // k, k, -1).mean((1, 3))
        seen = pool(known.astype(np.float32))[..., 0]
        colour = pool(np.where(known[..., None], paint, 0)) / np.maximum(seen, 1e-6)[..., None]
        use = pool((known | hole).astype(np.float32))[..., 0] > 0
        gap = use & (seen < .01)
        if guess is None:
            a = np.where(gap[..., None], colour[seen >= .01].mean(0), colour)
        else:
            up = np.pad(np.repeat(np.repeat(guess, 2, 0), 2, 1), ((0, 1), (0, 1), (0, 0)), 'edge')
            a = np.where(gap[..., None], up[:gap.shape[0], :gap.shape[1]], colour)
        weight = use.astype(np.float32)
        for _ in range(60):
            total, count = np.zeros_like(a), np.zeros_like(weight)
            for axis, step in ((0, 1), (0, -1), (1, 1), (1, -1)):
                n = np.roll(weight, step, axis)
                total += np.roll(a, step, axis) * n[..., None]
                count += n
            a[gap] = total[gap] / np.maximum(1, count[gap])[:, None]
        guess = a
    return np.where(hole[..., None], a, paint)


def cell(paint, alpha, pivot):
    """A paw with its pivot in the middle of a square."""
    left, top = int(pivot[0]) - CELL // 2, int(pivot[1]) - CELL // 2
    out = np.zeros((CELL, CELL, 4), np.float32)
    x0, y0, x1, y1 = max(0, left), max(0, top), min(N, left + CELL), min(N, top + CELL)
    out[y0 - top:y1 - top, x0 - left:x1 - left, :3] = paint[y0:y1, x0:x1, :3]
    out[y0 - top:y1 - top, x0 - left:x1 - left, 3] = np.clip(alpha[y0:y1, x0:x1], 0, 1) * 255
    out[out[..., 3] < 1.5] = 0
    assert not out[0].any() and not out[-1].any() and not out[:, 0].any() and not out[:, -1].any()
    return out


rest, raised, folded = load('Solar.png'), load('SolarPaws.png'), load('SolarFold.png')
cells = []

# --- The three painted feet and the coat behind them ----------------------------------------------------------------
FEET = [
    # outline, pivot, and how far the painted shadow reaches into the fur around it
    ([(252, 1063), (252, 1041), (258, 1026), (271, 1017), (290, 1016), (311, 1021), (334, 1029), (354, 1040), (369, 1054),
      (378, 1069), (381, 1083), (378, 1096), (369, 1105), (350, 1113), (327, 1115), (303, 1112), (284, 1104), (269, 1094),
      (258, 1080)], (316, 1066), 24),
    ([(412, 1079), (414, 1064), (421, 1048), (432, 1034), (448, 1021), (468, 1013), (492, 1011), (516, 1018), (536, 1030),
      (551, 1047), (558, 1066), (557, 1083), (551, 1098), (537, 1108), (517, 1116), (492, 1121), (468, 1122), (444, 1119),
      (428, 1112), (418, 1102), (412, 1092)], (485, 1066), 24),
    ([(910, 1071), (912, 1057), (921, 1044), (936, 1033), (956, 1026), (976, 1025), (993, 1028), (1005, 1035), (1010, 1047),
      (1008, 1059), (1002, 1069), (992, 1078), (978, 1084), (960, 1088), (940, 1086), (923, 1081)], (963, 1056), 12),
]
# The edge of the body behind the painted feet, and their soles: x, edge, sole. ReoSculpt.cs has the same table.
UNDERSIDE = np.array([(258, 1080, 1080), (264, 1080.5, 1088), (272, 1081.5, 1095), (280, 1083, 1101),
                      (290, 1085, 1106), (300, 1087, 1109), (312, 1088.5, 1111), (326, 1090, 1112),
                      (340, 1092, 1112), (352, 1092.5, 1110), (362, 1093, 1106), (370, 1093.5, 1101),
                      (378, 1094, 1095), (393, 1094.5, 1095), (408, 1095, 1096), (414, 1095.5, 1098),
                      (420, 1095.5, 1105), (427, 1096, 1110), (436, 1096.5, 1115), (448, 1097, 1118),
                      (462, 1097.5, 1119), (478, 1098, 1119), (494, 1099, 1118), (508, 1099, 1116),
                      (522, 1099.5, 1113), (536, 1100, 1108), (548, 1100.5, 1103), (556, 1101, 1101),
                      (908, 1071.5, 1071.5), (918, 1070, 1077), (928, 1068.5, 1081), (940, 1066.5, 1084),
                      (954, 1064.5, 1085), (968, 1063, 1084), (980, 1061.5, 1081), (990, 1060, 1077),
                      (998, 1057.5, 1071), (1004, 1054, 1063), (1009, 1049.5, 1055), (1013, 1044.5, 1047),
                      (1018, 1039, 1039)], np.float32).T
FOLD = 70       # how far above the edge the body begins to give way
feet = (X >= 258) & (X <= 556) | (X >= 908) & (X <= 1018)
edge, sole = np.interp(X, UNDERSIDE[0], UNDERSIDE[1]), np.interp(X, UNDERSIDE[0], UNDERSIDE[2])
# Without painted feet the underside is folded up to its edge. This is how far a point moves.
fold = np.where(feet, np.maximum(0, Y - edge + FOLD) * (sole - edge) / (FOLD + sole - edge), 0)

solid = rest[..., 3] >= 175
box = (slice(900, 1156), slice(160, 1120))      # all of this happens here


def average(paint, weight, sigma):
    """The colour around every point of the box, from the points that count."""
    reach = np.arange(-3 * sigma, 3 * sigma + 1)
    bell = np.exp(-reach ** 2 / (2 * sigma ** 2))
    spread = lambda a: np.apply_along_axis(np.convolve, 1, np.apply_along_axis(np.convolve, 0, a, bell, 'same'), bell, 'same')
    total = spread(weight)
    return np.dstack([spread(paint[..., c] * weight) for c in range(3)]) / np.maximum(total, 1e-3)[..., None]


curves = [outline(points) for points, _, _ in FEET]
cores = [fill(curve) for curve in curves]
core = np.max(cores, 0)[box]
around = [ease(blur(fill(curve, reach), 4) * 1.5) for curve, (_, _, reach) in zip(curves, FEET)]
hole = np.max(around, 0)[box]
painted, inside = rest[box][..., :3], solid[box]
below = Y[box] < edge[box] + 18
# Fur without the glow of the golden strands, which would run on as a smudge.
fur = average(painted, (inside & (core < .01)).astype(np.float32), 8)
strands = painted - fur
plain = inside & (hole < .02) & (strands[..., 1] < 9)
smooth = run_on(painted, plain, (hole >= .02) & (inside | below))
# The strands of the fur: its own ones around a foot, and those of a clean place nearby where the foot was.
low = average(painted, inside.astype(np.float32), 5)
hair = painted - low
borrowed = np.where((X[box] < 700)[..., None], np.roll(hair, 118, 0), np.roll(hair, (12, 96), (0, 1)))
own = (ease(1 - blur(np.max([fill(curve, 5) for curve in curves], 0), 2)[box] * 1.2) * inside)[..., None]
bare = smooth + strands * own + np.clip(borrowed, -26, 26) * (1 - own)
# The thin dark rim that the painted edge of the belly has everywhere else.
lowest = [int(np.nonzero(solid[:, x])[0].max()) if solid[:, x].any() else 0 for x in range(N)]
sample = list(range(388, 406)) + list(range(572, 700))
rim = np.array([np.mean([rest[lowest[x] - k, x, :3] - rest[lowest[x] - 26, x, :3] for x in sample], 0) for k in range(26)])
rim -= rim[-1]
depth = (edge - Y)[box]
bare += rim[np.clip(np.round(depth), 0, 25).astype(int)] * ((1 - own[..., 0]) * (depth < 25))[..., None]
coat = rest[..., :3].copy()
coat[box] = painted * (1 - hole[..., None]) + bare * hole[..., None]

# A foot is sharp at the sole and the sides, and soft where the ankle comes out of the fur. Around it lies its shadow:
# whatever makes the repainted coat as dark as it was.
DARK = np.array([150, 84, 84], np.float32)
missing = np.zeros((N, N), np.float32)
missing[box] = np.clip(((coat[box] - painted) / np.maximum(coat[box] - DARK, 40)).mean(2), 0, .5) * inside * (own[..., 0] > .02)
missing = blur(missing, 2.5)
share = ease((X - 372) / 48)        # between the front feet, each has its own half of the shadow
# None where a step can take it past the body: along the edge of the belly, and on the outer side of the first foot.
missing *= ease((edge - 5 - Y) / 18) * ease((X - 250) / 14)
for i, ((points, pivot, reach), curve) in enumerate(zip(FEET, curves)):
    top, bottom = curve[:, 1].min(), curve[:, 1].max()
    hard = blur(fill(curve, 1), 1.6)
    soft = np.clip(blur(cores[i], 9) * 2 - 1, 0, 1)
    alpha = np.minimum(1, soft + (hard - soft) * ease((Y - top) / (.62 * (bottom - top))))
    # There is nothing but air behind the part that hangs over the edge.
    alpha = np.maximum(alpha, hard * ease((Y - edge) / 8)) * rest[..., 3] / 255
    shadow = missing * around[i] * (1 - share if i == 0 else share if i == 1 else 1) * (1 - alpha)
    total = alpha + shadow
    colour = (rest[..., :3] * alpha[..., None] + DARK * shadow[..., None]) / np.maximum(total, 1e-3)[..., None]
    cells.append(cell(colour, total, pivot))


# Paint the coat where the folded body will show it.
def at_row(paint, y):
    low = np.clip(np.floor(y), 0, N - 2).astype(int)
    x, k = X.astype(int), (y - low)[..., None]
    return paint[low, x] * (1 - k) + paint[low + 1, x] * k


cover = np.where(feet, np.maximum(np.max(around, 0) > .004, fold > .25) * (Y < sole + 14), (np.max(around, 0) > .004) & solid)
coat = at_row(coat, Y - fold)

# --- The raised paws ------------------------------------------------------------------------------------------------
def shaded(paint, alpha, curve, strength, dx=0, dy=9):
    """Add the soft shadow that a paw throws on the fur below it."""
    under = blur(np.roll(fill(curve), (dy, dx), (0, 1)), 11) * strength
    total = alpha + under * (1 - alpha)
    colour = (paint[..., :3] * alpha[..., None] + np.array([176, 112, 104]) * (under * (1 - alpha))[..., None])
    return colour / np.maximum(total, 1e-4)[..., None], total


RAISED = [
    # outline, pivot, and the line over which the wrist fades into the fur: from, to
    ([(88, 690), (91, 664), (104, 641), (126, 623), (152, 614), (176, 614), (199, 623), (218, 641), (229, 664), (233, 688),
      (229, 713), (219, 736), (205, 757), (187, 775), (165, 786), (145, 782), (127, 766), (110, 745), (96, 719)],
     (156, 689), (176, 726), (158, 786)),
    ([(537, 738), (540, 712), (552, 689), (571, 672), (595, 663), (620, 662), (645, 669), (667, 684), (682, 705), (689, 730),
      (686, 755), (677, 776), (661, 795), (640, 811), (617, 822), (594, 822), (571, 810), (553, 791), (542, 766)],
     (611, 735), (606, 772), (612, 824)),
]
for points, pivot, first, last in RAISED:
    curve = outline(points)
    along = np.subtract(last, first, dtype=float)
    fade = 1 - ease(((X - first[0]) * along[0] + (Y - first[1]) * along[1]) / (along @ along))
    alpha = blur(fill(curve), 1.5) * fade
    colour, total = shaded(raised, alpha, curve, .26)
    # No shadow above the paw, and none where the wrist has gone.
    total = np.maximum(alpha, total * ease((Y - pivot[1] + 40) / 70) * (.25 + .75 * fade))
    cells.append(cell(colour, total, pivot))

# --- The folded paws ------------------------------------------------------------------------------------------------
LEFT = [(217, 824), (221, 806), (232, 791), (248, 781), (268, 775), (290, 775), (311, 781), (329, 792), (340, 808),
        (342, 826), (335, 843), (320, 856), (300, 863), (278, 864), (256, 859), (236, 853), (223, 841)]
RIGHT = [(256, 858), (264, 845), (279, 832), (298, 820), (320, 810), (343, 803), (366, 802), (388, 808), (406, 821),
         (418, 839), (423, 858), (420, 876), (409, 891), (391, 901), (368, 905), (343, 902), (317, 894), (291, 885),
         (270, 875), (259, 867)]
left, right = outline(LEFT), outline(RIGHT)
# The right paw lies on the left one. Finish the covered part: first the fur, then the rest of the large pad.
inside = fill(left) > .02
seen = inside & (Y < np.interp(X, [240, 256, 264, 279, 298, 320, 343, 380], [862, 857, 843, 830, 818, 808, 801, 798]))
covered = inside & ~seen
box = (slice(748, 892), slice(188, 380))
whole = folded[..., :3].copy()
pad = Image.new('L', (N * 2, N * 2), 0)
turn = np.radians(-38)
ring = np.linspace(0, 2 * np.pi, 90)
px, py = 17 * np.cos(ring), 12.5 * np.sin(ring)
ImageDraw.Draw(pad).polygon([tuple(q) for q in np.c_[(278 + px * np.cos(turn) - py * np.sin(turn)) * 2 + 1,
                                                      (839 + px * np.sin(turn) + py * np.cos(turn)) * 2 + 1]], fill=255)
pad = blur(np.asarray(pad.resize((N, N), Image.BOX)).astype(np.float32) / 255, 1)
pink = np.abs(folded[..., 0] - folded[..., 1]) > 62     # keep the pads out of the fur that runs on
fur = seen & ~(blur(pink.astype(np.float32), 2) > .05)
whole[box] = run_on(folded[box][..., :3], fur[box], covered[box])
chest = folded[..., :3] - np.asarray(Image.fromarray(np.uint8(folded[..., :3])).filter(ImageFilter.GaussianBlur(5))).astype(np.float32)
whole += np.roll(chest, 95, 0) * covered[..., None]
pads = np.array([244, 156, 150]) - 16 * ease((Y - 834) / 24)[..., None] * np.array([.5, 1, 1])
whole = np.where(covered[..., None], whole * (1 - pad[..., None]) + pads * pad[..., None], whole)
colour, total = shaded(whole, blur(fill(left), 1.4), left, .22)
cells.append(cell(colour, total, (288, 813)))
fade = 1 - ease(((X - 392) * .86 + (Y - 868) * .5) / 40)
alpha = blur(fill(right), 1.4) * fade
colour, total = shaded(folded, alpha, right, .24)
total = np.maximum(alpha, total * (.3 + .7 * fade))
cells.append(cell(colour, total, (357, 870)))

# The dimple that the folded paws press into the chest, without the paws. It lies under them.
arms = np.maximum(fill(left, 2), fill(right, 2)) > .02
box = (slice(700, 984), slice(100, 548))
dimple = folded[..., :3].copy()
dimple[box] = run_on(folded[box][..., :3], ~arms[box], arms[box])
radius = np.hypot((X - DIMPLE[0] - DIMPLE[2] / 2) / (DIMPLE[2] / 2), (Y - DIMPLE[1] - DIMPLE[3] / 2) / (DIMPLE[3] / 2))
round_off = np.clip((1 - radius) / .3, 0, 1)

# --- One picture: the paws in a row, and below them the coat to lay over the painted feet, and the dimple -----------
atlas = np.zeros((CELL + DIMPLE[3], CELL * len(cells), 4), np.float32)
for i, one in enumerate(cells):
    atlas[:CELL, i * CELL:(i + 1) * CELL] = one
for (x, y, wide, high), at, paint, alpha in (
        (COAT, 0, coat, cover), (DIMPLE, 848, dimple, ease(round_off))):
    atlas[CELL:CELL + high, at:at + wide, :3] = paint[y:y + high, x:x + wide]
    atlas[CELL:CELL + high, at:at + wide, 3] = alpha[y:y + high, x:x + wide] * 255
atlas[atlas[..., 3] < 1.5] = 0
atlas = Image.fromarray(np.uint8(np.clip(atlas, 0, 255) + .5), 'RGBA')
atlas.save(os.path.join(HERE, 'SolarLimbs.png'), optimize=True)

if len(sys.argv) > 1:
    show = Image.new('RGBA', atlas.size, (60, 120, 90, 255))
    show.alpha_composite(atlas)
    show.convert('RGB').save(sys.argv[1])
