#!/usr/bin/env python3
"""Generate No Pockets' quarter-tile terrain art: original pixels, two styles.

Every sheet here is drawn from scratch by code (shapes, palettes and patterns written below);
nothing is traced from, recoloured from or sampled from another game. The ARC style reuses
Alexander's own ARCRPG colours and speckle conventions.

Sheet format (engine-agnostic, read by World/QuarterTerrain.cs):
  terrain/<style>/<material>.png  80 x 16*frames
    5 state tiles in a row, one row per animation frame:
      0 OUTER  an isolated single cell          (each corner: convex corner)
      1 HEDGE  middle of a 1-tall horizontal strip  (corners: top / bottom edge)
      2 VEDGE  middle of a 1-wide vertical strip    (corners: left / right edge)
      3 INNER  cell with all 4 sides but no diagonals (corners: concave notch)
      4 FILL   fully surrounded
    A cell's 8x8 corner q takes quarter q of state tile s, where s comes from the two
    orthogonal neighbours toward that corner (h = horizontal, v = vertical) and the diagonal d:
      h&v -> (d ? FILL : INNER);  h only -> HEDGE;  v only -> VEDGE;  neither -> OUTER.
  terrain/blend/overworld_tiles.png  same 112x32 layout as Content/overworld_tiles.png
    (grass variants f g h i, sand, wall top d, face D, tall face e, wall-base j), so a style
    swaps the ground sheet without any map change. The ARC style uses that original sheet.

Usage:
  python3 tools/quarter_art.py                 # write every style into TileGame/Content/terrain/
  python3 tools/quarter_art.py --preview DIR   # also render random-grid previews (for checking)
"""
import argparse
import math
import os
import random

from PIL import Image

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(ROOT, 'TileGame', 'Content', 'terrain')
ARC_OVERWORLD = os.path.join(ROOT, 'TileGame', 'Content', 'overworld_tiles.png')

OUTER, HEDGE, VEDGE, INNER, FILL = range(5)
MATERIALS = ['path', 'sand', 'stone', 'water']   # in priority order: later ones sit on earlier ones
PRIORITY = {m: k + 1 for k, m in enumerate(MATERIALS)}
FRAMES = {'water': 4}


def hexc(s, a=255):
    s = s.lstrip('#')
    return (int(s[0:2], 16), int(s[2:4], 16), int(s[4:6], 16), a)


def hash01(*v):
    """Deterministic pseudo-random number in [0, 1) from integers (stable across runs)."""
    h = 2166136261
    for x in v:
        h = ((h ^ (x & 0xffffffff)) * 16777619) & 0xffffffff
        h ^= h >> 13
        h = (h * 1274126177) & 0xffffffff
    return (h ^ (h >> 16)) / 4294967296.0


# ------------------------------------------------------------------ shape (shared by all styles)

MEMBER = {   # which cells of a 3x3 neighbourhood hold the material, for each state tile
    OUTER: lambda cx, cy: cx == 0 and cy == 0,
    HEDGE: lambda cx, cy: cy == 0,
    VEDGE: lambda cx, cy: cx == 0,
    INNER: lambda cx, cy: cx == 0 or cy == 0,
    FILL: lambda cx, cy: True,
}


def corner_state(h, v, d):
    if h and v:
        return FILL if d else INNER
    return HEDGE if h else VEDGE if v else OUTER


def quarter_inside(state, lx, ly, inset, radius):
    """Is local pixel (lx, ly) of a quarter inside the material? Coordinates run from the cell's
    outer corner (0, 0) inward, so one formula serves all four corners by mirroring."""
    i, r = inset, radius
    if state == FILL:
        return True
    if state == HEDGE:
        return ly >= i
    if state == VEDGE:
        return lx >= i
    if state == INNER:
        return not (lx < i and ly < i)
    # OUTER: inset on both sides, rounded corner
    if lx < i or ly < i:
        return False
    c = i + r
    if lx < c and ly < c:
        return (lx + 0.5 - c) ** 2 + (ly + 0.5 - c) ** 2 <= r * r
    return True


def make_inside(member, inset, radius):
    """inside(X, Y) over any pixel of an arbitrary cell grid; member(cx, cy) says which cells
    hold the material. This is exactly the rule the game draws with, so previews are faithful."""
    def inside(X, Y):
        cx, cy = X // 16, Y // 16
        if not member(cx, cy):
            return False
        x, y = X - cx * 16, Y - cy * 16
        right, bottom = x >= 8, y >= 8
        dx, dy = (1 if right else -1), (1 if bottom else -1)
        s = corner_state(member(cx + dx, cy), member(cx, cy + dy), member(cx + dx, cy + dy))
        lx = 15 - x if right else x
        ly = 15 - y if bottom else y
        return quarter_inside(s, lx, ly, inset, radius)
    return inside


# ------------------------------------------------------------------ styles

class Style:
    """A style paints one material pixel given the world position and its shape context."""
    name = ''
    inset = 0
    radius = 3

    def material_pixel(self, mat, X, Y, inside, frame):
        raise NotImplementedError


class ArcStyle(Style):
    """ARCRPG: flat colours, no outlines, few colours; pits show their far bank (rows 0-3)."""
    name = 'arc'
    inset = 0
    radius = 4

    GRASS, GRASS_DK = hexc('4dff4d'), hexc('228b22')
    SAND, SAND_DOT = hexc('f0e68c'), hexc('e0a050')          # ARCRPG's own sand
    DIRT, DIRT_DOT = hexc('c8964f'), hexc('9a6a32')
    WATER, WAVE, BANK = hexc('3c82dc'), hexc('8cc0f4'), hexc('4a5868')
    STONE, MORTAR, STONE_SIDE = hexc('a8a8a8'), hexc('6c6c6c'), hexc('545454')

    def material_pixel(self, mat, X, Y, inside, frame):
        x, y = X % 16, Y % 16
        if mat == 'water':
            if any(not inside(X, Y - k) for k in range(1, 5)):           # far (north) bank, rows 0-3
                return self.BANK
            # wave marks drift 4px a frame over 4 frames: seamless across neighbouring cells
            wx = (x - 4 * frame) % 16
            if (y in (4, 12) and wx in (2, 3, 4)) or (y == 8 and wx in (10, 11, 12)):
                return self.WAVE
            return self.WATER
        if mat == 'sand':
            return self.SAND_DOT if hash01(x, y, 11) < 0.045 else self.SAND
        if mat == 'path':
            return self.DIRT_DOT if hash01(x, y, 23) < 0.05 else self.DIRT
        if mat == 'stone':
            if any(not inside(X, Y + k) for k in range(1, 3)):           # raised: 2px darker side
                return self.STONE_SIDE
            return self.MORTAR if cobble_mortar(x, y) else self.STONE
        raise KeyError(mat)


class BlendStyle(Style):
    """ARCRPG's shapes and top/side logic with GBA-era rendering: short shading ramps, soft dark
    outlines (never black), light from the top left. Colours and patterns are our own."""
    name = 'blend'
    inset = 2
    radius = 4

    # Gritty and muted, to sit with the survival trees; the path is the same timber-brown family
    # as the wood (tools/tree_art.py) and the stone matches the boulders.
    GRASS = [hexc('46633a'), hexc('557542'), hexc('65874b'), hexc('7d9a5a')]   # dark .. light
    SAND = [hexc('8f7d58'), hexc('a8946a'), hexc('bba87c'), hexc('cdbd94')]
    DIRT = [hexc('54402e'), hexc('6a523a'), hexc('7f6547'), hexc('957a58')]
    WATER = [hexc('26405e'), hexc('2f5272'), hexc('3b6486'), hexc('6f93a8')]
    STONE = [hexc('4c4f56'), hexc('676a70'), hexc('80838a'), hexc('9a9ca0')]
    OUTLINE = {'path': hexc('3e2c1e'), 'sand': hexc('6c5c40'), 'water': hexc('1c2e44'), 'stone': hexc('33353b')}
    BANK = [hexc('3a3632'), hexc('524c46')]

    def material_pixel(self, mat, X, Y, inside, frame):
        x, y = X % 16, Y % 16
        edge = any(not inside(X + dx, Y + dy) for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)))
        n = hash01(x, y, 101)
        if mat == 'water':
            north = [k for k in range(1, 5) if not inside(X, Y - k)]
            if north:                                     # far bank: stone, lit on its top row
                return self.BANK[1] if north[0] == 1 else self.BANK[0]
            if edge:
                return self.WATER[3]                          # foam against the shore
            if any(not inside(X + dx, Y + dy) for dx, dy in ((2, 0), (-2, 0), (0, 2), (0, -2))):
                return self.WATER[2]                          # shallow ring
            wx = (x - 4 * frame) % 16
            if (y in (5, 13) and wx in (1, 2, 3, 4)) or (y == 9 and wx in (9, 10, 11, 12)):
                return self.WATER[3]
            if (y in (6, 14) and wx in (2, 3)) or (y == 10 and wx in (10, 11)):
                return self.WATER[2]
            return self.WATER[0] if hash01(x, y, 31) < 0.05 else self.WATER[1]
        if edge:
            return self.OUTLINE[mat]
        if mat == 'stone':
            if any(not inside(X, Y + k) for k in range(1, 3)):            # raised side
                return self.STONE[0]
            # natural bedrock: irregular slabs split by crevices, each slab lit from the top left
            d1, d2, (sx, sy) = bedrock(x, y)
            if d2 - d1 < 1.1:
                return self.STONE[0]                                       # crevice
            if d2 - d1 < 2.0 and (x - sx) + (y - sy) > 0:
                return self.STONE[1]                                       # shaded lip, bottom right
            if d1 < 2.2 and (x - sx) + (y - sy) < -0.5:
                return self.STONE[3]                                       # lit face, top left
            return self.STONE[1] if hash01(x, y, 61) < 0.07 else self.STONE[2]
        ramp = {'path': self.DIRT, 'sand': self.SAND}[mat]
        # sunken path: a darker lip under its north edge; sand: a lit lip instead
        if any(not inside(X, Y - k) for k in range(1, 3)):
            return ramp[0] if mat == 'path' else ramp[3]
        if n < 0.06:
            return ramp[0] if mat == 'path' else ramp[1]
        if n > 0.93:
            return ramp[3]
        return ramp[2] if (hash01(x // 2, y // 2, 7) < 0.5) else ramp[1] if mat == 'path' else ramp[2]


BEDROCK_SEEDS = [(2.5, 3.0), (9.5, 1.5), (13.5, 7.5), (6.0, 8.5), (1.5, 12.5), (10.0, 12.0), (15.0, 14.5)]


def bedrock(x, y):
    """Distances to the nearest and second-nearest slab centre (wrapping every 16px so the tile
    repeats seamlessly) and the nearest centre itself, unwrapped toward (x, y)."""
    best = []
    for (cx, cy) in BEDROCK_SEEDS:
        for ox in (-16, 0, 16):
            for oy in (-16, 0, 16):
                px, py = cx + ox, cy + oy
                best.append((math.hypot(x + 0.5 - px, (y + 0.5 - py) * 1.25), (px, py)))
    best.sort()
    return best[0][0], best[1][0], best[0][1]


def cobble_mortar(x, y):
    """Cobble courses: 1px mortar every 4 rows; joints every 8px, staggered 4 per course."""
    x, y = x % 16, y % 16
    if y % 4 == 3:
        return True
    course = y // 4
    return (x + (4 if course % 2 else 0)) % 8 == 7


STYLES = [ArcStyle(), BlendStyle()]


# ------------------------------------------------------------------ sheets

def material_sheet(style, mat):
    frames = FRAMES.get(mat, 1)
    img = Image.new('RGBA', (80, 16 * frames), (0, 0, 0, 0))
    px = img.load()
    for f in range(frames):
        for s in range(5):
            inside = make_inside(MEMBER[s], style.inset, style.radius)
            for y in range(16):
                for x in range(16):
                    if inside(x, y):   # the state tile is the centre cell (0, 0)
                        px[s * 16 + x, f * 16 + y] = style.material_pixel(mat, x, y, inside, f)
    return img


# Natural rock for the generated world's cliffs (World/WorldGen.cs): m = rock top, M = rock face.
# The same top/side grammar as the walls (STYLE.md): the plain tile is the top of the rock where
# more rock lies below; the face, used only where open ground is directly below, is a quarter-height
# band of the top's slabs over a darker side of vertical strata. Drawn from code; the ARC colours are
# ARCRPG's cave greys, the blend ones the muted stone of the boulders.
ROCK_ARC = dict(crack=hexc('333333'), slabs=[hexc('555555'), hexc('5f5f5f'), hexc('666666')], lit=hexc('777777'),
                side=[hexc('2a2a2a'), hexc('3a3a3a'), hexc('444444')], seam=hexc('222222'))
ROCK_BLEND = dict(crack=hexc('33353b'), slabs=[hexc('5a5c62'), hexc('676a70'), hexc('72757b')], lit=hexc('8a8d92'),
                  side=[hexc('34363c'), hexc('404249'), hexc('4a4d54')], seam=hexc('26282d'))


def rock_tiles(style, variant=0):
    """(top, face) 16x16 images. Top: bare rock, softly mottled (value noise wrapped at the
    tile's edges, so tops join without seams), crossed by a couple of wandering cracks lit on
    their upper side. Face: a quarter-height band of top, the rim, then uneven vertical columns,
    each lit on its left and shaded on its right, darker toward the foot."""
    P = ROCK_ARC if style.name == 'arc' else ROCK_BLEND

    def vnoise(x, y, seed, cell=4):
        gx, gy = x / cell, y / cell
        x0, y0 = int(gx), int(gy)
        fx, fy = gx - x0, gy - y0
        n = 16 // cell
        def h(i, j):
            return hash01(i % n, j % n, seed)
        a = h(x0, y0) * (1 - fx) + h(x0 + 1, y0) * fx
        b = h(x0, y0 + 1) * (1 - fx) + h(x0 + 1, y0 + 1) * fx
        return a * (1 - fy) + b * fy

    rnd = random.Random(61 + variant * 17)
    cracks = set()
    for _ in range(2):
        x, y = rnd.randrange(16), rnd.randrange(16)
        for _ in range(rnd.randint(3, 6)):
            cracks.add((x % 16, y % 16))
            x += rnd.choice((1, 1, 0)); y += rnd.choice((0, 1, 1, -1))
    top, face = Image.new('RGBA', (16, 16)), Image.new('RGBA', (16, 16))
    tp, fp = top.load(), face.load()
    for y in range(16):
        for x in range(16):
            v = vnoise(x, y, 81 + variant) * 0.7 + hash01(x, y, 83 + variant) * 0.3
            c = P['slabs'][0 if v < 0.38 else 1 if v < 0.66 else 2]
            if (x, y) in cracks:
                c = P['crack']
            elif ((x, (y + 1) % 16) in cracks or ((x + 1) % 16, (y + 1) % 16) in cracks):
                c = P['lit']
            tp[x, y] = c
    edges, x = [], 0
    while x < 16:
        edges.append(x)
        x += 5 + int(hash01(x, 69) * 4)
    for y in range(16):
        for x in range(16):
            if y < 4:
                fp[x, y] = tp[x, y]
                continue
            if y == 4:
                fp[x, y] = P['crack']
                continue
            left = max(e for e in edges if e <= x)
            right = min((e for e in edges if e > x), default=16) - 1
            if x == left:
                c = P['side'][2]
            elif x == right and 6 <= y <= 10 + int(hash01(left, 89) * 5):
                c = P['seam']
            elif x == right:
                c = P['side'][0]
            else:
                c = P['side'][1]
            if y >= 12 and x != left:
                c = P['side'][0]
            if y == 5 and x != right:
                c = P['side'][2]
            if y >= 13 + int(hash01(left, 85) * 2) and x == left:
                c = P['side'][1]
            if hash01(x, y, 87) > 0.94 and x not in (left, right):
                c = P['seam']
            fp[x, y] = c
    return top, face


def rock_face(style, variant, foot):
    """A storey of rock face, 16x16, repeating up a cliff: uneven vertical columns lit on their left
    and shaded on their right, crossed by a bedding seam; the bottom storey (foot) darkens to the
    ground and frays into scree."""
    P = ROCK_ARC if style.name == 'arc' else ROCK_BLEND
    img = Image.new('RGBA', (16, 16))
    px = img.load()
    edges, x = [], 0
    while x < 16:
        edges.append(x)
        x += 4 + int(hash01(x, 69 + variant * 7) * 5)
    bed = 5 + int(hash01(variant, 71) * 6)
    for y in range(16):
        for x in range(16):
            left = max(e for e in edges if e <= x)
            right = min((e for e in edges if e > x), default=16) - 1
            if x == left:
                c = P['side'][2]
            elif x == right:
                c = P['side'][0]
            else:
                c = P['side'][1]
            if y == bed and hash01(left, 73 + variant) > 0.35:
                c = P['seam']                                 # a bedding plane running across
            elif y == bed + 1 and x != right and hash01(left, 73 + variant) > 0.35:
                c = P['side'][2]
            if x == right and 2 + int(hash01(left, 89 + variant) * 6) <= y <= 9 + int(hash01(left, 91 + variant) * 6):
                c = P['seam']                                 # the crack between columns
            if hash01(x, y, 87 + variant) > 0.95 and x not in (left, right):
                c = P['seam']
            if foot:
                if y >= 11 and x != left:
                    c = P['side'][0]
                if y >= 14 and hash01(x, y, 93 + variant) > 0.5:
                    c = P['slabs'][0] if hash01(x, y, 95) > 0.6 else P['seam']   # scree at the foot
            px[x, y] = c
    return img


def rock_columns(style):
    """64x32: rock as columns of storeys, the way walls are drawn (World/Heights.cs): row 0 the top in
    three variants; row 1 an upper storey of face and a bottom one (foot), in two variants."""
    sheet = Image.new('RGBA', (64, 32))
    for v in range(3):
        sheet.paste(rock_tiles(style, v)[0], (16 * v, 0))
    for v in range(2):
        sheet.paste(rock_face(style, v, False), (32 * v, 16))
        sheet.paste(rock_face(style, v, True), (32 * v + 16, 16))
    return sheet


def overworld_sheet(style):
    """Ground sheet in the original 112x32 layout, plus the rock cells in two of its empty slots
    (see add_rock). ARC = Alexander's own sheet unchanged, with the rock added."""
    if style.name == 'arc':
        img = Image.open(ARC_OVERWORLD).convert('RGBA')
        add_rock(img, style)
        return img
    G = BlendStyle.GRASS
    img = Image.new('RGBA', (112, 32), (0, 0, 0, 0))
    px = img.load()

    def grass(ox, oy, seed, rows=range(16)):
        for y in rows:
            for x in range(16):
                px[ox + x, oy + y] = G[1] if hash01(x, y, seed, 5) < 0.5 else G[2]
        # blade tufts: a dark 'v' with a lit tip, placed per variant
        for k in range(4):
            tx, ty = int(hash01(seed, k, 1) * 13) + 1, int(hash01(seed, k, 2) * 12) + 2
            for (dx, dy, c) in ((0, 0, G[0]), (2, 0, G[0]), (1, 1, G[0]), (0, -1, G[3]), (2, -1, G[3])):
                if oy + ty + dy - oy in rows:
                    px[ox + (tx + dx) % 16, oy + ty + dy] = c

    for k, ox in enumerate((0, 32, 48, 64)):          # f g h i
        grass(ox, 0, 40 + k)
    for y in range(16):                                # sand variant at (16, 0)
        for x in range(16):
            n = hash01(x, y, 77)
            px[16 + x, y] = BlendStyle.SAND[1] if n < 0.07 else BlendStyle.SAND[3] if n > 0.94 else BlendStyle.SAND[2]

    BR = [hexc('542a2a'), hexc('6a3634'), hexc('7e4440'), hexc('925a52')]   # old weathered brick
    MO, MO_DK = hexc('857c6c'), hexc('5e574c')

    def brick(ox, oy, rows, dark):
        for y in rows:
            for x in range(16):
                course, ry = y // 4, y % 4
                jx = (x + (4 if course % 2 else 0)) % 8
                if ry == 3 or jx == 7:
                    c = MO_DK if dark else MO
                elif ry == 0 or jx == 0:
                    c = BR[2] if dark else BR[3]
                elif ry == 2:
                    c = BR[0] if dark else BR[1]
                else:
                    c = BR[1] if dark else BR[2]
                px[ox + x, oy + y] = c

    brick(0, 16, range(16), False)                     # d: all top
    brick(16, 16, range(4), False)                     # D: a quarter top (one course), then side
    brick(16, 16, range(4, 16), True)
    brick(80, 16, range(16), True)                     # e: all side
    brick(96, 0, range(8), True)                       # j: wall base over grass, shadow below
    grass(96, 0, 49, rows=range(8, 16))
    for y in range(8, 11):
        for x in range(16):
            r, g, b, a = px[96 + x, y]
            px[96 + x, y] = (int(r * .7), int(g * .7), int(b * .7), a)
    add_rock(img, style)
    return img


def add_rock(img, style):
    """Rock cells in the sheet's empty slots: face at (48,16); three tops, picked per cell by the
    engine so a mass of rock doesn't read as wallpaper, at (32,16), (64,16) and (80,0)."""
    top, face = rock_tiles(style)
    img.paste(top, (32, 16)); img.paste(face, (48, 16))
    img.paste(rock_tiles(style, 1)[0], (64, 16))
    img.paste(rock_tiles(style, 2)[0], (80, 0))


# ------------------------------------------------------------------ preview (verification only)

def compose(style, sheets, grid, frame=0):
    """Draw a material grid exactly as QuarterTerrain.cs does. Per cell and corner: first every
    lower-priority material that one of the corner's three neighbours holds (so a beach runs
    under the water's edge instead of leaving grass between them), then the cell's own material.
    A material counts higher-priority neighbours as its own, so it has no edge against them."""
    h, w = len(grid), len(grid[0])
    img = Image.new('RGBA', (w * 16, h * 16), (0, 0, 0, 255))
    ow = overworld_sheet(style)
    for y in range(h):
        for x in range(w):
            gx = (0, 32, 48, 64)[int(hash01(x, y, 3) * 4)]
            img.alpha_composite(ow.crop((gx, 0, gx + 16, 16)), (x * 16, y * 16))

    def at(x, y):
        return grid[y][x] if 0 <= x < w and 0 <= y < h else None

    def member(m, x, y):
        if not (0 <= x < w and 0 <= y < h):
            return True
        c = grid[y][x]
        return c == m or (c is not None and PRIORITY[c] > PRIORITY[m])

    for y in range(h):
        for x in range(w):
            c = grid[y][x]
            if not c:
                continue
            for q in range(4):
                dx, dy = (1 if q & 1 else -1), (1 if q & 2 else -1)
                around = {at(x + dx, y), at(x, y + dy), at(x + dx, y + dy)}
                for m in MATERIALS:
                    if m != c and not (m in around and PRIORITY[m] < PRIORITY[c]):
                        continue
                    sheet = sheets[m]
                    f = frame % (sheet.height // 16)
                    s = corner_state(member(m, x + dx, y), member(m, x, y + dy), member(m, x + dx, y + dy))
                    sx, sy = s * 16 + (q & 1) * 8, f * 16 + (q >> 1) * 8
                    img.alpha_composite(sheet.crop((sx, sy, sx + 8, sy + 8)), (x * 16 + (q & 1) * 8, y * 16 + (q >> 1) * 8))
                    if m == c:
                        break
    return img


def check_seams(style, mat, trials=200):
    """Independent check: assembling quarters must give exactly the pixels you get by drawing the
    whole grid's shape directly (make_inside over the grid, shape and colour, outlines and banks
    included), for random grids. Returns the number of mismatched pixels."""
    sheet = material_sheet(style, mat)
    bad = 0
    for t in range(trials):
        rnd = random.Random(t)
        w = h = 6
        grid = [[mat if rnd.random() < 0.55 else None for _ in range(w)] for _ in range(h)]
        inside = make_inside(lambda cx, cy: 0 <= cx < w and 0 <= cy < h and grid[cy][cx] == mat
                             or not (0 <= cx < w and 0 <= cy < h), style.inset, style.radius)
        for y in range(h):
            for x in range(w):
                if grid[y][x] != mat:
                    continue
                for q in range(4):
                    dx, dy = (1 if q & 1 else -1), (1 if q & 2 else -1)
                    def same(xx, yy):
                        return not (0 <= xx < w and 0 <= yy < h) or grid[yy][xx] == mat
                    s = corner_state(same(x + dx, y), same(x, y + dy), same(x + dx, y + dy))
                    for py in range(8):
                        for pxx in range(8):
                            a = sheet.getpixel((s * 16 + (q & 1) * 8 + pxx, (q >> 1) * 8 + py))
                            X, Y = x * 16 + (q & 1) * 8 + pxx, y * 16 + (q >> 1) * 8 + py
                            e = style.material_pixel(mat, X, Y, inside, 0) if inside(X, Y) else (0, 0, 0, 0)
                            bad += (a if a[3] else (0, 0, 0, 0)) != e
    return bad


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--preview', help='directory for random-grid previews')
    ap.add_argument('--check', action='store_true', help='verify quarter pieces (shape and colour) against drawing the whole grid directly')
    a = ap.parse_args()
    for st in STYLES:
        d = os.path.join(OUT, st.name)
        os.makedirs(d, exist_ok=True)
        sheets = {}
        for m in MATERIALS:
            sheets[m] = material_sheet(st, m)
            sheets[m].save(os.path.join(d, m + '.png'))
        overworld_sheet(st).save(os.path.join(d, 'overworld_tiles.png'))   # ARC: the original + rock cells
        if st.name != 'arc':                                             # the one style the game draws
            rock_columns(st).save(os.path.join(d, 'rock_columns.png'))
        print('wrote', d)
        if a.check:
            for m in MATERIALS:
                print(f'  check {st.name}/{m}: {check_seams(st, m, 60)} mismatched pixels')
        if a.preview:
            os.makedirs(a.preview, exist_ok=True)
            rnd = random.Random(7)
            w, h = 24, 14
            grid = [[None] * w for _ in range(h)]
            # a pond with a beach, a winding path, a cobble square, plus random noise
            for y in range(h):
                for x in range(w):
                    if (x - 6) ** 2 / 16 + (y - 5) ** 2 / 9 < 1:
                        grid[y][x] = 'water'
                    elif (x - 6) ** 2 / 30 + (y - 5) ** 2 / 18 < 1:
                        grid[y][x] = 'sand'
                    elif 15 <= x <= 20 and 2 <= y <= 6:
                        grid[y][x] = 'stone'
            px, py = 0, 11
            while px < w:
                grid[py][px] = 'path'
                if rnd.random() < 0.3 and 8 <= py + 1 < h:
                    py += 1
                elif rnd.random() < 0.3 and py - 1 >= 8:
                    py -= 1
                else:
                    px += 1
            for k in range(12):
                x, y = rnd.randrange(w), rnd.randrange(h)
                grid[y][x] = grid[y][x] or 'path'
            for f in range(4):
                img = compose(st, sheets, grid, f)
                img.resize((img.width * 3, img.height * 3), Image.NEAREST).save(os.path.join(a.preview, f'{st.name}_f{f}.png'))
            sheet_img = Image.new('RGBA', (80, sum(s.height for s in sheets.values()) + 4 * len(sheets)), (40, 40, 48, 255))
            y0 = 0
            for m in MATERIALS:
                sheet_img.alpha_composite(sheets[m], (0, y0)); y0 += sheets[m].height + 4
            sheet_img.resize((sheet_img.width * 6, sheet_img.height * 6), Image.NEAREST).save(os.path.join(a.preview, f'{st.name}_sheets.png'))


if __name__ == '__main__':
    main()
