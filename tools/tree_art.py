#!/usr/bin/env python3
"""Draws the blend-style trees and stump for No Pockets. Every pixel comes from this code.

    python3 tools/tree_art.py                  # writes TileGame/Content/objects/blend/*.png
    python3 tools/tree_art.py --preview DIR    # also writes an enlarged preview on grass

A tree is 16x32: one cell wide, two tall. The bottom cell holds the trunk and is the one that
blocks; the canopy overhangs the cell above, and the game's Y-sort draws it over anything behind.

Handheld-era conventions used here (conventions, not copied art), tuned toward survival-game
woods: muted greens, ragged uneven crowns with shadowy pockets and limbs showing low down,
furrowed bark and root nubs. The canopy is a cluster of leaf masses, each lit from the top left; a clump in front throws a dark crescent onto the
clump behind it, which gives the tiers; a dark coloured outline (never black) that lightens on
the lit side; a hue-shifted ramp (shadows cooler, highlights warmer); a soft cast shadow.
"""
import argparse
import math
import os
import random

from PIL import Image

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(ROOT, 'TileGame', 'Content', 'objects', 'blend')
W, H = 16, 32
LIGHT = (-0.55, -0.83)      # direction the light comes from: top left


def hexc(s):
    return tuple(int(s[i:i + 2], 16) for i in (0, 2, 4)) + (255,)


# dark .. light. The outline sits below the darkest fill. Muted, slightly grey forest greens:
# survival-game woods, not a storybook.
BROADLEAF = dict(outline=hexc('172619'), ramp=[hexc('223a26'), hexc('2f4c2d'), hexc('406236'),
                                               hexc('567a40'), hexc('738f4f')])
BROADLEAF_YOUNG = dict(outline=hexc('1d2b1c'), ramp=[hexc('2b4429'), hexc('3a5830'), hexc('4e6e38'),
                                                     hexc('668643'), hexc('849c55')])
PINE = dict(outline=hexc('111e1b'), ramp=[hexc('182d27'), hexc('203c33'), hexc('2b4d3e'),
                                          hexc('3b6049'), hexc('527555')])
BARK = dict(outline=hexc('281b16'), ramp=[hexc('3f2e24'), hexc('55402f'), hexc('6d533d'),
                                          hexc('86694d')])
CUT = [hexc('7a5a3c'), hexc('9a7a54'), hexc('b49770'), hexc('c8ad86')]   # fresh-cut face, dark .. light
# Sawn and worked wood (boards, the table, tool handles): between the bark and the cut face, so
# every wooden thing in the game reads as the same timber. Other art scripts import these.
WOOD = dict(outline=hexc('2e2018'), ramp=[hexc('4a3626'), hexc('634a34'), hexc('7c6044'),
                                          hexc('957a58'), hexc('ab9270')])
LASHING = (hexc('b49770'), hexc('7c6044'))
SHADOW = (18, 52, 30, 92)


def noise(x, y, seed):
    h = (x * 374761393 + y * 668265263 + seed * 2147483647) & 0xFFFFFFFF
    h = ((h ^ (h >> 13)) * 1274126177) & 0xFFFFFFFF
    return ((h ^ (h >> 16)) & 0xFFFF) / 65535.0


def shade_index(v, n):
    return max(0, min(n - 1, int(v * n)))


class Canvas:
    def __init__(self, w=W, h=H):
        self.w, self.h = w, h
        self.px = [[(0, 0, 0, 0)] * w for _ in range(h)]

    def put(self, x, y, c):
        if 0 <= x < self.w and 0 <= y < self.h:
            self.px[y][x] = c

    def get(self, x, y):
        return self.px[y][x] if 0 <= x < self.w and 0 <= y < self.h else (0, 0, 0, 0)

    def image(self):
        im = Image.new('RGBA', (self.w, self.h))
        im.putdata([c for row in self.px for c in row])
        return im


def ground_shadow(cv, cx, cy, rx, ry):
    for y in range(cv.h):
        for x in range(cv.w):
            if ((x + 0.5 - cx) / rx) ** 2 + ((y + 0.5 - cy) / ry) ** 2 <= 1 and cv.get(x, y)[3] == 0:
                cv.put(x, y, SHADOW)


def trunk(cv, x0, x1, y0, y1, flare=True):
    """A trunk from row y0 to y1 inclusive, columns x0..x1, lit on the left, with a root flare."""
    pal, n = BARK['ramp'], len(BARK['ramp'])
    for y in range(y0, y1 + 1):
        a, b = x0, x1
        if flare and y == y1:
            a, b = x0 - 1, x1 + 1
        for x in range(a, b + 1):
            t = (x - a) / max(1, b - a)                  # 0 left (lit) .. 1 right (shade)
            v = 0.95 - 0.8 * t - 0.12 * noise(x, y // 2, 7)
            c = pal[shade_index(v, n)]
            if x in (a, b):
                c = BARK['outline'] if x == b or y == y1 else pal[0]
            cv.put(x, y, c)
    for y in range(y0, y1):                                # vertical furrows, broken here and there
        for fx in range(x0 + 2, x1 - 1, 2):
            if noise(fx, y // 2, 13) > 0.3:
                cv.put(fx, y, pal[0])
    if flare:                                              # root nubs spreading into the ground
        cv.put(x0 - 2, y1, BARK['outline'])
        cv.put(x1 + 2, y1, BARK['outline'])


def canopy(cv, clumps, pal, seed, serrate=False, top_tip=None, ragged=0.0):
    """clumps: back-to-front list of (cx, cy, rx, ry). Each pixel belongs to the frontmost clump
    that covers it. A clump is shaded like a small sphere lit from the top left, in clean bands;
    where a clump in front meets one behind, the one behind gets a dark contact line (above the
    front clump) or a cast shadow (below and right of it)."""
    owner = {}
    for k, (cx, cy, rx, ry) in enumerate(clumps):
        for y in range(cv.h):
            for x in range(cv.w):
                dx, dy = (x + 0.5 - cx) / rx, (y + 0.5 - cy) / ry
                d = dx * dx + dy * dy
                if serrate and dy > 0.3 and (x + k) % 2 == 0:
                    d += 0.25                                   # needle tips on the lower edge
                if ragged:
                    d += ragged * (noise(x, y, seed + 17) - 0.5)   # a torn, leafy edge, not a ball
                if d <= 1:
                    owner[(x, y)] = k
    if ragged:                                              # the torn edge stays an edge: fill any hole
        outside, stack = set(), [(x, y) for x in range(-1, cv.w + 1) for y in (-1, cv.h)]
        while stack:
            q = stack.pop()
            if q in outside or q in owner or not (-1 <= q[0] <= cv.w and -1 <= q[1] <= cv.h):
                continue
            outside.add(q)
            stack += [(q[0] + 1, q[1]), (q[0] - 1, q[1]), (q[0], q[1] + 1), (q[0], q[1] - 1)]
        for y in range(cv.h):
            for x in range(cv.w):
                if (x, y) not in owner and (x, y) not in outside:
                    near = [owner[n] for n in ((x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1)) if n in owner]
                    owner[(x, y)] = max(near) if near else 0
    for (x, y) in top_tip or ():
        owner[(x, y)] = len(clumps) - 1 if serrate else 0
    ys = [y for (_, y) in owner]
    ytop, ybot = min(ys), max(ys)
    ramp, n = pal['ramp'], len(pal['ramp'])

    def front(x, y, k):
        return owner.get((x, y), -1) > k

    for (x, y), k in owner.items():
        cx, cy, rx, ry = clumps[k]
        dx, dy = (x + 0.5 - cx) / rx, (y + 0.5 - cy) / ry
        lit = -(dx * LIGHT[0] + dy * LIGHT[1])          # +1 toward the light
        v = 0.56 + 0.5 * lit - 0.12 * (y - ytop) / max(1, ybot - ytop)
        v += 0.06 * (noise(x, y, seed) - 0.5)
        idx = shade_index(v, n)
        if front(x, y + 1, k):                              # contact line just above a front clump
            idx = 0
        elif ragged and lit < 0.1 and noise(x, y, seed + 29) > 0.82:
            idx = 0                                         # a shadowy pocket between leaf masses
        elif front(x, y - 1, k) or front(x - 1, y - 1, k):  # cast shadow just below one
            idx = 0
        cv.put(x, y, ramp[idx])

    # outline on the silhouette's own edge pixels; on the lit top-left it's one step darker instead
    for (x, y) in owner:
        out = [(x + ox, y + oy) not in owner for ox, oy in ((-1, 0), (0, -1), (1, 0), (0, 1))]
        if not any(out):
            continue
        if (out[0] or out[1]) and not (out[2] or out[3]) and y < (ytop + ybot) / 2:
            cv.put(x, y, ramp[0])
        else:
            cv.put(x, y, pal['outline'])
    return owner


def branches(cv, forks):
    """Dark limbs showing through gaps low in the canopy: each fork is a list of points."""
    for pts in forks:
        for (x0, y0), (x1, y1) in zip(pts, pts[1:]):
            n = max(abs(x1 - x0), abs(y1 - y0), 1)
            for i in range(n + 1):
                x, y = round(x0 + (x1 - x0) * i / n), round(y0 + (y1 - y0) * i / n)
                cv.put(x, y, BARK['ramp'][0])


def jitter(clumps, rnd, amount=0.5):
    return [(cx + rnd.uniform(-amount, amount), cy + rnd.uniform(-amount, amount) * 0.6,
             rx + rnd.uniform(-0.3, 0.3), ry + rnd.uniform(-0.3, 0.3)) for (cx, cy, rx, ry) in clumps]


def broadleaf(seed, pal=BROADLEAF):
    rnd = random.Random(seed)
    cv = Canvas()
    ground_shadow(cv, 9.2, 29.6, 7.6, 2.4)
    trunk(cv, 5, 10, 20, 30)          # as wide as the log it becomes
    clumps = [                      # back to front: a broad, uneven crown, heavier on one side
        (8.6, 4.4, 4.6, 3.6), (4.2, 7.6, 3.8, 3.6),
        (12.4, 8.0, 3.6, 3.8), (7.8, 10.4, 4.8, 4.0),
        (2.8, 13.0, 2.9, 3.6), (13.4, 13.6, 2.7, 3.4),
        (5.2, 17.0, 4.2, 3.2), (11.0, 17.4, 3.8, 3.0),
    ]
    canopy(cv, jitter(clumps, rnd, 0.6), pal, seed, ragged=0.5)
    # limbs showing where the lower canopy thins out
    branches(cv, [[(7, 21), (5, 19)], [(9, 21), (11, 20)]])
    return cv


def pine(seed, short=False):
    rnd = random.Random(seed)
    cv = Canvas()
    ground_shadow(cv, 9.0, 29.7, 6.6, 2.2)
    trunk(cv, 6, 10, 22, 30)
    tiers = [                       # bottom to top: uneven, drooping tiers, each a little off-centre
        (8.4, 21.6, 7.4, 3.0),
        (7.4, 17.6, 6.6, 3.0),
        (8.6, 13.8, 5.4, 2.9),
        (7.6, 10.2, 4.4, 2.7),
        (8.4, 6.8, 3.2, 2.5),
        (8.0, 3.8, 2.0, 2.2),
    ]
    if short:                       # a younger pine: one tier fewer, sitting lower
        tiers = [(cx, cy + 4.2, rx * 0.92, ry) for cx, cy, rx, ry in tiers[1:]]
    tiers = [(cx + rnd.uniform(-0.5, 0.5), cy, rx + rnd.uniform(-0.4, 0.4), ry) for cx, cy, rx, ry in tiers]
    canopy(cv, tiers, PINE, seed, serrate=True, ragged=0.45, top_tip=[(7, y) for y in range(round(tiers[-1][1] - tiers[-1][3]) - 2, round(tiers[-1][1]))])
    return cv


def stump():
    cv = Canvas(16, 16)
    ground_shadow(cv, 9.0, 13.8, 7.2, 2.2)
    trunk(cv, 5, 10, 9, 14)
    # the cut face: an ellipse with growth rings, lit from the top left
    cx, cy, rx, ry = 8.0, 9.0, 3.9, 2.4
    face = {(x, y) for y in range(16) for x in range(16)
            if ((x + 0.5 - cx) / rx) ** 2 + ((y + 0.5 - cy) / ry) ** 2 <= 1}
    for (x, y) in face:
        r = math.hypot((x + 0.5 - cx) / rx, (y + 0.5 - cy) / ry)
        c = CUT[3] if r < 0.45 else CUT[2] if r < 0.8 else CUT[1]
        if 0.5 < r < 0.68:
            c = CUT[1]                                       # growth ring
        if r < 0.16:
            c = CUT[0]                                       # pith
        cv.put(x, y, c)
    for (x, y) in face:
        if any((x + ox, y + oy) not in face for ox, oy in ((1, 0), (-1, 0), (0, -1))):
            cv.put(x, y, BARK['ramp'][2] if x < cx and y < cy else BARK['outline'])
    return cv


TREES = {'tree_0': lambda: broadleaf(11), 'tree_1': lambda: pine(23),
         'tree_2': lambda: broadleaf(37, BROADLEAF_YOUNG), 'tree_3': lambda: pine(41, short=True)}


def build():
    os.makedirs(OUT, exist_ok=True)
    out = {name: fn().image() for name, fn in TREES.items()}
    out['stump'] = stump().image()
    for name, im in out.items():
        im.save(os.path.join(OUT, name + '.png'))
    return out


def preview(images, path):
    grass = [hexc('557542'), hexc('65874b')]     # the blend grass (tools/quarter_art.py)
    cols, rows = 9, 7
    im = Image.new('RGBA', (cols * 16, rows * 16))
    for y in range(im.height):
        for x in range(im.width):
            im.putpixel((x, y), grass[1] if noise(x // 2, y // 2, 3) > 0.8 else grass[0])
    names = ['tree_0', 'tree_1', 'tree_2', 'tree_3']
    spots = [(0, 1, 'tree_0'), (1, 1, 'tree_1'), (2, 1, 'tree_2'), (3, 1, 'tree_3'), (4, 1, 'stump'),
             # a little grove, two rows apart and staggered, drawn back to front
             (5, 2, 'tree_0'), (7, 2, 'tree_3'), (6, 3, 'tree_1'), (8, 3, 'tree_2'),
             (5, 4, 'tree_3'), (7, 4, 'tree_0'), (6, 5, 'tree_2'), (8, 5, 'tree_1'),
             (0, 5, 'tree_1'), (0, 6, 'tree_0'), (2, 5, 'tree_2'), (3, 6, 'stump')]
    for cx, cy, name in sorted(spots, key=lambda s: s[1]):
        sp = images[name]
        im.alpha_composite(sp, (cx * 16, (cy + 1) * 16 - sp.height))
    im.resize((im.width * 5, im.height * 5), Image.NEAREST).save(path)


if __name__ == '__main__':
    ap = argparse.ArgumentParser()
    ap.add_argument('--preview')
    a = ap.parse_args()
    imgs = build()
    if a.preview:
        os.makedirs(a.preview, exist_ok=True)
        preview(imgs, os.path.join(a.preview, 'trees.png'))
    print('wrote', ', '.join(sorted(imgs)), 'to', OUT)
