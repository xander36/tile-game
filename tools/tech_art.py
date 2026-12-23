#!/usr/bin/env python3
"""Draws the tech-tree art for No Pockets (tech-tree.md tiers 1-4): small items, tools, resource
nodes, stations, holders, machines and floor covers. Every pixel is drawn here, in the same
grammar as tools/object_art.py and tools/tree_art.py: light from the top left, short muted
hue-shifted ramps, a dark outline in the object's own colour (never black), soft cast shadows.

    python3 tools/tech_art.py                  # writes TileGame/Content/objects/blend/*.png
    python3 tools/tech_art.py --preview DIR    # also writes an enlarged contact sheet

Sheets the engine reads specially:
  rail.png  64x64  16 frames by neighbour mask (N=1 E=2 S=4 W=8), frame = mask, 4 per row
  belt.png  64x64  columns N E S W, rows = 4 animation frames
  tools     32x108 the held-tool layout (see World/ItemSpriteLayout.cs), drawn by object_art.carry_poses
"""
import argparse
import math
import os
import sys

from PIL import Image

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from tree_art import Canvas, ground_shadow, hexc, noise, shade_index, LIGHT, WOOD, BARK, CUT, LASHING, SHADOW  # noqa: E402
from object_art import outline_shape, ellipse_cells, ROCK, OUT, carry_poses  # noqa: E402


def pal(outline, *ramp):
    return dict(outline=hexc(outline), ramp=[hexc(c) for c in ramp])


CLAY = pal('3a2219', '5e3a2c', '7e4e3a', '9c6448', 'b8805e')
TERRA = pal('3e2216', '6a3a26', '9a5434', 'b86e46', 'd08e60')          # fired clay
COPPER = pal('3a1e14', '6a3a24', '9a5a34', 'c47e4c', 'e0a070')
TIN = pal('2a2c32', '4a4e56', '7a808a', 'a4aab2', 'c8ccd0')
BRONZE = pal('2e1c10', '4a2f1c', '7a5230', 'a3743e', 'c49a5c')
IRON = pal('1e2026', '33363e', '4c5058', '686c74', '8a8e96')
FIBER = pal('3a3a1e', '5a5a30', '7a7a42', '9a9658', 'b4ae72')
WHEAT = pal('4a3a1a', '7a6430', 'a08840', 'c0a656', 'd8c27a')
LEAF = pal('1d2b1c', '2b4429', '3b5a34', '4f7240', '6a8a50')
EMBER = [hexc('6a1e10'), hexc('a83a18'), hexc('e07a28'), hexc('f4c060')]
WATER = [hexc('26405e'), hexc('3b6486'), hexc('6f93a8')]
DIRT = [hexc('3e2e20'), hexc('54402e'), hexc('6a523a'), hexc('7f6547'), hexc('957a58')]
MALACHITE = [hexc('2e5a46'), hexc('4f8a62')]
CASSITERITE = [hexc('2a2220'), hexc('c8ccd0')]


def blob(cv, cells, p, seed=0, rough=0.08):
    """Fill a shape with its ramp lit from the top left by position inside its bounds."""
    xs = [x for x, _ in cells]; ys = [y for _, y in cells]
    cx, cy = (min(xs) + max(xs) + 1) / 2, (min(ys) + max(ys) + 1) / 2
    rx, ry = max(1, (max(xs) - min(xs) + 1) / 2), max(1, (max(ys) - min(ys) + 1) / 2)
    n = len(p['ramp'])
    for (x, y) in cells:
        dx, dy = (x + 0.5 - cx) / rx, (y + 0.5 - cy) / ry
        v = 0.45 + 0.4 * -(dx * LIGHT[0] + dy * LIGHT[1]) + rough * (noise(x, y, seed) - 0.5)
        cv.put(x, y, p['ramp'][shade_index(v, n)])
    outline_shape(cv, cells, p)


# ------------------------------------------------------------------ small items (8x8)

def pebble(p, seed, flecks=None):
    cv = Canvas(8, 8)
    cells = ellipse_cells(4.0, 4.6, 3.4, 2.7, 8, 8)
    blob(cv, cells, p, seed)
    for (x, y), c in (flecks or {}).items():
        cv.put(x, y, c)
    return cv


def stone():
    return pebble(ROCK, 3)


def clay():
    cv = pebble(CLAY, 5)
    cv.put(3, 3, CLAY['ramp'][3]); cv.put(4, 3, CLAY['ramp'][3])        # wet sheen
    return cv


def copper_ore():
    return pebble(ROCK, 7, {(3, 4): MALACHITE[1], (4, 4): MALACHITE[0], (5, 5): COPPER['ramp'][3], (2, 5): MALACHITE[1]})


def tin_ore():
    return pebble(ROCK, 9, {(3, 4): CASSITERITE[0], (4, 3): CASSITERITE[1], (5, 5): CASSITERITE[0], (4, 5): CASSITERITE[1]})


def fiber():
    """A loose bundle of grass fibre, bent over at the top."""
    cv = Canvas(8, 8)
    r = FIBER['ramp']
    for i, x in enumerate((2, 3, 4, 5)):
        for y in range(3, 8):
            cv.put(x + (1 if y < 4 and i % 2 else 0), y, r[1 + (i + y) % 3])
    for x in (1, 2, 6):
        cv.put(x, 3, r[3]); cv.put(x, 2, r[2])
    for x in range(2, 6):
        cv.put(x, 6, LASHING[1])                                          # tied round the middle
    return cv


def seeds():
    cv = Canvas(8, 8)
    for (x, y) in ((2, 4), (4, 3), (5, 5), (3, 6), (6, 3)):
        cv.put(x, y, WHEAT['ramp'][3]); cv.put(x, y + 1, WHEAT['ramp'][1])
    return cv


def rope():
    """A coil of twisted cord seen from above."""
    cv = Canvas(8, 8)
    for (x, y) in ellipse_cells(4, 4.5, 3.5, 3, 8, 8) - ellipse_cells(4, 4.5, 1.6, 1.3, 8, 8):
        cv.put(x, y, LASHING[0] if (x + y) % 2 else LASHING[1])
    cv.put(6, 2, LASHING[0]); cv.put(7, 1, LASHING[1])                   # loose end
    return cv


def ingot(p):
    """A cast bar: a trapezoid with a lit top face and a darker front."""
    cv = Canvas(8, 8)
    top = {(x, y) for y in (3, 4) for x in range(2 + (y == 3), 7 - (y == 3))}
    front = {(x, y) for y in (5, 6) for x in range(1, 7)}
    for (x, y) in top:
        cv.put(x, y, p['ramp'][3] if y == 3 else p['ramp'][2])
    for (x, y) in front:
        cv.put(x, y, p['ramp'][1] if y == 5 else p['ramp'][0])
    outline_shape(cv, top | front, p)
    cv.put(3, 3, p['ramp'][-1])                                            # glint
    return cv


def jug(full):
    cv = Canvas(8, 8)
    body = ellipse_cells(4, 5.2, 3, 2.6, 8, 8) | {(3, 2), (4, 2), (3, 1), (4, 1)}
    blob(cv, body, TERRA, 13)
    cv.put(3, 1, WATER[2] if full else TERRA['outline'])
    cv.put(4, 1, WATER[1] if full else TERRA['outline'])
    cv.put(6, 3, TERRA['ramp'][1]); cv.put(7, 4, TERRA['ramp'][1])      # handle
    return cv


def wheat():
    """A small sheaf: stalks gathered at a band, heads fanned at the top."""
    cv = Canvas(8, 8)
    r = WHEAT['ramp']
    for x in (2, 3, 4, 5):
        for y in range(3, 8):
            cv.put(x, y, r[1] if (x + y) % 2 else r[2])
    for (x, y) in ((1, 1), (2, 0), (3, 1), (4, 0), (5, 1), (6, 0), (2, 2), (4, 2), (5, 2), (3, 2)):
        cv.put(x, y, r[3] if y < 2 else r[2])
    for x in range(2, 6):
        cv.put(x, 5, LASHING[1])
    return cv


# ------------------------------------------------------------------ resource nodes and machines

def outcrop(flecks, seed, spent=False):
    """A low rock outcrop the size of a tile, with ore showing in its faces."""
    cv = Canvas(16, 16)
    ground_shadow(cv, 8.8, 13.6, 7.8, 2.0)
    lumps = [(7, 8, 6, 4.5), (11.5, 9.5, 4.2, 3.6), (4.5, 11, 4, 3)] if not spent else [(5, 12, 3.4, 2.2), (11, 12.5, 3.2, 2), (8, 10.5, 2.8, 2)]
    owner = {}
    for k, (cx, cy, rx, ry) in enumerate(lumps):
        for c in ellipse_cells(cx, cy, rx, ry):
            if c[1] <= 13:
                owner[c] = k
    rp = ROCK['ramp']
    for (x, y), k in owner.items():
        cx, cy, rx, ry = lumps[k]
        v = 0.42 + 0.4 * -(((x + .5 - cx) / rx) * LIGHT[0] + ((y + .5 - cy) / ry) * LIGHT[1]) - 0.08 * (y / 13)
        i = shade_index(v, len(rp))
        if owner.get((x, y + 1), -1) > k or owner.get((x - 1, y - 1), -1) > k:
            i = min(i, 1)
        cv.put(x, y, rp[i])
    outline_shape(cv, set(owner), ROCK)
    if not spent:
        for (x, y) in owner:
            if noise(x, y, seed) > 0.8 and 0 < x < 15 and (x - 1, y) in owner and (x + 1, y) in owner:
                cv.put(x, y, flecks[0]); cv.put(x, y - 1, flecks[1]) if (x, y - 1) in owner else None
    return cv


def vein(ore, seed, spent=False):
    """An angular rock outcrop in 3/4 view: a lit top face, a shaded front face, ore showing as
    clusters on both. Spent = knocked down to low rubble."""
    cv = Canvas(16, 16)
    ground_shadow(cv, 8.8, 14.2, 7.8, 1.8)
    rp = ROCK['ramp']
    if spent:
        chunks = [(2, 10, 6, 13), (7, 11, 11, 14), (10, 9, 14, 13), (5, 8, 9, 11)]
        cells = set()
        for (x0, y0, x1, y1) in chunks:
            for y in range(y0, y1 + 1):
                for x in range(x0, x1 + 1):
                    cells.add((x, y))
                    cv.put(x, y, rp[3] if y == y0 else rp[1] if y == y1 else rp[2])
        outline_shape(cv, cells, ROCK)
        return cv
    # silhouette: a faceted block, wider at the base
    top_rows = {3: (6, 10), 4: (4, 12), 5: (3, 13), 6: (2, 13), 7: (2, 14)}
    front_rows = {y: (1, 14) for y in range(8, 14)}
    front_rows[13] = (2, 13)
    top = {(x, y) for y, (a, b2) in top_rows.items() for x in range(a, b2 + 1)}
    front = {(x, y) for y, (a, b2) in front_rows.items() for x in range(a, b2 + 1)}
    for (x, y) in top:
        c = rp[3] if x < 8 else rp[2]
        if y == min(yy for (xx, yy) in top if xx == x):
            c = rp[4] if x < 9 else rp[3]                      # the lit top rim
        cv.put(x, y, c)
    for (x, y) in front:
        c = rp[1] if x < 9 else rp[0]
        if (x in (5, 10) and y > 8) or (y == 11 and 6 < x < 9):
            c = rp[0]                                          # facet cracks
        cv.put(x, y, c)
    outline_shape(cv, top | front, ROCK)
    # ore clusters: dark rim + bright core, on the faces
    spots = [(5, 5), (10, 6), (3, 10), (8, 9), (12, 11), (6, 12)]
    for k, (x, y) in enumerate(spots):
        if noise(k, seed, 3) > 0.85:
            continue
        cv.put(x, y, ore[1]); cv.put(x + 1, y, ore[0]); cv.put(x, y + 1, ore[0])
        if (x + 1, y + 1) in front or (x + 1, y + 1) in top:
            cv.put(x + 1, y + 1, ore[2])
    return cv


def kiln():
    """A squat clay dome on a stone footing, a dark arched mouth with embers, a smoke hole."""
    cv = Canvas(16, 20)
    ground_shadow(cv, 8.8, 18.2, 7.6, 1.8)
    dome = {(x, y) for (x, y) in ellipse_cells(8, 12, 7, 8, 16, 20) if y <= 17}
    blob(cv, dome, CLAY, 21, 0.12)
    for x in range(1, 15):
        for y in (16, 17):
            cv.put(x, y, ROCK['ramp'][1] if (x + 3 * y) % 5 else ROCK['ramp'][0])
    mouth = {(x, y) for x in range(5, 11) for y in range(11, 16) if not (y == 11 and x in (5, 10))}
    for (x, y) in mouth:
        cv.put(x, y, CLAY['outline'])
    for x in range(6, 10):
        cv.put(x, 15, EMBER[1] if x % 2 else EMBER[2])
    cv.put(7, 14, EMBER[0]); cv.put(8, 14, EMBER[1])
    for x in (7, 8):
        cv.put(x, 4, CLAY['outline'])
    return cv


def forge():
    """A stone hearth with a glowing bed of coals, an anvil standing on its near corner."""
    cv = Canvas(16, 18)
    ground_shadow(cv, 8.8, 16.4, 7.8, 1.8)
    hearth = {(x, y) for x in range(1, 15) for y in range(6, 16)}
    blob(cv, hearth, ROCK, 31, 0.15)
    for y in range(6, 16):
        for x in range(1, 15):
            if (y % 3 == 0 and 1 < x < 14) or ((x + (y // 3) * 3) % 6 == 0 and 6 < y):
                cv.put(x, y, ROCK['ramp'][0])                                 # stone courses
    for x in range(3, 13):
        for y in (6, 7, 8):
            cv.put(x, y, EMBER[(x * 7 + y * 3) % 3 + (1 if y == 6 else 0)])
    anvil = {(x, y) for x in range(9, 16) for y in (3, 4)} | {(x, 5) for x in range(11, 14)}
    for (x, y) in anvil:
        cv.put(x, y, IRON['ramp'][3] if y == 3 else IRON['ramp'][1])
    outline_shape(cv, anvil, IRON)
    return cv


def sawmill():
    """A timber frame over a log bed, a big bronze blade standing in the middle."""
    cv = Canvas(16, 20)
    ground_shadow(cv, 8.8, 18.2, 7.8, 1.8)
    bed = {(x, y) for x in range(0, 16) for y in range(13, 18)}
    for (x, y) in bed:
        cv.put(x, y, WOOD['ramp'][3] if y == 13 else WOOD['ramp'][1] if y < 16 else WOOD['ramp'][0])
    outline_shape(cv, bed, WOOD)
    blade = ellipse_cells(8, 10, 5, 5, 16, 20)
    for (x, y) in blade:
        a = math.atan2(y + .5 - 10, x + .5 - 8)
        r = math.hypot(x + .5 - 8, y + .5 - 10)
        c = BRONZE['ramp'][3] if r < 1.5 else BRONZE['ramp'][2] if (a * 4 / math.pi) % 2 < 1 else BRONZE['ramp'][1]
        if r > 4.2:
            c = BRONZE['ramp'][0] if (int(a * 8 / math.pi)) % 2 else BRONZE['ramp'][3]   # teeth
        cv.put(x, y, c)
    for y in range(2, 13):                                                      # frame posts
        for x in (0, 15):
            cv.put(x, y, BARK['ramp'][1] if x == 0 else BARK['ramp'][0])
    for x in range(0, 16):
        cv.put(x, 2, BARK['ramp'][2]); cv.put(x, 3, BARK['ramp'][0])
    return cv


def cart():
    """A two-wheeled hand cart: plank bed with low sides, spoked wheel, shafts to the front."""
    cv = Canvas(16, 16)
    ground_shadow(cv, 8.8, 14.0, 7.8, 1.6)
    bed = {(x, y) for x in range(1, 13) for y in range(5, 11)}
    for (x, y) in bed:
        c = WOOD['ramp'][3] if y < 7 else WOOD['ramp'][1]
        if y == 7:
            c = WOOD['ramp'][0]
        if y < 7 and (x % 4 == 0):
            c = WOOD['ramp'][2]
        cv.put(x, y, c)
    outline_shape(cv, bed, WOOD)
    for x in range(12, 16):
        cv.put(x, 9, WOOD['ramp'][2]); cv.put(x, 10, WOOD['ramp'][0])      # shafts
    wheel = ellipse_cells(5, 12, 3.2, 3.2)
    for (x, y) in wheel:
        r = math.hypot(x + .5 - 5, y + .5 - 12)
        cv.put(x, y, BARK['outline'] if r > 2.3 else BARK['ramp'][2] if (x + y) % 2 == 0 or r < 0.8 else BARK['ramp'][0])
    return cv


def storage_shed():
    """An open-fronted plank shed under a sloped roof, four bays divided by posts."""
    cv = Canvas(16, 20)
    ground_shadow(cv, 8.8, 18.2, 7.8, 1.8)
    roof = {(x, y) for y in range(2, 8) for x in range(0, 16)}
    for (x, y) in roof:
        cv.put(x, y, WOOD['ramp'][3] if y < 4 else WOOD['ramp'][2] if (x + y) % 4 else WOOD['ramp'][1])
    outline_shape(cv, roof, WOOD)
    for y in range(8, 18):
        for x in range(1, 15):
            cv.put(x, y, WOOD['outline'] if y < 10 else BARK['ramp'][0])      # deep shade inside
    for x in (1, 5, 10, 14):
        for y in range(8, 18):
            cv.put(x, y, BARK['ramp'][2] if x < 8 else BARK['ramp'][1])
    for x in range(1, 15):
        cv.put(x, 17, WOOD['ramp'][1])
    return cv


def water_wheel():
    """An undershot wheel: rim, eight paddles, hub on a timber axle frame."""
    cv = Canvas(16, 20)
    ground_shadow(cv, 8.8, 18.2, 7.6, 1.6)
    cx, cy = 8, 11
    for (x, y) in ellipse_cells(cx, cy, 7.4, 7.4, 16, 20):
        r = math.hypot(x + .5 - cx, y + .5 - cy)
        a = math.atan2(y + .5 - cy, x + .5 - cx)
        spoke = abs(((a * 4 / math.pi) + 0.5) % 1 - 0.5) < 0.16
        if r > 6.2:
            c = WOOD['ramp'][1] if spoke else WOOD['outline']                 # paddles on the rim
        elif r > 5.3:
            c = WOOD['ramp'][3] if y < cy else WOOD['ramp'][2]
        elif spoke or r < 1.4:
            c = WOOD['ramp'][2] if y < cy else WOOD['ramp'][1]
        else:
            continue
        cv.put(x, y, c)
    cv.put(cx, cy, IRON['ramp'][3]); cv.put(cx - 1, cy, IRON['ramp'][1])
    for y in range(cy, 19):
        cv.put(1, y, BARK['ramp'][1]); cv.put(14, y, BARK['ramp'][0])
    return cv


def minecart():
    """A riveted iron tub on four small wheels; sits in the middle of a rail tile."""
    cv = Canvas(16, 16)
    tub = {(x, y) for y in range(5, 12) for x in range(2 + (y > 9), 14 - (y > 9))}
    for (x, y) in tub:
        c = IRON['ramp'][3] if y == 5 else IRON['ramp'][2] if y < 8 else IRON['ramp'][1]
        if y == 6 and 3 < x < 12:
            c = IRON['outline']                                                  # inside of the tub
        if y in (8, 10) and x % 3 == 0:
            c = IRON['ramp'][3]                                                  # rivets
        cv.put(x, y, c)
    outline_shape(cv, tub, IRON)
    for x in (3, 4, 11, 12):
        cv.put(x, 12, IRON['outline']); cv.put(x, 13, IRON['ramp'][0])
    return cv


# ------------------------------------------------------------------ floor covers (16x16)

def soil_tile(seed=0):
    cv = Canvas(16, 16)
    for y in range(16):
        for x in range(16):
            row = y % 4
            c = DIRT[3] if row == 0 else DIRT[2] if row == 1 else DIRT[1] if row == 2 else DIRT[0]
            if noise(x, y, 40 + seed) > 0.9:
                c = DIRT[min(4, DIRT.index(c) + 1)]
            cv.put(x, y, c)
    return cv


def soil_sheet():
    """16 frames by field-neighbour mask (N=1 E=2 S=4 W=8): furrowed earth that runs on into
    neighbouring field tiles and gets a raised rim (lit on top, dark below) where it meets grass,
    with rounded outer corners."""
    sheet = Image.new('RGBA', (64, 64))
    for mask in range(16):
        n, e, s_, w = (mask & 1, mask & 2, mask & 4, mask & 8)
        cv = soil_tile()
        px = cv.px
        def open_side(x, y):
            return (y == 0 and not n) or (y == 15 and not s_) or (x == 0 and not w) or (x == 15 and not e)
        for y in range(16):
            for x in range(16):
                # rounded outer corners: cut where two open sides meet
                cut = ((not n and not w and x + y < 2) or (not n and not e and (15 - x) + y < 2) or
                       (not s_ and not w and x + (15 - y) < 2) or (not s_ and not e and (15 - x) + (15 - y) < 2))
                if cut:
                    px[y][x] = (0, 0, 0, 0)
                elif open_side(x, y):
                    px[y][x] = DIRT[4] if (y == 0 or x == 0) and not (y == 15 or x == 15) else DIRT[0]
                elif (y == 1 and not n) or (x == 1 and not w):
                    px[y][x] = DIRT[3]                              # lit inner lip, top/left
                elif (y == 14 and not s_) or (x == 14 and not e):
                    px[y][x] = DIRT[1]                              # shaded inner lip, bottom/right
        sheet.alpha_composite(cv.image(), ((mask % 4) * 16, (mask // 4) * 16))
    return sheet


def crop_overlay(height, ramp, head=None, seed=2):
    """Just the plants, on a transparent tile, drawn over the joined-up soil."""
    return plants(Canvas(16, 16), height, ramp, head, seed)


def wild_grain():
    """Wild grain standing in the meadow: tufts of golden stalks with seed heads, ground showing."""
    cv = Canvas(16, 16)
    r = WHEAT['ramp']
    spots = [(3, 6), (9, 4), (13, 9), (5, 13), (11, 14), (1, 10), (7, 9)]
    for i, (sx, sy) in enumerate(spots):
        for b in (-1, 0, 1):
            h = 5 + int(noise(sx, sy + b, 9) * 3)
            for k in range(h):
                x = sx + b + (b * k // 4)
                cv.put(x, sy - k, LEAF['ramp'][1] if k < 2 else r[1 + min(2, k * 3 // h)])
            x = sx + b + (b * h // 4)
            cv.put(x, sy - h, r[3]); cv.put(x, sy - h - 1, r[3] if b == 0 else r[2])
    return cv


def plants(cv, height, ramp, head=None, seed=0):
    """Rows of plants along the furrow ridges."""
    for ry in (1, 5, 9, 13):
        for x in range(1, 16, 3):
            h = height + (1 if noise(x, ry, seed) > 0.6 else 0)
            for k in range(h):
                cv.put(x, ry + 1 - k, ramp[1 + min(k, 2)])
            if height > 1:
                cv.put(x - 1, ry + 1 - h // 2, ramp[2])
            if head:
                cv.put(x, ry + 1 - h, head[3]); cv.put(x + 1, ry + 1 - h, head[2]); cv.put(x, ry - h, head[3])
    return cv


def tufts(blades, ramp, cut=False, heads=None, seed=0):
    """Clumps of tall blades standing in the tile; transparent between so the ground shows."""
    cv = Canvas(16, 16)
    spots = [(3, 6), (9, 4), (13, 9), (5, 13), (11, 14), (1, 10), (7, 9)]
    for i, (sx, sy) in enumerate(spots[:blades]):
        for b in range(-1, 2):
            h = 2 if cut else 5 + int(noise(sx, sy + b, seed) * 3)
            for k in range(h):
                x = sx + b + (b * k // 4)
                cv.put(x, sy - k, ramp[0] if k == 0 else ramp[min(3, 1 + k * 3 // h)])
            if heads and not cut and b == 0:
                cv.put(sx, sy - h, heads[0]); cv.put(sx, sy - h - 1, heads[1])
    return cv


def rail_sheet():
    """16 frames by neighbour mask: sleepers across the run, two iron rails along it."""
    sheet = Image.new('RGBA', (64, 64))
    for mask in range(16):
        cv = Canvas(16, 16)
        dirs = [d for d, bit in (('N', 1), ('E', 2), ('S', 4), ('W', 8)) if mask & bit]
        if len(dirs) <= 1:
            dirs = ['N', 'S'] if dirs and dirs[0] in 'NS' else ['E', 'W']
        for d in dirs:                                                           # sleepers first
            for k in (1, 5) if d in 'NW' else (9, 13):
                for j in range(2, 14):
                    for t in (0, 1):
                        x, y = (j, k + t) if d in 'NS' else (k + t, j)
                        cv.put(x, y, BARK['ramp'][1] if t == 0 else BARK['ramp'][0])
        for d in dirs:                                                           # then rails
            for j in range(0, 9):
                for rx in (4, 11):
                    if d == 'N':
                        p = (rx, j)
                    elif d == 'S':
                        p = (rx, 15 - j)
                    elif d == 'W':
                        p = (j, rx)
                    else:
                        p = (15 - j, rx)
                    cv.put(*p, IRON['ramp'][3] if rx == 4 else IRON['ramp'][2])
                    q = (p[0] + 1, p[1]) if d in 'NS' else (p[0], p[1] + 1)
                    cv.put(*q, IRON['ramp'][0])
        sheet.alpha_composite(cv.image(), ((mask % 4) * 16, (mask // 4) * 16))
    return with_icon(sheet, rail_icon())


def with_icon(sheet, icon):
    """Adds the 8px icon row the engine reads for a loose stack (ItemSpriteLayout.LaidIcon)."""
    out = Image.new('RGBA', (64, 72))
    out.alpha_composite(sheet, (0, 0))
    out.alpha_composite(icon.image(), (0, 64))
    return out


def rail_icon():
    """A bundle of rail lengths lashed together."""
    cv = Canvas(8, 8)
    for i, y in enumerate((2, 4, 6)):
        for x in range(0, 8 - (i % 2)):
            cv.put(x + (i % 2), y, IRON['ramp'][3]); cv.put(x + (i % 2), y + 1, IRON['ramp'][0])
    for y in range(2, 8):
        cv.put(3, y, LASHING[1])
    return cv


def belt_icon():
    """A rolled-up length of belt."""
    cv = Canvas(8, 8)
    roll = ellipse_cells(4, 4.5, 3.5, 3.3, 8, 8)
    for (x, y) in roll:
        r = math.hypot(x + .5 - 4, y + .5 - 4.5)
        cv.put(x, y, hexc('786c5a') if int(r * 1.6) % 2 else hexc('3a342e'))
    cv.put(4, 4, WOOD['ramp'][2])
    return cv


def belt_sheet():
    """Columns N E S W, rows = 4 frames: a dark belt between wooden side rails, chevrons pointing
    the way it runs, stepping 2px per frame."""
    sheet = Image.new('RGBA', (64, 64))
    belt = [hexc('3a342e'), hexc('4a433b'), hexc('7a6e5a')]
    for col, d in enumerate('NESW'):
        for fr in range(4):
            cv = Canvas(16, 16)
            for y in range(16):
                for x in range(16):
                    # build it as an east-running belt in (u along, v across), then rotate
                    u, v = x, y
                    if v in (1, 14):
                        c = WOOD['ramp'][3] if v == 1 else WOOD['ramp'][1]
                    elif v in (0, 15):
                        c = WOOD['outline']
                    else:
                        ph = (u - 2 * fr - abs(v - 7.5)) % 8
                        c = belt[2] if ph < 1.5 else belt[1] if (u + v) % 2 else belt[0]
                    if d == 'E':
                        p = (x, y)
                    elif d == 'W':
                        p = (15 - x, y)
                    elif d == 'S':
                        p = (y, x)
                    else:
                        p = (y, 15 - x)
                    cv.put(*p, c)
            sheet.alpha_composite(cv.image(), (col * 16, fr * 16))
    return with_icon(sheet, belt_icon())


# ------------------------------------------------------------------ build

TOOLS = ('stone_axe', 'bronze_axe', 'stone_hammer', 'sickle', 'hoe')


def build():
    os.makedirs(OUT, exist_ok=True)
    out = {
        'stone': stone(), 'clay': clay(), 'copper_ore': copper_ore(), 'tin_ore': tin_ore(),
        'fiber': fiber(), 'seeds': seeds(), 'rope': rope(),
        'copper_ingot': ingot(COPPER), 'tin_ingot': ingot(TIN), 'bronze_ingot': ingot(BRONZE),
        'clay_jug': jug(False), 'water_jug': jug(True), 'wheat': wheat(),
        'copper_vein': vein((hexc('2e5a46'), hexc('5f9a6a'), hexc('d08a50')), 51),
        'tin_vein': vein((hexc('1e1a1a'), hexc('4a4246'), hexc('d8dce0')), 53),
        'spent_vein': vein(None, 55, spent=True),
        'kiln': kiln(), 'forge': forge(), 'sawmill': sawmill(), 'cart': cart(), 'storage_shed': storage_shed(),
        'water_wheel': water_wheel(), 'minecart': minecart(),
        'tall_grass': tufts(7, LEAF['ramp'], seed=1), 'stubble': tufts(7, FIBER['ramp'], cut=True, seed=1),
        'reeds': tufts(6, FIBER['ramp'], heads=(BARK['ramp'][1], BARK['ramp'][0]), seed=4),
        'reeds_cut': tufts(6, FIBER['ramp'], cut=True, seed=4),
        'sprout': crop_overlay(1, LEAF['ramp']),
        'crop': crop_overlay(3, LEAF['ramp']),
        'crop_ripe': crop_overlay(4, WHEAT['ramp'], head=WHEAT['ramp']),
        'wild_grain': wild_grain(), 'grain_stubble': tufts(7, WHEAT['ramp'], cut=True, seed=9),
    }
    imgs = {k: v.image() for k, v in out.items()}
    imgs['soil'] = soil_sheet()
    imgs['rail'] = rail_sheet()
    imgs['belt'] = belt_sheet()
    for kind in TOOLS:
        imgs[kind] = carry_poses(Image.new('RGBA', (32, 108)), kind)
    for name, im in imgs.items():
        im.save(os.path.join(OUT, name + '.png'))
    return imgs


def preview(imgs, path):
    grass = (85, 117, 66, 255)
    names = list(imgs)
    cols = 10
    im = Image.new('RGBA', (cols * 36, ((len(names) + cols - 1) // cols) * 112), grass)
    for i, n in enumerate(names):
        x, y = (i % cols) * 36, (i // cols) * 112
        im.alpha_composite(imgs[n], (x + 2, y + 2))
    im.resize((im.width * 4, im.height * 4), Image.NEAREST).save(path)


if __name__ == '__main__':
    ap = argparse.ArgumentParser()
    ap.add_argument('--preview')
    a = ap.parse_args()
    imgs = build()
    if a.preview:
        os.makedirs(a.preview, exist_ok=True)
        preview(imgs, os.path.join(a.preview, 'tech.png'))
    print('wrote', ', '.join(sorted(imgs)))
