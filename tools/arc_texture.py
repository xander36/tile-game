#!/usr/bin/env python3
"""Textures Alexander's ARCRPG character sheets for the blend style. Every pixel keeps its place and
its material; only the colour changes. Nothing is added outside the original silhouette.

    python3 tools/arc_texture.py                 # writes the textured sheets
    python3 tools/arc_texture.py --preview DIR   # also an enlarged before/after

In:  TileGame/Content/human_sprites.png, human_sprites_lifting.png  (flat ARCRPG originals)
Out: TileGame/Content/characters/blend/arc_body.png, arc_lifting.png (same layout)

The lessons applied, the same ones the trees and tiles use:
  - each flat colour becomes a hue-shifted ramp: shadows lean cool and purple, lights lean warm;
  - light comes from the top left: a light band under the top of the hair and on the lit shoulder;
  - an outline sits on the silhouette's own edge pixels (bottom and right edges darkest, the lit
    top-left edge only one step darker, skin kept clean), never black and never outside the
    original shape; the sprite is too small for whole-part gradients, so shading is local;
  - where one part overhangs another (head over shirt, shirt over jeans) the lower part gets a
    one-row cast shadow.
"""
import argparse
import os

from PIL import Image

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
CONTENT = os.path.join(ROOT, 'TileGame', 'Content')


def hexc(s):
    return tuple(int(s[i:i + 2], 16) for i in (0, 2, 4)) + (255,)


# ramp index: 0 outline, 1 shadow, 2 mid, 3 base, 4 light
RAMPS = {
    'hair':  ['2c1420', '48222a', '663333', '82483c', 'a0664c'],
    'skin':  ['8a4a46', 'c27c6c', 'e8a888', 'ffd1aa', 'ffe9cc'],
    'shirt': ['4c0a26', '8e1028', 'c41c26', 'ee2c22', 'ff6a3c'],
    'jeans': ['14143e', '1a2484', '1f36c4', '2f52ee', '6a8cff'],
    'shoes': ['221e2c', '38343f', '504c56', '6c6870', '8e8a90'],
    'eye':   ['1a0e1c', '1a0e1c', '1a0e1c', '1a0e1c', '1a0e1c'],
}
RAMPS = {k: [hexc(c) for c in v] for k, v in RAMPS.items()}
# Subtle: every step sits only part of the way from the original flat colour (ramp[3]) to its
# full ramp colour. 0 = flat ARCRPG, 1 = the full ramp.
STRENGTH = 0.5
def soften(ramps):
    return {k: [tuple(round(b + (c - b) * STRENGTH) for c, b in zip(col, v[3])) for col in v]
            for k, v in ramps.items()}


RAW = RAMPS
RAMPS = soften(RAW)
# Villagers: the same body, re-dyed so they never read as the hero -- a moss work shirt, brown
# trousers, darker hair.
VILLAGER = soften({**{k: [hexc(c) for c in v] for k, v in {
    'hair':  ['1a1010', '2a1a16', '3e2a20', '54382a', '6e4a36'],
    'shirt': ['1e2a16', '2e4222', '3e5a2c', '557440', '6e8e52'],
    'jeans': ['2a1c14', '3e2a1c', '54392a', '6a4a36', '846048'],
}.items()}, **{k: v for k, v in RAW.items() if k in ('skin', 'shoes', 'eye')}})

# the ARCRPG palette: colour -> (material, ramp index it starts from)
SOURCE = {
    (0x66, 0x33, 0x33): ('hair', 3),
    (0xff, 0xd1, 0xaa): ('skin', 3),
    (0x00, 0x00, 0x00): ('eye', 3),
    (0xee, 0x11, 0x11): ('shirt', 3),
    (0xcc, 0x00, 0x00): ('shirt', 2),
    (0x11, 0x11, 0xee): ('jeans', 3),
    (0x00, 0x00, 0xcc): ('jeans', 2),
    (0x50, 0x50, 0x50): ('shoes', 3),
}
# which part overhangs which: the lower one gets a cast shadow along the seam
OVERHANG = {('skin', 'shirt'), ('hair', 'shirt'), ('shirt', 'jeans')}
CELL = 16


def texture(src, ramps=None):
    w, h = src.size
    px = src.load()
    mat, idx = {}, {}
    for y in range(h):
        for x in range(w):
            r, g, b, a = px[x, y]
            if a == 0:
                continue
            m = SOURCE.get((r, g, b))
            if m:
                mat[(x, y)], idx[(x, y)] = m

    def cell(p):
        return (p[0] // CELL, p[1] // CELL)

    def solid(q, p):                       # q is part of the same 16x16 frame's figure as p
        return q in mat and cell(q) == cell(p)

    # parts: connected same-material pixels within one frame, for light placement
    part, parts = {}, []
    for p in mat:
        if p in part:
            continue
        stack, members = [p], []
        part[p] = len(parts)
        while stack:
            q = stack.pop()
            members.append(q)
            for d in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                n = (q[0] + d[0], q[1] + d[1])
                if n not in part and solid(n, p) and mat[n] == mat[p]:
                    part[n] = len(parts)
                    stack.append(n)
        xs, ys = [q[0] for q in members], [q[1] for q in members]
        parts.append((min(xs), min(ys), max(xs), max(ys)))

    ramps = ramps or RAMPS
    out = Image.new('RGBA', (w, h))
    o = out.load()
    for p, m in mat.items():
        x, y = p
        i = idx[p]
        if m != 'eye':
            x0, y0, x1, y1 = parts[part[p]]
            empty = {d: not solid((x + d[0], y + d[1]), p) for d in ((1, 0), (0, 1), (-1, 0), (0, -1))}
            up = (x, y - 1)
            if empty[(1, 0)] or empty[(0, 1)]:
                i = 2 if m == 'skin' else 1                  # the dark edge, bottom and right
            elif empty[(-1, 0)] or empty[(0, -1)]:
                pass                                         # the lit edge stays as drawn
            elif solid(up, p) and (mat[up], m) in OVERHANG:
                i = 2                                        # soft cast shadow under an overhang
            elif m == 'hair' and y == y0 + 1 and x < (x0 + x1) / 2 + 1:
                i = 4                                        # light along the top of the hair
            elif m == 'shirt' and y <= y0 + 1 and x <= (x0 + x1) / 2 and i == 3:
                i = 4                                        # the lit shoulder
        o[x, y] = ramps[m][max(0, min(4, i))]
    return out


def build():
    outdir = os.path.join(CONTENT, 'characters', 'blend')
    os.makedirs(outdir, exist_ok=True)
    pairs = []
    for name, dest in (('human_sprites', 'arc_body'), ('human_sprites_lifting', 'arc_lifting')):
        src = Image.open(os.path.join(CONTENT, name + '.png')).convert('RGBA')
        t = texture(src)
        t.save(os.path.join(outdir, dest + '.png'))
        texture(src, VILLAGER).save(os.path.join(outdir, dest.replace('arc_', 'villager_') + '.png'))
        pairs.append((src, t))
    return pairs


def preview(pairs, path):
    grass = (79, 184, 90, 255)
    w = sum(s.width for s, _ in pairs) + 8
    h = max(s.height for s, _ in pairs)
    im = Image.new('RGBA', (w * 2 + 8, h), grass)
    x = 0
    for s, t in pairs:
        im.alpha_composite(s, (x, 0))
        im.alpha_composite(t, (x + w + 8, 0))
        x += s.width + 8
    im.resize((im.width * 6, im.height * 6), Image.NEAREST).save(path)


if __name__ == '__main__':
    ap = argparse.ArgumentParser()
    ap.add_argument('--preview')
    a = ap.parse_args()
    pairs = build()
    if a.preview:
        os.makedirs(a.preview, exist_ok=True)
        preview(pairs, os.path.join(a.preview, 'arc_textured.png'))
    print('wrote characters/blend/arc_body.png, arc_lifting.png')
