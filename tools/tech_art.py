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
    """A round grey cobble, as big as its quarter tile allows, so it never reads as flint (which
    is a small black shard with a white glint): round and grey = stone, sharp and black = flint."""
    cv = Canvas(8, 8)
    cells = ellipse_cells(4.0, 4.3, 3.9, 3.3, 8, 8)
    blob(cv, cells, ROCK, 3)
    r = ROCK['ramp']
    for (x, y) in ((3, 2), (4, 2), (2, 3)):                               # a soft lit top: rounded
        cv.put(x, y, r[-1])
    return cv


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
    """A coursed stone hearth with a glowing bed of coals, sooted above the fire, an anvil
    standing on its near corner."""
    cv = Canvas(16, 18)
    ground_shadow(cv, 8.8, 16.4, 7.8, 1.8)
    hearth = {(x, y) for x in range(1, 15) for y in range(6, 16)}
    masonry(cv, hearth, DRESSED, 31, course=3, unit=5)
    for x in range(3, 13):
        for y in (6, 7, 8):
            cv.put(x, y, EMBER[(x * 7 + y * 3) % 3 + (1 if y == 6 else 0)])
    for x in (2, 13):
        cv.put(x, 6, ROCK['ramp'][3]); cv.put(x, 7, ROCK['ramp'][2])        # the hearth's lip
    grime(cv, 33, 0.18)
    anvil = {(x, y) for x in range(9, 16) for y in (3, 4)} | {(x, 5) for x in range(11, 14)}
    for (x, y) in anvil:
        cv.put(x, y, IRON['ramp'][3] if y == 3 and x < 14 else IRON['ramp'][2] if y == 3 else IRON['ramp'][1])
    outline_shape(cv, anvil, IRON)
    cv.put(9, 3, IRON['ramp'][1])                               # the horn's tip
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






def minecart():
    """A riveted iron tub on four small wheels, dented and rust-streaked; sits in the middle of a
    rail tile."""
    cv = Canvas(16, 16)
    tub = {(x, y) for y in range(5, 12) for x in range(2 + (y > 9), 14 - (y > 9))}
    for (x, y) in tub:
        c = IRON['ramp'][3] if y == 5 else IRON['ramp'][2] if y < 8 else IRON['ramp'][1]
        if y == 6 and 3 < x < 12:
            c = IRON['outline']                                                  # inside of the tub
        if y == 7 and 3 < x < 12:
            c = IRON['ramp'][0]                                                  # the load's shadow
        if y in (8, 10) and x % 3 == 0:
            c = IRON['ramp'][3]                                                  # rivets
        cv.put(x, y, c)
    for x in range(3, 13):
        if x % 4 == 1:
            cv.put(x, 9, IRON['ramp'][0])                                        # plate seams
    outline_shape(cv, tub, IRON)
    grime(cv, 61, 0.22)
    rust_streaks(cv, [(x, 8) for x in range(3, 13) if x % 3 == 0] + [(4, 5), (10, 5)], 2)
    for x in (3, 4, 11, 12):
        cv.put(x, 12, IRON['outline']); cv.put(x, 13, IRON['ramp'][0])
    cv.put(4, 12, IRON['ramp'][1]); cv.put(12, 12, IRON['ramp'][1])            # axle bosses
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


# ------------------------------------------------------------------ tier 1-4 expansion

HIDE = pal('2e1e14', '5e4430', '7e5e40', '9c7a56', 'b4946c')
LINEN = pal('3a3830', '6a665a', '8e8a7a', 'aaa694', 'c4c0ac')
STEEL = pal('22262e', '3e444e', '5e6670', '8a929c', 'b0b8c0')
MEAT = pal('3a1414', '6e2a26', '9a4038', 'b45c50', 'c87c6c')
ROAST = pal('2e1a10', '5a3420', '7e4c2c', 'a06a3c', 'bc8a54')
BRICK = pal('2e1a14', '5a3024', '7a4430', '965a3e', 'ac7050')
COAL = (hexc('121214'), hexc('2c2c32'), hexc('7a808c'))
RUST = (hexc('3e2016'), hexc('8a4a30'), hexc('c47c56'))

# Machines are weathered like everything else in the world: a clean machine reads as a toy next to
# the bark, rock and fired clay. These passes run after a machine is drawn.
BOILER = pal('1c1f24', '2e333a', '454b53', '5e646c', '787e84', '8e9498')        # sooty plate steel
SOOT_ROCK = pal('2a2b30', '3c3e44', '50525a', '65676c', '7a7c80')     # fire-darkened masonry
PIPE = pal('2e1a12', '54301f', '7a4a30', '9a6440', 'b07a52')          # weathered copper
DRESSED = pal('33353b', '4c4f56', '62656b', '777a7f', '8c8e92')      # worked stone, a step under the boulders
GLOWS = set(EMBER) | set(WATER)


def tone(c, f):
    return (max(0, min(255, int(c[0] * f))), max(0, min(255, int(c[1] * f))), max(0, min(255, int(c[2] * f))), c[3])


def grime(cv, seed, amount=0.2, box=None):
    """Clumped dirt that dulls a surface in patches: never on glow, water or the cast shadow."""
    x0, y0, x1, y1 = box or (0, 0, cv.w, cv.h)
    for y in range(y0, y1):
        for x in range(x0, x1):
            c = cv.get(x, y)
            if c[3] < 255 or c in GLOWS:
                continue
            n = 0.65 * noise(x // 2, y // 2, seed) + 0.35 * noise(x, y, seed + 1)
            if n > 0.45:
                cv.put(x, y, tone(c, 1 - amount * (n - 0.45) / 0.55))


def soot(cv, cx, y, rise, half, strength=0.45, seed=0):
    """Soot climbing from an opening at (cx, y) up `rise` rows, widest and darkest at the opening."""
    for dy in range(rise):
        k = 1 - dy / rise
        w = half * (0.6 + 0.4 * k) + (noise(dy, 0, seed) - 0.5)
        for x in range(int(cx - w - 1), int(cx + w + 2)):
            c = cv.get(x, y - dy)
            if c[3] < 255 or c in GLOWS or abs(x + 0.5 - cx) > w:
                continue
            cv.put(x, y - dy, tone(c, 1 - strength * k * (0.7 + 0.3 * noise(x, y - dy, seed))))


def rust_streaks(cv, spots, length=3):
    """Rust run down from rivets and seams: a stained pixel under each spot, fading."""
    for (x, y) in spots:
        for dy in range(1, length + 1):
            c = cv.get(x, y + dy)
            if c[3] < 255 or c in GLOWS:
                break
            r = RUST[1] if dy == 1 else RUST[0]
            f = 0.55 if dy == 1 else 0.3
            cv.put(x, y + dy, tuple(int(c[i] * (1 - f) + r[i] * f) for i in range(3)) + (255,))


def masonry(cv, cells, p, seed, course=3, unit=5, lit=True):
    """Coursed stone: blocks a course high, staggered, each its own shade, bevel-lit top and left,
    the mortar the darkest of the ramp. Shaded across the whole shape from the top left."""
    xs = [x for x, _ in cells]; ys = [y for _, y in cells]
    bx0, bx1, by0, by1 = min(xs), max(xs) + 1, min(ys), max(ys) + 1
    n = len(p['ramp'])
    for (x, y) in cells:
        row = (y - by0) // course
        off = (row * 3) % unit
        col = (x + off) // unit
        in_row = (y - by0) % course
        in_col = (x + off) % unit
        if in_row == course - 1 or in_col == unit - 1:
            cv.put(x, y, p['ramp'][0])
            continue
        g = 0.62 - 0.5 * ((x - bx0) / max(1, bx1 - bx0) - 0.35) if lit else 0.5
        v = g + 0.22 * (noise(col, row, seed) - 0.5) + 0.06 * (noise(x, y, seed + 3) - 0.5)
        if in_row == 0 and noise(col, row, seed + 5) > 0.3:
            v += 0.1                                           # a worn top edge catches the light
        cv.put(x, y, p['ramp'][max(1, shade_index(v, n))])
    outline_shape(cv, cells, p)



ROCKP = ROCK                      # the boulders' stone
BEAST = HIDE      # its own pelt: a hide off the beast is the same browns


def beast():
    """The one animal: a stocky grazer, side-on and facing west (the engine flips it east).
    Shaggy dun coat with a dark ridge from poll to tail, a deep barrel, head on a short thick
    neck, small rounded ears, no horns or antlers -- a beast, not any one animal."""
    p = BEAST
    cv = Canvas(16, 16)
    ground_shadow(cv, 9.0, 14.6, 6.6, 1.4)
    rows = {4: (2, 3), 5: (1, 4), 6: (0, 5), 7: (0, 6), 8: (0, 6),       # head and neck
            9: (1, 15), 10: (3, 15), 11: (5, 14)}                         # barrel (from row 9 down)
    body = {(x, y) for y, (a, b) in rows.items() for x in range(a, b + 1)}
    body |= {(x, y) for y in (7, 8) for x in range(6, 15)} | {(x, 6) for x in range(7, 14)}
    body -= {(0, 7), (1, 9), (2, 9)}                                     # under the jaw
    blob(cv, body, p, 81, 0.16)
    for (x, y) in body:
        if noise(x, y, 82) > 0.82 and x > 5:
            cv.put(x, y, p['ramp'][1])                                   # tufts in the coat
    outline_shape(cv, body, p)
    for x in range(4, 14):                                               # the dark ridge along the back
        y = min(yy for (xx, yy) in body if xx == x)
        cv.put(x, y, p['outline']); cv.put(x, y + 1, p['ramp'][0])
    for x in (6, 7, 9, 10, 12, 13):                                      # shaggy fringe under the belly
        cv.put(x, 12, p['ramp'][0] if x % 3 else p['outline'])
    for x in (6, 8, 12, 14):                                             # legs, dark hooves
        for y in range(12, 15):
            cv.put(x, y, p['outline'] if y == 14 else p['ramp'][1])
    cv.put(15, 11, p['outline']); cv.put(15, 12, p['ramp'][0])          # tail tuft
    cv.put(3, 3, p['outline']); cv.put(4, 4, p['ramp'][0])               # a small round ear
    cv.put(2, 5, p['outline'])                                           # eye
    cv.put(0, 7, p['outline']); cv.put(0, 8, p['outline']); cv.put(1, 8, p['ramp'][3])   # blunt muzzle
    return cv


def pack_beast():
    """The same beast in a rope halter with a woven pannier slung over its back."""
    cv = beast()
    top = 7
    for x in range(8, 14):
        for y in range(top, top + 5):
            c = FIBER['ramp'][3] if (x + y) % 2 else FIBER['ramp'][2]
            if y == top + 4 or x in (8, 13):
                c = FIBER['outline']
            cv.put(x, y, c)
    for x in range(9, 13):
        cv.put(x, top, LASHING[0])                           # the strap over the top
    for (x, y) in ((1, 7), (2, 7), (3, 7), (4, 6), (5, 6)):
        cv.put(x, y, LASHING[1])                             # halter
    return cv


def thicket():
    """A pass choked with brush: low, dense, thorny scrub filling the tile -- darker and wider than
    any tree's crown, bare twigs poking out. An axe clears it."""
    cv = Canvas(16, 16)
    ground_shadow(cv, 8.4, 14.2, 7.8, 1.6)
    scrub = pal('17231a', '213322', '2d4529', '3b5832', '4c6a3c')
    clumps = [(4.2, 10.4, 3.6, 3.2, 101), (11.4, 10.8, 3.8, 3.0, 102), (7.8, 7.0, 4.4, 3.4, 103), (2.8, 6.4, 2.4, 2.2, 104), (13.2, 6.2, 2.4, 2.4, 105)]
    for (cx, cy, rx, ry, seed) in clumps:
        blob(cv, ellipse_cells(cx, cy, rx, ry), scrub, seed, 0.45)
    for (x, y) in ((1, 3), (2, 4), (14, 2), (13, 3), (8, 2), (8, 3), (15, 9), (0, 9), (6, 13), (10, 13)):
        cv.put(x, y, BARK['ramp'][1])                            # bare thorny twigs
    for (x, y) in ((5, 8), (10, 6), (12, 11), (3, 11), (8, 10)):
        cv.put(x, y, scrub['ramp'][-1])                          # a few lit leaves
    return cv


def rockfall():
    """A pass choked with fallen rock: several stones jammed together filling the tile, wider and
    more broken than a boulder, too heavy to lift -- a hammer breaks it up."""
    cv = Canvas(16, 16)
    ground_shadow(cv, 8.4, 14.2, 7.8, 1.6)
    rocks = [(4.6, 10.6, 3.6, 3.0, 91), (11.2, 11.0, 3.8, 2.8, 92), (8.0, 6.8, 4.2, 3.4, 93), (13.4, 6.6, 2.2, 2.2, 94), (2.6, 6.2, 2.0, 1.8, 95)]
    for (cx, cy, rx, ry, seed) in rocks:
        cells = ellipse_cells(cx, cy, rx, ry)
        blob(cv, cells, ROCKP, seed, 0.25)
    for (x, y) in ((7, 9), (8, 10), (8, 11), (12, 8), (5, 7)):
        cv.put(x, y, ROCKP['outline'])                           # cracks between the stones
    return cv


def hide():
    """A rolled pelt tied with cord: carried overhead like a log."""
    cv = Canvas(16, 16)
    ground_shadow(cv, 8.8, 14.0, 7.6, 1.6)
    roll = {(x, y) for x in range(2, 15) for y in range(7, 13)}
    blob(cv, roll, HIDE, 71, 0.25)
    for (x, y) in roll:
        if noise(x, y, 72) > 0.78:
            cv.put(x, y, HIDE['ramp'][-1])                    # fur tufts catching light
    face = ellipse_cells(3.5, 10, 2.2, 3.1)
    for (x, y) in face:
        r = math.hypot(x + .5 - 3.5, (y + .5 - 10) / 1.4)
        cv.put(x, y, HIDE['ramp'][1] if int(r * 2.2) % 2 else HIDE['ramp'][3])   # the curl of the roll
    for y in range(7, 13):
        cv.put(9, y, LASHING[1]); cv.put(12, y, LASHING[1])
    outline_shape(cv, roll | face, HIDE)
    return cv


def meat(p, seed, bone=True):
    cv = Canvas(8, 8)
    body = ellipse_cells(4.4, 4.4, 3.2, 2.6, 8, 8)
    blob(cv, body, p, seed, 0.2)
    if bone:
        for (x, y) in ((0, 2), (1, 2), (1, 3)):
            cv.put(x, y, CUT[3])
        cv.put(0, 1, CUT[2])
    return cv


def leather():
    """A folded square of tanned hide."""
    cv = Canvas(8, 8)
    sq = {(x, y) for x in range(1, 7) for y in range(2, 7)}
    blob(cv, sq, HIDE, 74, 0.1)
    for x in range(1, 7):
        cv.put(x, 4, HIDE['ramp'][1])                        # the fold
    cv.put(2, 2, HIDE['ramp'][-1])
    return cv


def cloth():
    """Woven cloth folded in a short stack, the top fold lit, edges showing the layers."""
    cv = Canvas(8, 8)
    cells = set()
    for k, y0 in enumerate((5, 3, 1)):
        for y in (y0, y0 + 1):
            for x in range(1 + (k == 2), 7 - (k == 1)):
                cells.add((x, y))
                cv.put(x, y, LINEN['ramp'][3] if y == y0 else LINEN['ramp'][1])
    outline_shape(cv, cells, LINEN)
    cv.put(3, 1, LINEN['ramp'][-1]); cv.put(4, 1, LINEN['ramp'][-1])
    return cv


def waterskin(full):
    cv = Canvas(8, 8)
    body = ellipse_cells(4, 5, 3.2 if full else 2.6, 2.6 if full else 1.8, 8, 8) | {(3, 1), (4, 1), (3, 2), (4, 2)}
    blob(cv, body, HIDE, 76, 0.1)
    cv.put(3, 1, LASHING[1]); cv.put(4, 1, LASHING[1])
    if full:
        cv.put(3, 4, WATER[2]); cv.put(2, 5, WATER[1])        # wet sheen
    return cv


def water_drop():
    cv = Canvas(8, 8)
    drop = {(4, 1), (3, 2), (4, 2), (3, 3), (4, 3), (5, 3)} | ellipse_cells(4, 5, 2.4, 2.2, 8, 8)
    for (x, y) in drop:
        cv.put(x, y, WATER[1])
    outline_shape(cv, drop, dict(outline=WATER[0], ramp=WATER))
    cv.put(3, 4, WATER[2])
    return cv


def coal():
    cv = Canvas(8, 8)
    body = ellipse_cells(4, 4.8, 3.2, 2.6, 8, 8)
    for (x, y) in body:
        cv.put(x, y, COAL[1] if (x + y) % 3 else COAL[0])
    outline_shape(cv, body, dict(outline=COAL[0], ramp=[COAL[0]]))
    cv.put(3, 3, COAL[2]); cv.put(5, 5, COAL[2])              # glassy facets
    return cv


def iron_ore():
    return pebble(ROCK, 9, {(3, 3): RUST[1], (4, 4): RUST[2], (5, 5): RUST[1], (2, 5): RUST[0]})


def hut_kit():
    """Poles and a rolled cloth cover lashed into one load."""
    cv = Canvas(16, 16)
    ground_shadow(cv, 8.8, 14.0, 7.6, 1.6)
    for k, y in enumerate((8, 10, 12)):
        for x in range(1, 16):
            cv.put(x, y, WOOD['ramp'][3] if k == 0 else WOOD['ramp'][2]); cv.put(x, y + 1, WOOD['ramp'][0])
    roll = {(x, y) for x in range(3, 13) for y in range(5, 9)}
    for (x, y) in roll:
        cv.put(x, y, LINEN['ramp'][3] if y == 5 else LINEN['ramp'][2])
    outline_shape(cv, roll, LINEN)
    for y in range(5, 14):
        cv.put(5, y, LASHING[1]); cv.put(11, y, LASHING[1])
    return cv






def loom():
    """An upright frame loom: two posts, a beam, warp threads, woven cloth rolled at the bottom."""
    cv = Canvas(16, 20)
    ground_shadow(cv, 8.8, 18.2, 7.8, 1.8)
    for y in range(2, 18):
        cv.put(1, y, BARK['ramp'][2]); cv.put(2, y, BARK['ramp'][0])
        cv.put(13, y, BARK['ramp'][2]); cv.put(14, y, BARK['ramp'][0])
    for x in range(1, 15):
        cv.put(x, 2, WOOD['ramp'][3]); cv.put(x, 3, WOOD['ramp'][1])
    for x in range(3, 13):
        for y in range(4, 10):
            if x % 2 == 1:
                cv.put(x, y, FIBER['ramp'][3])               # warp
    for x in range(3, 13):
        for y in range(10, 14):
            cv.put(x, y, LINEN['ramp'][3] if (x + y) % 2 else LINEN['ramp'][2])   # woven
        cv.put(x, 14, LINEN['ramp'][1]); cv.put(x, 15, LINEN['outline'])
    for x in range(3, 13):
        cv.put(x, 9, WOOD['ramp'][2])                        # the beater bar
    return cv






def net_sheet(kind):
    """128x72: 16 mask frames dry/still (left 64) and wet/turning (right 64), icon row below.
    pipe: a copper run with collars at joints; wet shows water through slots along the top.
    shaft: an iron rod on low timber bearings; turning shows the light flick along it."""
    sheet = Image.new('RGBA', (128, 72))
    for live in (0, 1):
        for mask in range(16):
            cv = Canvas(16, 16)
            dirs = [d for d, bit in (('N', 1), ('E', 2), ('S', 4), ('W', 8)) if mask & bit]
            if len(dirs) <= 1:
                dirs = ['N', 'S'] if dirs and dirs[0] in 'NS' else ['E', 'W']
            for d in dirs:
                for j in range(0, 9):
                    for t in range(4 if kind == 'pipe' else 2):
                        o = 6 + t if kind == 'pipe' else 7 + t
                        x, y = {'N': (o, j), 'S': (o, 15 - j), 'W': (j, o), 'E': (15 - j, o)}[d]
                        if kind == 'pipe':
                            ramp = PIPE['ramp']
                            c = [ramp[3], ramp[2], ramp[1], PIPE['outline']][t]
                            if live and t == 1 and j % 3 == 1:
                                c = WATER[2]
                        else:
                            c = IRON['ramp'][3] if t == 0 else IRON['ramp'][0]
                            if live and t == 0 and j % 3 == 0:
                                c = IRON['ramp'][1]
                        cv.put(x, y, c)
            if kind == 'pipe':
                for x in range(5, 11):
                    for y in range(5, 11):
                        cv.put(x, y, PIPE['ramp'][3] if y == 5 else PIPE['ramp'][2] if y < 9 else PIPE['ramp'][1])
                outline_shape(cv, {(x, y) for x in range(5, 11) for y in range(5, 11)}, PIPE)
                for (bx, by) in ((6, 6), (9, 6), (6, 9), (9, 9)):
                    cv.put(bx, by, IRON['ramp'][2] if by == 6 else IRON['ramp'][1])     # the joint's bolts
            else:
                for (bx, by) in ((6, 6), (6, 7), (9, 6), (9, 7), (6, 8), (9, 8)):
                    cv.put(bx, by, WOOD['ramp'][2])
                for x in range(6, 10):
                    cv.put(x, 9, WOOD['ramp'][0])
            sheet.alpha_composite(cv.image(), (live * 64 + (mask % 4) * 16, (mask // 4) * 16))
    icon = Canvas(8, 8)
    for i, y in enumerate((2, 5)):
        for x in range(0, 8):
            if kind == 'pipe':
                icon.put(x, y, PIPE['ramp'][3]); icon.put(x, y + 1, PIPE['ramp'][1])
            else:
                icon.put(x, y, IRON['ramp'][3]); icon.put(x, y + 1, IRON['ramp'][0])
    for y in range(2, 8):
        icon.put(3, y, LASHING[1])
    sheet.alpha_composite(icon.image(), (0, 64))
    return sheet



# ------------------------------------------------------------------ big structures and their kits
# Anything you can't carry whole stands on more than one tile (2x1 or 2x2; the engine anchors it at
# its bottom-left tile). Each sprite is footprint-wide and as tall as the footprint plus whatever
# rises above it. To move one you PACK UP into a one-tile kit, drawn below as a lashed load.

def log_course(cv, x0, x1, y, seed):
    """One log of a wall, two px tall: lit top, dark underside, a cut end at each side."""
    for x in range(x0, x1 + 1):
        n = noise(x, y, seed)
        cv.put(x, y, BARK['ramp'][3] if n > .72 else BARK['ramp'][2])
        cv.put(x, y + 1, BARK['ramp'][1] if n > .35 else BARK['ramp'][0])
    for xx in (x0, x1):
        cv.put(xx, y, CUT[2]); cv.put(xx, y + 1, CUT[0])


def post(cv, x, y0, y1, lit=True):
    for y in range(y0, y1 + 1):
        cv.put(x, y, BARK['ramp'][2] if lit else BARK['ramp'][0])
        cv.put(x + 1, y, BARK['ramp'][1] if lit else BARK['outline'])


def hut():
    """2x2. A low log-walled lodge under a stitched cloth roof, poles crossed at both ridge ends."""
    cv = Canvas(32, 40)
    ground_shadow(cv, 16.5, 38.4, 16, 2)
    wall = {(x, y) for x in range(2, 30) for y in range(26, 38)}
    for y in range(26, 38, 2):
        log_course(cv, 2, 29, y, 101 + y)
    outline_shape(cv, wall, BARK)
    roof = set()
    for y in range(8, 27):
        k = (y - 8) * 7 / 18
        for x in range(int(6 - k), int(26 + k + 0.999)):
            roof.add((x, y))
    for (x, y) in roof:
        v = 3 if y < 12 else 2 if y < 20 else 1
        c = LINEN['ramp'][v]
        if (y - 8) % 5 == 4:
            c = LINEN['ramp'][v - 1]                          # seams across the cover
        if (x - 3) % 9 == 0 and y > 9:
            c = LINEN['ramp'][max(0, v - 1)]                  # stitched panels
        cv.put(x, y, c)
    for x in range(7, 25):
        cv.put(x, 8, LINEN['ramp'][-1])                       # the ridge catches the light
    back = {(x, y) for x in range(8, 24) for y in (6, 7)}
    for (x, y) in back:
        cv.put(x, y, LINEN['ramp'][1])
    outline_shape(cv, roof | back, LINEN)
    for x in range(1, 31):
        cv.put(x, 26, LINEN['outline'])                       # eave shadow on the wall
    for (x, y) in ((15, 11), (16, 11), (15, 12), (16, 12)):
        cv.put(x, y, LINEN['outline'])                        # smoke hole
    for (dx, dy) in ((0, 0), (-1, -1), (-2, -2), (1, -1), (2, -2)):
        cv.put(7 + dx, 7 + dy, BARK['ramp'][2]); cv.put(24 - dx, 7 + dy, BARK['ramp'][2])
    door = {(x, y) for x in range(13, 19) for y in range(29, 38) if not (y == 29 and x in (13, 18))}
    for (x, y) in door:
        cv.put(x, y, WOOD['outline'] if x > 14 else LINEN['ramp'][2] if y < 36 else LINEN['ramp'][1])
    for x in range(12, 20):
        cv.put(x, 37, WOOD['ramp'][1])                        # threshold
    post(cv, 2, 24, 37); post(cv, 28, 24, 37, lit=False)
    return cv


def storage_shed():
    """2x2. A plank-roofed open shed, three bays of shelving behind four posts."""
    cv = Canvas(32, 40)
    ground_shadow(cv, 16.5, 38.4, 16, 2)
    inside = {(x, y) for x in range(2, 30) for y in range(20, 38)}
    for (x, y) in inside:
        cv.put(x, y, WOOD['outline'] if y < 24 else BARK['ramp'][0])
    for y in (27, 32):
        for x in range(2, 30):
            cv.put(x, y, WOOD['ramp'][1]); cv.put(x, y + 1, WOOD['outline'])   # shelves
    for x in range(2, 30):
        cv.put(x, 37, WOOD['ramp'][1])
    roof = {(x, y) for x in range(0, 32) for y in range(5, 21)}
    for (x, y) in roof:
        strip = (x // 4) % 2
        v = 4 if y < 8 else 3 if y < 14 else 2
        c = WOOD['ramp'][v - strip]
        if x % 4 == 3:
            c = WOOD['ramp'][max(0, v - 2)]                   # gaps between the roof planks
        if y == 20:
            c = WOOD['ramp'][0]
        cv.put(x, y, c)
    outline_shape(cv, roof, WOOD)
    for x in (2, 11, 20, 28):
        post(cv, x, 21, 37, lit=x < 16)
    return cv


def blast_furnace():
    """2x2. A tapering tower of fire-blackened coursed stone on a broad plinth, held in rusted iron
    bands, sooted from the throat down; molten iron runs from the tap hole along a channel to a
    mould."""
    cv = Canvas(32, 48)
    ground_shadow(cv, 16.5, 46.4, 16, 2)
    base = {(x, y) for x in range(1, 31) for y in range(33, 46)}
    masonry(cv, base, DRESSED, 93, course=3, unit=6)
    tower = set()
    for y in range(3, 34):
        half = 6 + (y - 3) * 8 // 30
        for x in range(16 - half, 16 + half):
            tower.add((x, y))
    masonry(cv, tower, SOOT_ROCK, 91, course=3, unit=5)
    for y in (12, 23):
        half = 6 + (y - 3) * 8 // 30
        band = [(x, y) for x in range(16 - half, 16 + half)]
        for (x, _) in band:
            cv.put(x, y, IRON['ramp'][2] if x < 13 else IRON['ramp'][1])
            cv.put(x, y + 1, IRON['ramp'][0])
        cv.put(16 - half, y, IRON['outline']); cv.put(15 + half, y, IRON['outline'])
        rust_streaks(cv, [(x, y + 1) for x in range(16 - half + 1, 15 + half) if noise(x, y, 7) > 0.62], 3)
    for x in range(11, 21):
        cv.put(x, 3, EMBER[1] if x % 2 else EMBER[0])          # glow at the throat
        cv.put(x, 2, SOOT_ROCK['outline'])
    soot(cv, 16, 9, 7, 6, 0.4, 5)                                # the throat smokes down its own face
    for x in range(16 - 5, 16 + 5):
        if noise(x, 1, 9) > 0.5:
            for y in range(4, 4 + int(3 + 6 * noise(x, 2, 9))):
                c = cv.get(x, y)
                if c[3] == 255 and c not in GLOWS:
                    cv.put(x, y, tone(c, 0.8))                   # soot runs
    mouth = {(x, y) for x in range(12, 18) for y in range(36, 43) if not (y == 36 and x in (12, 17))}
    for (x, y) in mouth:
        cv.put(x, y, EMBER[2] if y > 39 else EMBER[1])
    for x in range(12, 18):
        cv.put(x, 35, SOOT_ROCK['ramp'][3] if x < 15 else SOOT_ROCK['ramp'][2])   # the arch stone
    soot(cv, 15, 35, 6, 3, 0.45, 6)
    for x in range(17, 26):
        cv.put(x, 42, EMBER[3] if x % 3 else EMBER[2]); cv.put(x, 43, EMBER[1])
    for x in range(17, 26):
        cv.put(x, 44, ROCK['ramp'][0])                           # the channel's lip
    mould = {(x, y) for x in range(25, 30) for y in range(40, 45)}
    for (x, y) in mould:
        cv.put(x, y, IRON['ramp'][1])
    outline_shape(cv, mould, IRON)
    for x in range(26, 29):
        cv.put(x, 41, EMBER[2])
    grime(cv, 95, 0.2)
    return cv


def water_wheel():
    """2x1. A big undershot wheel between two posts: rim, eight spokes, paddles round the rim."""
    cv = Canvas(32, 28)
    ground_shadow(cv, 16.5, 26.4, 15.6, 1.6)
    cx, cy, R = 16, 13, 12.4
    for y in range(cy - 1, cy + 1):
        for x in range(1, 31):
            cv.put(x, y, BARK['ramp'][1] if y < cy else BARK['ramp'][0])       # axle beam
    for (x, y) in ellipse_cells(cx, cy, R, R, 32, 28):
        r = math.hypot(x + .5 - cx, y + .5 - cy)
        a = math.atan2(y + .5 - cy, x + .5 - cx)
        spoke = abs(((a * 4 / math.pi) + 0.5) % 1 - 0.5) < 0.09
        paddle = abs(((a * 8 / math.pi) + 0.5) % 1 - 0.5) < 0.2
        if r > R - 1.6:
            if paddle:
                c = WOOD['ramp'][2] if y < cy else WOOD['ramp'][1]
            else:
                continue
        elif r > R - 3:
            c = WOOD['ramp'][3] if y < cy - 3 else WOOD['ramp'][2] if y < cy + 4 else WOOD['ramp'][1]
            if r > R - 2.2:
                c = WOOD['outline'] if y > cy else WOOD['ramp'][1]
        elif spoke or r < 2:
            c = WOOD['ramp'][2] if y < cy else WOOD['ramp'][1]
        else:
            continue
        cv.put(x, y, c)
    for (x, y) in ((cx - 1, cy - 1), (cx, cy - 1), (cx - 1, cy), (cx, cy)):
        cv.put(x, y, IRON['ramp'][3] if y < cy else IRON['ramp'][1])
    post(cv, 1, cy - 2, 26); post(cv, 29, cy - 2, 26, lit=False)
    return cv


def sawmill():
    """2x1. A long timber bed: a log runs in from the left to the blade, boards stack up on the right."""
    cv = Canvas(32, 22)
    ground_shadow(cv, 16.5, 20.4, 15.8, 1.6)
    bed = {(x, y) for x in range(0, 32) for y in range(14, 20)}
    for (x, y) in bed:
        cv.put(x, y, WOOD['ramp'][3] if y == 14 else WOOD['ramp'][1] if y < 18 else WOOD['ramp'][0])
        if y > 14 and x % 8 == 0:
            cv.put(x, y, WOOD['ramp'][0])
    outline_shape(cv, bed, WOOD)
    for x in range(2, 12):                                   # the log on its way in
        for y in range(10, 14):
            cv.put(x, y, BARK['ramp'][3] if y == 10 else BARK['ramp'][2] if y < 12 else BARK['ramp'][1])
    for y in range(10, 14):
        cv.put(11, y, CUT[3] if y < 12 else CUT[1])
    for k, y in enumerate((12, 10)):                         # sawn boards out the other side
        for x in range(21, 30 - k):
            cv.put(x, y, WOOD['ramp'][4] if (x + k) % 5 else WOOD['ramp'][3]); cv.put(x, y + 1, WOOD['ramp'][1])
    cx, cy, R = 16, 9, 6
    for (x, y) in ellipse_cells(cx, cy, R, R, 32, 22):
        a = math.atan2(y + .5 - cy, x + .5 - cx)
        r = math.hypot(x + .5 - cx, y + .5 - cy)
        c = BRONZE['ramp'][3] if r < 1.5 else BRONZE['ramp'][2] if (a * 4 / math.pi) % 2 < 1 else BRONZE['ramp'][1]
        if r > R - 0.9:
            c = BRONZE['ramp'][0] if (int(a * 10 / math.pi)) % 2 else BRONZE['ramp'][3]   # teeth
        cv.put(x, y, c)
    for y in range(1, 14):
        cv.put(0, y, BARK['ramp'][2]); cv.put(1, y, BARK['ramp'][1])
        cv.put(30, y, BARK['ramp'][1]); cv.put(31, y, BARK['ramp'][0])
    for x in range(0, 32):
        cv.put(x, 1, BARK['ramp'][3] if x < 16 else BARK['ramp'][2]); cv.put(x, 2, BARK['ramp'][0])
    return cv


def tannery():
    """2x1. A hide laced on a pole frame, beside a water vat and a vat of dark tan liquor."""
    cv = Canvas(32, 22)
    ground_shadow(cv, 16.5, 20.4, 15.8, 1.6)
    for y in range(2, 20):
        cv.put(1, y, BARK['ramp'][2]); cv.put(12, y, BARK['ramp'][1])
    for x in range(1, 13):
        cv.put(x, 2, BARK['ramp'][2]); cv.put(x, 15, BARK['ramp'][1])
    pelt = {(x, y) for x in range(2, 12) for y in range(3, 15) if not ((x in (2, 11)) and y in (3, 14))}
    blob(cv, pelt, HIDE, 81, 0.15)
    for (x, y) in ((2, 5), (11, 5), (2, 9), (11, 9), (2, 13), (11, 13), (6, 3), (6, 14)):
        cv.put(x, y, LASHING[0])
    for x0, top in ((14, (WATER[1], WATER[0])), (23, (BARK['ramp'][1], BARK['outline']))):
        tub = {(x, y) for x in range(x0, x0 + 8) for y in range(10, 20)}
        for (x, y) in tub:
            cv.put(x, y, WOOD['ramp'][2] if x % 2 else WOOD['ramp'][1])
        for x in range(x0 + 1, x0 + 7):
            cv.put(x, 10, top[0]); cv.put(x, 11, top[1])
        for x in range(x0, x0 + 8):
            cv.put(x, 13, IRON['ramp'][2]); cv.put(x, 17, IRON['ramp'][1])
        outline_shape(cv, tub, WOOD)
    for k in range(7):                                       # a paddle left in the liquor
        cv.put(28 - k // 2, 4 + k, WOOD['ramp'][3])
    return cv


def steam_engine():
    """2x1. A riveted plate boiler lying on a brick firebox, a banded chimney at the back, the
    piston driving a heavy flywheel on the right. Sooted, oiled and rust-streaked."""
    cv = Canvas(32, 26)
    ground_shadow(cv, 16.5, 24.4, 15.8, 1.6)
    # Flywheel first: the cylinder and its rod stand in front of it.
    cx, cy, R = 25.5, 17.5, 6.2
    for (x, y) in ellipse_cells(cx, cy, R, R, 32, 26):
        dx, dy = x + .5 - cx, y + .5 - cy
        r = math.hypot(dx, dy)
        lit = -(dx * LIGHT[0] + dy * LIGHT[1]) / max(r, 0.01)
        if r > R - 0.9:
            cv.put(x, y, IRON['outline'])
        elif r > R - 2.6:
            cv.put(x, y, IRON['ramp'][3] if lit > 0.45 else IRON['ramp'][2] if lit > -0.2 else IRON['ramp'][1])
        elif r < 1.7:
            cv.put(x, y, IRON['ramp'][3] if dx + dy < -0.5 else IRON['ramp'][1])     # the hub
    for k in range(6):                                           # six spokes, straight from hub to rim
        a = math.pi / 6 + k * math.pi / 3
        for t in range(4):
            r = 1.6 + t * (R - 4.0) / 3
            x, y = int(cx + r * math.cos(a)), int(cy + r * math.sin(a))
            cv.put(x, y, IRON['ramp'][2] if math.cos(a) * LIGHT[0] + math.sin(a) * LIGHT[1] > 0 else IRON['ramp'][1])

    box = {(x, y) for x in range(1, 18) for y in range(17, 25)}
    for (x, y) in box:
        c = BRICK['ramp'][2] if (x + (y // 2) * 2) % 4 else BRICK['ramp'][1]
        if y % 2 == 1:
            c = BRICK['ramp'][0]
        cv.put(x, y, c)
    outline_shape(cv, box, BRICK)
    door = {(x, y) for x in range(6, 12) for y in range(19, 24) if not (y == 19 and x in (6, 11))}
    for (x, y) in door:
        cv.put(x, y, EMBER[3] if y == 23 and 7 < x < 10 else EMBER[2] if y > 21 else EMBER[1] if y > 20 else EMBER[0])
    for x in range(5, 13):
        cv.put(x, 18, IRON['ramp'][1] if 5 < x < 12 else IRON['outline'])          # the door's iron frame
    stack = {(x, y) for x in range(2, 6) for y in range(1, 10)} | {(x, 0) for x in range(1, 7)}
    for (x, y) in stack:
        cv.put(x, y, BOILER['ramp'][3] if x == 2 else BOILER['ramp'][2] if x == 3 else BOILER['ramp'][1])
    for y in (3, 6):
        for x in range(2, 6):
            cv.put(x, y, BOILER['ramp'][0])                                         # bands
    outline_shape(cv, stack, BOILER)
    boiler = {(x, y) for x in range(2, 18) for y in range(9, 17) if not ((x in (2, 17)) and y in (9, 16))}
    for (x, y) in boiler:
        c = BOILER['ramp'][4] if y == 10 and x < 10 else BOILER['ramp'][3] if y < 12 else BOILER['ramp'][2] if y < 15 else BOILER['ramp'][1]
        if x in (7, 12):
            c = BOILER['ramp'][0]                                                   # plate seams
        cv.put(x, y, c)
    for y in range(10, 16):
        cv.put(16, y, BOILER['ramp'][1])                                            # the end plate, in shade
    rivets = [(x, y) for x in (6, 8, 11, 13) for y in (11, 13, 15)]
    for (x, y) in rivets:
        cv.put(x, y, BOILER['ramp'][4] if y < 13 else BOILER['ramp'][3])
    outline_shape(cv, boiler, BOILER)
    dome = {(x, y) for x in range(13, 17) for y in range(6, 9)} - {(13, 6), (16, 6)}
    for (x, y) in dome:
        cv.put(x, y, BRONZE['ramp'][3] if x < 15 and y < 8 else BRONZE['ramp'][2] if y < 8 else BRONZE['ramp'][1])
    outline_shape(cv, dome, BRONZE)
    cyl = {(x, y) for x in range(17, 21) for y in range(12, 17)}
    for (x, y) in cyl:
        cv.put(x, y, IRON['ramp'][3] if y == 12 else IRON['ramp'][2] if y < 15 else IRON['ramp'][1])
    for y in range(12, 17):
        cv.put(19, y, IRON['ramp'][0])                                              # the gland
    outline_shape(cv, cyl, IRON)
    for x in range(21, 27):
        cv.put(x, 14, BOILER['ramp'][4]); cv.put(x, 15, IRON['ramp'][0])         # piston rod to the crank
    cv.put(26, 15, IRON['ramp'][3])
    grime(cv, 103, 0.22)
    soot(cv, 3.5, 4, 5, 2.5, 0.5, 4)                             # the stack's mouth
    soot(cv, 9, 17, 5, 3, 0.35, 8)                               # above the fire door
    rust_streaks(cv, [(x, y) for (x, y) in rivets if noise(x, y, 11) > 0.4] + [(7, 15), (12, 15)], 2)
    return cv


def kit_bed(cv):
    ground_shadow(cv, 8.8, 14.2, 7.6, 1.6)
    for k, y in enumerate((11, 13)):
        for x in range(1, 16):
            cv.put(x, y, WOOD['ramp'][3] if k == 0 else WOOD['ramp'][2]); cv.put(x, y + 1, WOOD['ramp'][0])
        cv.put(1, y, CUT[2]); cv.put(15, y, CUT[2])


def lash(cv, xs, y0, y1):
    for x in xs:
        for y in range(y0, y1 + 1):
            cv.put(x, y, LASHING[1] if y % 2 else LASHING[0])


def shed_kit():
    """Roof planks and a bundle of shingles, lashed."""
    cv = Canvas(16, 16)
    kit_bed(cv)
    sh = {(x, y) for x in range(2, 14) for y in range(5, 11)}
    for (x, y) in sh:
        cv.put(x, y, WOOD['ramp'][4] if (x + y) % 4 == 0 else WOOD['ramp'][3] if y < 8 else WOOD['ramp'][2])
    outline_shape(cv, sh, WOOD)
    lash(cv, (5, 10), 5, 14)
    return cv


def wheel_kit():
    """A rim segment with its paddles, standing on lashed planks."""
    cv = Canvas(16, 16)
    kit_bed(cv)
    cx, cy = 8, 12
    for (x, y) in ellipse_cells(cx, cy, 7, 7, 16, 16):
        if y > 10:
            continue
        r = math.hypot(x + .5 - cx, y + .5 - cy)
        a = math.atan2(y + .5 - cy, x + .5 - cx)
        if r > 5.8:
            if abs(((a * 8 / math.pi) + 0.5) % 1 - 0.5) < 0.22:
                cv.put(x, y, WOOD['ramp'][2])
        elif r > 4.2:
            cv.put(x, y, WOOD['ramp'][3] if y < 7 else WOOD['ramp'][2])
        elif r > 3.4:
            cv.put(x, y, WOOD['outline'])
    lash(cv, (4, 12), 10, 14)
    return cv


def sawmill_kit():
    """A crate with the saw blade leaning on its front."""
    cv = Canvas(16, 16)
    ground_shadow(cv, 8.8, 14.2, 7.6, 1.6)
    crate = {(x, y) for x in range(1, 15) for y in range(5, 14)}
    for (x, y) in crate:
        c = WOOD['ramp'][3] if y == 5 else WOOD['ramp'][2] if y < 9 else WOOD['ramp'][1]
        if x in (1, 14) or y in (5, 13):
            c = WOOD['ramp'][0] if y > 5 else WOOD['ramp'][4]
        cv.put(x, y, c)
    outline_shape(cv, crate, WOOD)
    cx, cy = 9, 10
    for (x, y) in ellipse_cells(cx, cy, 4, 4, 16, 16):
        a = math.atan2(y + .5 - cy, x + .5 - cx)
        r = math.hypot(x + .5 - cx, y + .5 - cy)
        c = BRONZE['ramp'][3] if r < 1 else BRONZE['ramp'][2] if y < cy else BRONZE['ramp'][1]
        if r > 3.2:
            c = BRONZE['ramp'][0] if int(a * 8 / math.pi) % 2 else BRONZE['ramp'][3]
        cv.put(x, y, c)
    return cv


def tannery_kit():
    """A knocked-down vat: staves bound in their hoops, a folded hide on top."""
    cv = Canvas(16, 16)
    ground_shadow(cv, 8.8, 14.2, 7.0, 1.6)
    vat = {(x, y) for x in range(3, 13) for y in range(6, 15)}
    for (x, y) in vat:
        cv.put(x, y, WOOD['ramp'][3] if x % 2 and x < 8 else WOOD['ramp'][2] if x % 2 else WOOD['ramp'][1])
    for x in range(3, 13):
        cv.put(x, 8, IRON['ramp'][2]); cv.put(x, 12, IRON['ramp'][1])
    outline_shape(cv, vat, WOOD)
    pelt = {(x, y) for x in range(2, 14) for y in range(3, 7) if not (y == 3 and x in (2, 13))}
    blob(cv, pelt, HIDE, 83, 0.15)
    return cv


def engine_kit():
    """The boiler drum lying on a timber skid, strapped down."""
    cv = Canvas(16, 16)
    ground_shadow(cv, 8.8, 14.2, 7.6, 1.6)
    for x in range(1, 16):
        cv.put(x, 12, WOOD['ramp'][3]); cv.put(x, 13, WOOD['ramp'][1]); cv.put(x, 14, WOOD['ramp'][0])
    drum = {(x, y) for x in range(2, 14) for y in range(4, 12) if not ((x in (2, 13)) and y in (4, 11))}
    for (x, y) in drum:
        c = BOILER['ramp'][4] if y == 5 and x < 9 else BOILER['ramp'][3] if y < 7 else BOILER['ramp'][2] if y < 10 else BOILER['ramp'][1]
        if x == 5:
            c = BOILER['ramp'][0]                                                   # a plate seam
        cv.put(x, y, c)
    for y in (6, 8, 10):
        cv.put(4, y, BOILER['ramp'][4] if y < 8 else BOILER['ramp'][3])              # rivets
    outline_shape(cv, drum, BOILER)
    for y in range(4, 12):
        cv.put(13, y, BOILER['ramp'][1] if y > 5 else BOILER['ramp'][2])            # end cap
    grime(cv, 111, 0.2)
    rust_streaks(cv, [(4, 6), (4, 8)], 2)
    lash(cv, (7, 11), 4, 12)
    return cv


def furnace_kit():
    """A pallet of fire-bricks, banded with iron."""
    cv = Canvas(16, 16)
    ground_shadow(cv, 8.8, 14.2, 7.6, 1.6)
    for x in range(1, 16):
        cv.put(x, 13, WOOD['ramp'][2]); cv.put(x, 14, WOOD['ramp'][0])
    bricks = {(x, y) for x in range(2, 15) for y in range(4, 13)}
    for (x, y) in bricks:
        c = BRICK['ramp'][3] if y == 4 else BRICK['ramp'][2] if (x + (y // 2) * 3) % 6 else BRICK['ramp'][1]
        if y % 2 == 0 and y > 4:
            c = BRICK['ramp'][0]                              # mortar courses
        cv.put(x, y, c)
    outline_shape(cv, bricks, BRICK)
    for y in range(4, 13):
        cv.put(5, y, IRON['ramp'][2]); cv.put(11, y, IRON['ramp'][1])
    return cv


# ------------------------------------------------------------------ build

TOOLS = ('stone_axe', 'bronze_axe', 'stone_hammer', 'sickle', 'hoe', 'steel_axe', 'bronze_pick', 'steel_pick')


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
        'beast': beast(), 'pack_beast': pack_beast(), 'rockfall': rockfall(), 'thicket': thicket(), 'hide': hide(),
        'raw_meat': meat(MEAT, 77), 'roast_meat': meat(ROAST, 78), 'leather': leather(), 'cloth': cloth(),
        'waterskin': waterskin(False), 'waterskin_full': waterskin(True), 'water': water_drop(),
        'coal': coal(), 'iron_ore': iron_ore(), 'iron_ingot': ingot(IRON), 'steel_ingot': ingot(STEEL),
        'coal_seam': vein(COAL, 57), 'iron_vein': vein(RUST, 59),
        'hut_kit': hut_kit(), 'hut': hut(), 'tannery': tannery(), 'loom': loom(),
        'shed_kit': shed_kit(), 'wheel_kit': wheel_kit(), 'sawmill_kit': sawmill_kit(),
        'tannery_kit': tannery_kit(), 'engine_kit': engine_kit(), 'furnace_kit': furnace_kit(),
        'steam_engine': steam_engine(), 'blast_furnace': blast_furnace(),
    }
    imgs = {k: v.image() for k, v in out.items()}
    imgs['soil'] = soil_sheet()
    imgs['rail'] = rail_sheet()
    imgs['belt'] = belt_sheet()
    imgs['pipe'] = net_sheet('pipe')
    imgs['shaft'] = net_sheet('shaft')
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
