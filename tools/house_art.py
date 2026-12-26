#!/usr/bin/env python3
"""Draws the house pieces for No Pockets (World/Houses.cs): wall and roof sheets that join up a tile
at a time, the door and window fitted onto a wall, the workbench that makes them, and the stacks
you carry. Every pixel is drawn here, in the grammar of tools/tech_art.py: light from the top left,
short muted ramps, outlines in the object's own colour, weathered rather than clean.

    python3 tools/house_art.py                 # writes TileGame/Content/objects/blend/*.png
    python3 tools/house_art.py --preview DIR   # also writes an enlarged sheet of the carried items
    # see the pieces in the game: cd TileGame && NP_DEMO=walls dotnet run (Dev/DemoVillage.WallTest)

Sheets the engine reads specially:
  <material>_roof.png  64x64  frame = mask of sides the same roof runs on, N1 E2 S4 W8
  <material>_wall.png  64x32  rows upper storey, bottom storey (the front face of a column);
                              columns left edge, middle, right edge, single tile
  <material>_wall_top.png 128x80  a bare wall's top: left 64x64 solid tops, frame = mask of joined
                              sides N1 E2 S4 W8; right 64x64 the rims of a shell (a block two
                              or more each way, an open room) by the same mask; bottom row the
                              room's earth floor, the back wall's inner face, inside-corner
                              notches, an upper floor's boards
  door_fit.png         16x16  over a bottom-storey wall tile
  window_fit.png       48x16  a wide window over two wall tiles (left half, right half), then a
                              narrow one over a single tile
  stairs_flight.png    16x32  a flight of steps up one storey, drawn up from its own tile
Each piece's pattern repeats exactly every tile, so pieces join seamlessly side by side and stacked.
"""
import argparse
import os
import sys

from PIL import Image

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from tree_art import Canvas, ground_shadow, hexc, noise, WOOD, BARK, CUT, LASHING  # noqa: E402
from object_art import outline_shape, ROCK  # noqa: E402
from tech_art import pal, tone, grime, IRON, LINEN, FIBER, DRESSED  # noqa: E402

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'TileGame', 'Content', 'objects', 'blend')
T = 16
LEFT, MID, RIGHT, SINGLE = range(4)

STRAW = pal('2e2616', '4e4128', '6a5836', '857048', '9c8758', 'b09c6c')     # old thatch, greyed by weather
SHINGLE = pal('261c16', '3e3028', '554236', '6b5644', '806a54')               # split oak gone silver-brown
SLATE = pal('1e2228', '2e343c', '3e454e', '4f5761', '626a74', '788089')
DAUB = pal('3a3024', '625440', '7c6c52', '948468', 'a89a7e')                 # clay daub, limewashed long ago
BRICK = pal('2a1610', '4a261c', '5e3024', '723c2c', '844a36', '965a44')         # soft red brick, weathered
MORTAR = (hexc('4a443c'), hexc('5c554b'), hexc('6a6256'))
FOOT = DRESSED                                                             # a footing of rough stone
GLASSLESS = (hexc('16120e'), hexc('2a2219'), hexc('3e3226'))               # a dim room behind the opening


def ramp(p, v):
    r = p['ramp']
    return r[max(0, min(len(r) - 1, int(v * len(r))))]


# ------------------------------------------------------------------ roofs
# A roof seen from the front and above: it slopes down toward you. Courses run across; the ridge
# row is see-through above the ridge cap, the eave row ends in a dark lip with the wall below
# starting in its shadow (the engine adds that strip). Edge columns get a verge: lit on the left,
# in shadow on the right.

def roof_fill(kind, x, y, row):
    """The roof surface at tile pixel (x, y): repeats every 16 px both ways."""
    if kind == 'thatch':
        course = y // 4
        k = y % 4
        stalk = noise(x, course * 7 + row, 11)
        v = 0.78 - 0.13 * k + 0.18 * (stalk - 0.5)
        if k == 3 and noise(x, course, 13) > 0.25:
            v = 0.12                                          # the shadow under each layer's ragged edge
        if (x + course * 2) % 5 == 0 and k < 3:
            v -= 0.12                                         # stalk lines down the slope
        return ramp(STRAW, v)
    if kind == 'shingle':
        course = y // 4
        k = y % 4
        off = 2 * (course % 2)
        sx = (x + off) % 4
        piece = (x + off) // 4
        v = 0.7 - 0.12 * k + 0.3 * (noise(piece, course + 5 * row, 21) - 0.5)
        if k == 3:
            v = 0.08                                          # the next course's shadow
        elif sx == 3:
            v = 0.15                                          # the gap between shingles
        elif sx == 0 and k == 0:
            v += 0.12
        return ramp(SHINGLE, v)
    # slate: thin, even, dark courses with the odd lighter or rust-stained slate
    course = y // 4
    k = y % 4
    off = 2 * (course % 2)
    sx = (x + off) % 4
    piece = (x + off) // 4
    n = noise(piece, course + 5 * row, 31)
    v = 0.66 - 0.1 * k + 0.22 * (n - 0.5)
    if k == 3:
        v = 0.05
    elif sx == 3:
        v = 0.18
    elif k == 0:
        v += 0.1                                              # each slate's lit top edge
    c = ramp(SLATE, v)
    if n > 0.93 and k < 3:
        c = tone(c, 1.15)
    return c


ROW_LIGHT = (1.06, 1.0, 0.93)         # ridge row, slope, eave: the roof darkens toward you


def roof_piece(kind, mask):
    """One tile of roof. mask: the sides (N1 E2 S4 W8) where the same roof runs on. Where none runs
    on behind, the ridge; none in front, the eave's lip; none beside, a verge."""
    cv = Canvas(T, T)
    p = {'thatch': STRAW, 'shingle': SHINGLE, 'slate': SLATE}[kind]
    ridge, eave = not mask & 1, not mask & 4
    left, right = not mask & 8, not mask & 2
    row = 0 if ridge and not eave else 2 if eave and not ridge else 1
    top = 4 if ridge else 0                                   # ridge: see-through above the cap
    bottom = 13 if eave else 16
    cells = set()
    for y in range(top, bottom):
        for x in range(T):
            if ridge and y == top and ((left and x == 0) or (right and x == T - 1)):
                continue                                      # rounded top corners
            cells.add((x, y))
    for (x, y) in cells:
        cv.put(x, y, tone(roof_fill(kind, x, y, row), ROW_LIGHT[row]))
    if ridge:
        for x in range(T):                                    # the ridge cap
            if (x, top) in cells:
                cv.put(x, top, p['ramp'][-2] if kind != 'thatch' else STRAW['ramp'][-1])
            cv.put(x, top + 1, p['ramp'][-1] if kind != 'thatch' else STRAW['ramp'][3])
            cv.put(x, top + 2, p['ramp'][1])
            if kind == 'thatch' and x % 4 == 1:
                cv.put(x, top + 1, LASHING[1])                # spars pinning the ridge
    if eave:
        for x in range(T):                                    # the eave's lip
            if kind == 'thatch':
                # the cut edge of the thatch: a thick ragged fringe, stalk ends catching the light
                for y in range(bottom - 1, T):
                    c = STRAW['ramp'][2] if y == bottom - 1 else STRAW['ramp'][1] if y < T - 1 else STRAW['outline']
                    if y == bottom and noise(x, 3, 41) > 0.6:
                        c = STRAW['ramp'][3]
                    if y == T - 2 and noise(x, 4, 41) > 0.55:
                        c = STRAW['outline']
                    cv.put(x, y, c)
            else:
                cv.put(x, bottom - 1, tone(p['ramp'][-1], 0.95))      # the last course's edge
                cv.put(x, bottom, p['ramp'][1])                       # the fascia board under it
                cv.put(x, bottom + 1, p['ramp'][0])
                cv.put(x, T - 1, p['outline'])
    for y in range(top, T):                                   # the verges
        if left and cv.get(0, y)[3]:
            cv.put(0, y, p['outline']); cv.put(1, y, p['ramp'][-1] if y % 3 else p['ramp'][-2])
        if right and cv.get(T - 1, y)[3]:
            cv.put(T - 1, y, p['outline']); cv.put(T - 2, y, p['ramp'][0])
    if ridge:
        for x in range(T):
            if cv.get(x, top)[3]:
                cv.put(x, top - 1, p['outline'])
        if left:
            cv.put(1, top, p['outline'])
        if right:
            cv.put(T - 2, top, p['outline'])
    grime(cv, 7 + mask, 0.12)
    return cv


def roof_sheet(kind):
    """Sixteen roof tiles, frame (mask % 4, mask // 4) like the wall tops."""
    sheet = Image.new('RGBA', (4 * T, 4 * T))
    for mask in range(16):
        sheet.alpha_composite(roof_piece(kind, mask).image(), ((mask % 4) * T, (mask // 4) * T))
    return sheet


# ------------------------------------------------------------------ walls
# The front face of the house. The bottom row stands on a footing; corner posts (or quoins) finish
# the edges, lit on the left. Upper storeys repeat the plain face.

def wall_fill(kind, x, y, lower):
    if kind == 'wattle':
        v = 0.66 + 0.08 * (noise(x // 3, y // 2, 51) - 0.5) + 0.05 * (noise(x, y, 52) - 0.5)
        c = ramp(DAUB, v)
        # here and there the daub has fallen away and the woven hazel shows through
        if noise(x // 4, y // 3, 53 + lower) > 0.9 and 1 < x % 8 < 6:
            c = BARK['ramp'][2] if (x + y) % 3 else BARK['ramp'][0]
        if x % 8 == 7:
            c = BARK['ramp'][1]                               # a stud every half tile
        return c
    if kind == 'plank':
        board = x // 4
        bx = x % 4
        v = 0.58 + 0.14 * (noise(board, lower, 61) - 0.5) + 0.06 * (noise(x, y, 62) - 0.5)
        c = ramp(WOOD, v)
        if bx == 3:
            c = WOOD['ramp'][0]                               # the gap between boards
        elif bx == 0:
            c = tone(c, 1.12)
        if noise(board, y // 5, 63) > 0.9 and bx in (1, 2):
            c = WOOD['ramp'][0]                               # a knot
        return c
    if kind == 'brick':
        # stretcher bond: bricks 8 wide and 4 high (mortar included), staggered by half
        course = y // 4
        sx = (x + 4 * (course % 2)) % 8
        brick = (x + 4 * (course % 2)) // 8
        if y % 4 == 3 or sx == 7:
            return MORTAR[1] if noise(x, y, 75) > 0.3 else MORTAR[0]
        v = 0.5 + 0.35 * (noise(brick, course, 76) - 0.5) + 0.05 * (noise(x, y, 77) - 0.5)
        if y % 4 == 0:
            v += 0.12
        return ramp(BRICK, v)
    # stone: coursed rubble, blocks 8 wide and 4 high, staggered by half
    course = y // 4
    k = y % 4
    off = 4 * (course % 2)
    sx = (x + off) % 8
    block = (x + off) // 8
    if k == 3 or sx == 7:
        return ROCK['ramp'][0]
    v = 0.55 + 0.3 * (noise(block, course, 71) - 0.5) + 0.06 * (noise(x, y, 72) - 0.5)
    if k == 0 or sx == 0:
        v += 0.1
    return ramp(ROCK, v)


def wall_piece(kind, col, lower):
    cv = Canvas(T, T)
    left = col in (LEFT, SINGLE)
    right = col in (RIGHT, SINGLE)
    for y in range(T):
        for x in range(T):
            cv.put(x, y, wall_fill(kind, x, y, lower))
    if kind == 'wattle':
        for x in range(T):                                    # the timber frame's rail
            cv.put(x, 6, BARK['ramp'][2]); cv.put(x, 7, BARK['ramp'][0])
    if lower:
        foot_top = 13
        for y in range(foot_top, T):
            for x in range(T):
                if kind in ('stone', 'brick'):
                    c = ROCK['ramp'][1] if y == foot_top else ROCK['outline'] if y == T - 1 else ROCK['ramp'][0]
                else:
                    n = noise(x // 3, y, 81)
                    c = FOOT['ramp'][3] if y == foot_top else FOOT['ramp'][1] if n > 0.4 else FOOT['ramp'][0]
                    if (x + 1) % 5 == 0 and y > foot_top:
                        c = FOOT['outline']
                    if y == T - 1:
                        c = FOOT['outline']
                cv.put(x, y, c)
        for y in range(9, foot_top):                          # splash-back: the bottom gets dirtier
            for x in range(T):
                cv.put(x, y, tone(cv.get(x, y), 0.9 - 0.03 * (y - 9)))
    # edges: corner posts, or quoins on stone
    def post(x, lit):
        for y in range(T if not lower else 13):
            if kind in ('stone', 'brick'):
                Q = DRESSED if kind == 'stone' else BRICK
                q = (y // 4) % 2
                c = Q['ramp'][3 if lit else 1] if (q == 0) == (x < 8) else Q['ramp'][2 if lit else 0]
                if y % 4 == 3:
                    c = Q['ramp'][0] if kind == 'stone' else MORTAR[0]
                cv.put(x, y, c); cv.put(x + (1 if x < 8 else -1), y, c)
            else:
                cv.put(x, y, BARK['ramp'][3 if lit else 1])
                cv.put(x + (1 if x < 8 else -1), y, BARK['ramp'][1 if lit else 0])
    if left:
        post(1, True)
        for y in range(T):
            cv.put(0, y, EDGE[kind]['outline'])
    if right:
        post(T - 2, False)
        for y in range(T):
            cv.put(T - 1, y, EDGE[kind]['outline'])
    grime(cv, 91 + col + 4 * lower, 0.14)
    return cv


EDGE = {'wattle': BARK, 'plank': BARK, 'stone': ROCK, 'brick': BRICK}


def cap_fill(kind, x, y):
    """The top of a wall seen from above: what's laid along it. Tops face the sky, so they're the
    lightest part of a wall, flat and low in contrast; the face below it is in its own shade."""
    if kind == 'wattle':                                      # the timber plate the wall frame ends in
        v = 0.66 + 0.08 * (noise(x // 6, y // 4, 31) - 0.5) + 0.05 * (noise(x, y, 32) - 0.5)
        return WOOD['ramp'][2] if y % 8 == 7 else ramp(WOOD, v)
    if kind == 'plank':                                       # boards laid along the top
        v = 0.68 + 0.08 * (noise(x // 8, y // 4, 33) - 0.5) + 0.05 * (noise(x, y, 34) - 0.5)
        return WOOD['ramp'][2] if y % 4 == 3 else ramp(WOOD, v)
    if kind == 'brick':                                       # bricks on edge, end on, washed pale
        b = x // 4
        if x % 4 == 3 or y % 8 == 7:
            return MORTAR[2]
        return tone(ramp(BRICK, 0.82 + 0.16 * (noise(b, y // 8, 36) - 0.5)), 1.12)
    # stone: flat coping slabs
    sx, sy = x % 8, y % 8
    if sx == 7 or sy == 7:
        return DRESSED['ramp'][1]
    v = 0.8 + 0.14 * (noise(x // 8, y // 8, 37) - 0.5) + 0.04 * (noise(x, y, 38) - 0.5)
    return ramp(DRESSED, v)


def cap_tile(kind, mask):
    """A bare wall's top. mask: the sides (N1 E2 S4 W8) where it runs on into another top."""
    cv = Canvas(T, T)
    e = EDGE[kind]
    for y in range(T):
        for x in range(T):
            cv.put(x, y, cap_fill(kind, x, y))
    if not mask & 1:                                          # back edge: in shadow, outlined
        for x in range(T):
            cv.put(x, 0, e['outline']); cv.put(x, 1, tone(cv.get(x, 1), 0.82))
    if not mask & 8:                                          # left edge catches the light
        for y in range(T):
            cv.put(0, y, e['outline']); cv.put(1, y, tone(cv.get(1, y), 1.18))
    if not mask & 2:
        for y in range(T):
            cv.put(T - 1, y, e['outline']); cv.put(T - 2, y, tone(cv.get(T - 2, y), 0.8))
    if not mask & 4:                                          # the front arris, where the face begins
        for x in range(T):
            cv.put(x, T - 1, tone(cv.get(x, T - 1), 1.25)); cv.put(x, T - 2, tone(cv.get(x, T - 2), 1.08))
    grime(cv, 60 + mask, 0.12)
    return cv


# A bare top two or more tiles across both ways is a shell: a rim of wall round an open room. You
# look down past the rim at the back wall's inner face, in shade, and the floor of the top storey
# below it: earth on the ground, boards upstairs.
RIM = 4                                                       # the wall's thickness seen from above
EARTH = pal('1c160f', '2a2117', '382c1f', '463828', '544431')  # the trodden floor of a room not yet roofed


def floor_tile():
    cv = Canvas(T, T)
    for y in range(T):
        for x in range(T):
            v = 0.45 + 0.16 * (noise(x // 2, y // 2, 41) - 0.5) + 0.08 * (noise(x, y, 42) - 0.5)
            c = ramp(EARTH, v)
            if noise(x, y, 43) > 0.94:
                c = STRAW['ramp'][1]                          # a wisp of straw trodden in
            elif noise(x // 3, y, 44) > 0.93:
                c = EARTH['ramp'][0]
            cv.put(x, y, c)
    return cv


def boards_tile():
    """An upper floor, laid but not yet roofed over: boards running across, in the room's shade."""
    cv = Canvas(T, T)
    for y in range(T):
        for x in range(T):
            row = y // 4
            joint = (x + 6 * row) % 16
            v = 0.42 + 0.14 * (noise((x + 6 * row) // 16, row, 45) - 0.5) + 0.06 * (noise(x, y, 46) - 0.5)
            c = ramp(WOOD, v)
            if y % 4 == 3 or joint == 15:
                c = WOOD['ramp'][0]                           # the gaps between boards and at their ends
            elif y % 4 == 0:
                c = tone(c, 1.08)
            cv.put(x, y, tone(c, 0.82))
    return cv


def inner_face(kind):
    """The inside of the back wall, one storey: the face pattern, deep in the room's shade."""
    cv = wall_piece(kind, MID, 0)
    for y in range(T):
        for x in range(T):
            cv.put(x, y, tone(cv.get(x, y), 0.5 - 0.04 * (y / T)))
    return cv


def rim_tile(kind, mask, notch=None):
    """A shell's rim. mask: the sides (N1 E2 S4 W8) where the room runs on into the next tile; a rim
    stands on every other side. notch: instead, only the rim's corner square at that corner
    (0 NE, 1 SE, 2 SW, 3 NW), for the inside corner of an L where both sides run on."""
    cv = Canvas(T, T)
    e = EDGE[kind]
    if notch is None:
        def rim(x, y):
            return (not mask & 1 and y < RIM) or (not mask & 4 and y >= T - RIM) \
                or (not mask & 8 and x < RIM) or (not mask & 2 and x >= T - RIM)
    else:
        east, south = notch in (0, 1), notch in (1, 2)
        def rim(x, y):
            return (x >= T - RIM if east else x < RIM) and (y >= T - RIM if south else y < RIM)
    for y in range(T):
        for x in range(T):
            if not rim(x, y):
                continue
            c = cap_fill(kind, x, y)
            inside = lambda dx, dy: 0 <= x + dx < T and 0 <= y + dy < T and not rim(x + dx, y + dy)
            if inside(0, 1):
                c = tone(c, 1.22)                             # the arris the inner face hangs from
            elif inside(0, -1):
                c = e['outline']                              # the front wall's back edge, seen past
            elif inside(1, 0):
                c = tone(c, 0.78)
            elif inside(-1, 0):
                c = tone(c, 1.12)
            cv.put(x, y, c)
    if notch is None:                                         # the outer edges, as on a solid top
        if not mask & 1:
            for x in range(T):
                cv.put(x, 0, e['outline'])
        if not mask & 8:
            for y in range(T):
                cv.put(0, y, e['outline']); cv.put(1, y, tone(cv.get(1, y), 1.18))
        if not mask & 2:
            for y in range(T):
                cv.put(T - 1, y, e['outline'])
        if not mask & 4:
            for x in range(T):
                cv.put(x, T - 1, tone(cv.get(x, T - 1), 1.25))
        # the west wall's shadow falls across the room; a little under the back wall's arris too
        for y in range(T):
            for x in range(T):
                if rim(x, y):
                    continue
                a = 0
                if not mask & 8 and x - RIM < 3:
                    a = (110, 70, 35)[x - RIM]
                if not mask & 1 and y == RIM:
                    a = max(a, 60)
                if a:
                    cv.put(x, y, (0, 0, 0, a))
    grime(cv, 160 + mask + 20 * (notch or 0), 0.1)
    return cv


def cap_sheet(kind):
    """128x80: solid tops by mask (left 64x64), shell rims by mask (right 64x64), then a row of
    earth floor, inner face, the four inside-corner notches (NE SE SW NW) and an upper floor."""
    sheet = Image.new('RGBA', (8 * T, 5 * T))
    for mask in range(16):
        sheet.alpha_composite(cap_tile(kind, mask).image(), ((mask % 4) * T, (mask // 4) * T))
        sheet.alpha_composite(rim_tile(kind, mask).image(), ((4 + mask % 4) * T, (mask // 4) * T))
    sheet.alpha_composite(floor_tile().image(), (0, 4 * T))
    sheet.alpha_composite(inner_face(kind).image(), (T, 4 * T))
    sheet.alpha_composite(boards_tile().image(), (6 * T, 4 * T))
    for c in range(4):
        sheet.alpha_composite(rim_tile(kind, 15, notch=c).image(), ((2 + c) * T, 4 * T))
    return sheet


def wall_sheet(kind):
    sheet = Image.new('RGBA', (4 * T, 2 * T))
    for lower in range(2):
        for col in range(4):
            sheet.alpha_composite(wall_piece(kind, col, lower).image(), (col * T, lower * T))
    return sheet


# ------------------------------------------------------------------ fittings

def door_fit():
    """A plank door under a lintel, in the middle of a bottom-row wall tile, with a step."""
    cv = Canvas(T, T)
    x0, x1, y0 = 4, 11, 4
    for x in range(x0 - 1, x1 + 2):                           # lintel
        cv.put(x, y0 - 2, BARK['ramp'][3] if x < 8 else BARK['ramp'][2])
        cv.put(x, y0 - 1, BARK['ramp'][0])
    for y in range(y0, 15):
        cv.put(x0 - 1, y, BARK['outline']); cv.put(x1 + 1, y, BARK['outline'])
        for x in range(x0, x1 + 1):
            board = (x - x0) // 2
            c = WOOD['ramp'][2 + (board % 2 == 0)] if (x - x0) % 2 == 0 else WOOD['ramp'][1 + (board % 2 == 0)]
            if y in (6, 12):
                c = WOOD['ramp'][0]                           # ledges across the back
            cv.put(x, y, tone(c, 1 - 0.015 * (y - y0)))
    cv.put(x1 - 1, 9, IRON['ramp'][3]); cv.put(x1 - 1, 10, IRON['ramp'][1])   # latch
    for x in range(x0 - 1, x1 + 2):
        cv.put(x, 15, FOOT['ramp'][3] if x < 8 else FOOT['ramp'][2])          # the doorstep
    return cv


def window_opening(cv, x0, x1, y0, y1, mullion):
    """A small shuttered opening: a dim room behind mullions, shutters folded back, a sill under it."""
    for y in range(y0, y1 + 1):
        for x in range(x0, x1 + 1):
            c = GLASSLESS[0] if y > y0 + 2 else GLASSLESS[1]
            if x in (x0, x0 + 1) and y < y0 + 3:
                c = GLASSLESS[2]
            cv.put(x, y, c)
    if mullion is not None:
        for y in range(y0, y1 + 1):
            cv.put(mullion, y, WOOD['ramp'][2]); cv.put(mullion + 1, y, WOOD['ramp'][1])
    for x in range(x0, x1 + 1):
        cv.put(x, 7, WOOD['ramp'][2])
    for y in range(y0 - 1, y1 + 2):
        cv.put(x0 - 1, y, WOOD['outline']); cv.put(x1 + 1, y, WOOD['outline'])
    for x in range(x0 - 1, x1 + 2):
        cv.put(x, y0 - 1, WOOD['ramp'][0])
    mid = (x0 + x1 + 1) // 2
    for x in range(x0 - 2, x1 + 3):
        cv.put(x, y1 + 1, WOOD['ramp'][3] if x < mid else WOOD['ramp'][2])   # sill
        cv.put(x, y1 + 2, WOOD['outline'])
    for (sx, lit) in ((x0 - 4, True), (x1 + 2, False)):                       # shutters
        for y in range(y0 - 1, y1 + 1):
            for x in range(sx, sx + 3):
                c = WOOD['ramp'][3 if lit else 1] if (x - sx) != 2 - (not lit) * 2 else WOOD['ramp'][1 if lit else 0]
                if y in (y0 + 1, y1 - 1):
                    c = WOOD['ramp'][0]
                cv.put(x, y, c)
        for y in range(y0 - 1, y1 + 1):
            cv.put(sx if lit else sx + 2, y, WOOD['outline'])


def window_fit():
    """Windows in a wall's face: a wide one straddling two tiles, then a narrow one on a single
    tile, for a wall one tile wide."""
    cv = Canvas(3 * T, T)
    window_opening(cv, 11, 20, 4, 10, 15)
    window_opening(cv, 2 * T + 6, 2 * T + 9, 4, 10, None)
    return cv


# ------------------------------------------------------------------ the workbench and the stacks

def workbench():
    """A heavy joiner's bench: thick top, splayed legs, a wooden vise at the right end, shavings."""
    cv = Canvas(T, 18)
    ground_shadow(cv, 8.5, 16.6, 8, 1.6)
    for x in (2, 3, 12, 13):
        for y in range(9, 17):
            cv.put(x, y, WOOD['ramp'][2] if x in (2, 12) else WOOD['ramp'][0])
    for x in range(3, 13):
        cv.put(x, 13, WOOD['ramp'][1])                        # stretcher
    top = {(x, y) for x in range(0, 16) for y in range(5, 10)}
    for (x, y) in top:
        c = WOOD['ramp'][4] if y == 5 else WOOD['ramp'][3] if y < 8 else WOOD['ramp'][1]
        if y < 8 and noise(x, y, 101) > 0.8:
            c = WOOD['ramp'][2]                               # scars and saw cuts
        cv.put(x, y, c)
    outline_shape(cv, top, WOOD)
    vise = {(x, y) for x in range(11, 16) for y in range(3, 12)}
    for (x, y) in vise:
        cv.put(x, y, WOOD['ramp'][2] if x < 13 else WOOD['ramp'][1])
    outline_shape(cv, vise, WOOD)
    for x in range(9, 15):
        cv.put(x, 4, IRON['ramp'][2])                         # the screw
    cv.put(9, 3, IRON['ramp'][3]); cv.put(9, 5, IRON['ramp'][1])
    for (x, y) in ((3, 16), (5, 17), (8, 16), (10, 17)):
        cv.put(x, y, CUT[3])                                  # shavings
    return cv


def bundle(draw, w=14, h=10, seed=0):
    cv = Canvas(T, T)
    ground_shadow(cv, 8.5, 14.6, 7, 1.5)
    draw(cv)
    return cv


def wattle_stack():
    """Two woven hurdles, one leaning on the other: stakes with hazel rods woven through."""
    cv = Canvas(T, T)
    ground_shadow(cv, 8.5, 14.6, 7.5, 1.6)
    cells = {(x, y) for x in range(2, 15) for y in range(4, 15)}
    for (x, y) in cells:
        stake = (x - 2) % 4 == 0
        rod = (y + ((x - 2) // 4) % 2) % 2 == 0
        c = BARK['ramp'][3] if stake else BARK['ramp'][2] if rod else BARK['ramp'][0]
        cv.put(x, y, c)
    outline_shape(cv, cells, BARK)
    for x in range(2, 15, 4):
        cv.put(x, 3, BARK['ramp'][3])                         # stake tops poke out
    for (x, y) in ((6, 9), (7, 9), (10, 11), (11, 11), (5, 12)):
        cv.put(x, y, DAUB['ramp'][3])                         # a dab of clay on it
    return cv


def thatch_stack():
    """Two bundles of straw tied at the waist, one on the other."""
    cv = Canvas(T, T)
    ground_shadow(cv, 8.5, 14.6, 7.5, 1.6)
    for (y0, x0, seed) in ((9, 1, 1), (4, 2, 2)):
        cells = {(x, y) for x in range(x0, x0 + 13) for y in range(y0, y0 + 5)
                 if not ((x in (x0, x0 + 12)) and y in (y0, y0 + 4))}
        for (x, y) in cells:
            v = 0.75 - 0.12 * (y - y0) + 0.2 * (noise(x, y, seed) - 0.5)
            cv.put(x, y, ramp(STRAW, v))
        outline_shape(cv, cells, STRAW)
        for y in range(y0, y0 + 5):
            cv.put(x0 + 6, y, LASHING[1]); cv.put(x0 + 7, y, LASHING[0])
    return cv


def plank_stack():
    """Wall planks nailed up into panels on two battens, two panels high."""
    cv = Canvas(T, T)
    ground_shadow(cv, 8.5, 14.6, 7.5, 1.6)
    for (y0, dx) in ((9, 0), (4, 1)):
        cells = {(x, y) for x in range(1 + dx, 15 + dx) for y in range(y0, y0 + 6)}
        for (x, y) in cells:
            c = WOOD['ramp'][3] if (x - dx) % 4 == 1 else WOOD['ramp'][2]
            if (x - dx) % 4 == 0:
                c = WOOD['ramp'][0]
            if y == y0 + 1 or y == y0 + 4:
                c = WOOD['ramp'][1]                           # battens across
            cv.put(x, y, c)
        outline_shape(cv, cells, WOOD)
    return cv


def shingle_stack():
    """Split shingles in a tied heap."""
    cv = Canvas(T, T)
    ground_shadow(cv, 8.5, 14.6, 7.5, 1.6)
    for i, y0 in enumerate((11, 9, 7, 5)):
        x0 = 2 + (i % 2)
        cells = {(x, y) for x in range(x0, x0 + 12) for y in range(y0, y0 + 3)}
        for (x, y) in cells:
            c = SHINGLE['ramp'][3 if y == y0 else 2 if (x - x0) % 4 else 1]
            cv.put(x, y, c)
        outline_shape(cv, cells, SHINGLE)
    for y in range(5, 14):
        cv.put(8, y, LASHING[1])
    return cv


def block_stack():
    """Three dressed blocks: two side by side, one on top."""
    cv = Canvas(T, T)
    ground_shadow(cv, 8.5, 14.6, 7.5, 1.6)
    for (x0, y0, seed) in ((1, 9, 1), (8, 9, 2), (4, 3, 3)):
        top = {(x, y) for x in range(x0, x0 + 7) for y in range(y0, y0 + 2)}
        face = {(x, y) for x in range(x0, x0 + 7) for y in range(y0 + 2, y0 + 6)}
        for (x, y) in top:
            cv.put(x, y, ROCK['ramp'][-1] if y == y0 else ROCK['ramp'][-2])
        for (x, y) in face:
            cv.put(x, y, ROCK['ramp'][2] if noise(x, y, seed) > 0.4 else ROCK['ramp'][1])
        outline_shape(cv, top | face, ROCK)
    return cv


def brick_stack():
    """Bricks stacked in three courses, a short one on top."""
    cv = Canvas(T, T)
    ground_shadow(cv, 8.5, 14.6, 7.5, 1.6)
    cells = set()
    for (y0, x0, n) in ((10, 1, 3), (6, 1, 3), (2, 3, 2)):
        for i in range(n):
            bx = x0 + i * 5
            for x in range(bx, bx + 4):
                for y in range(y0, y0 + 4):
                    c = BRICK['ramp'][-1] if y == y0 else BRICK['ramp'][3 if noise(i, y0, 5) > 0.5 else 2]
                    if x == bx + 3 or y == y0 + 3:
                        c = BRICK['ramp'][1]
                    cv.put(x, y, c); cells.add((x, y))
    outline_shape(cv, cells, BRICK)
    return cv


def slate_stack():
    """Thin slates stacked flat, each a little off the one under it."""
    cv = Canvas(T, T)
    ground_shadow(cv, 8.5, 14.6, 7.5, 1.6)
    for i in range(5):
        y0 = 12 - i * 2
        x0 = 2 + (1 if i % 2 else 0)
        cells = {(x, y) for x in range(x0, x0 + 11) for y in range(y0, y0 + 2)}
        for (x, y) in cells:
            cv.put(x, y, SLATE['ramp'][4] if y == y0 else SLATE['ramp'][2])
        outline_shape(cv, cells, SLATE)
    return cv


# ------------------------------------------------------------------ footing
# The house's foundation, laid flat on the ground a tile at a time before anything goes up: rough
# stones bedded in packed earth. Like tilled soil it joins its neighbours: frame = which sides are
# also footing (N=1 E=2 S=4 W=8, column mask % 4, row mask // 4); an open side ends in a kerb of
# bigger edge stones, lit on the top and left, in shadow on the bottom and right. The loose stack's
# 8x8 icon sits in the extra row under the frames (ItemSpriteLayout.LaidIcon), as rail's does.

def footing_tile(mask):
    cv = Canvas(T, T)
    R = FOOT['ramp']
    # bedding: packed earth between the stones
    for y in range(T):
        for x in range(T):
            cv.put(x, y, hexc('2e2820') if noise(x, y, 41) > 0.5 else hexc('362f25'))
    # flat stones in two courses that repeat every tile, so neighbours join seamlessly: a lit top
    # edge, a shaded bottom edge, one tone between with a little speckle
    courses = [(0, 8, 0, (7, 9)), (8, 8, 5, (6, 4, 6))]          # (top, height, offset, widths)
    for ci, (top, hgt, off, widths) in enumerate(courses):
        x, k = -off, 0
        while x < T:
            w = widths[k % len(widths)]
            base = 2 if (ci + k) % 3 else 1                         # stone to stone, a step lighter or darker
            for yy in range(top + 1, top + hgt):
                for xx in range(x + 1, x + w):
                    gx = xx % T
                    if (yy in (top + 1, top + hgt - 1)) and xx in (x + 1, x + w - 1):
                        continue                                  # rounded corners
                    if yy == top + 1:
                        c = R[-1]
                    elif yy == top + hgt - 1 or xx == x + w - 1:
                        c = R[0]
                    else:
                        c = R[base + 1] if noise(gx, yy, 11) > 0.82 else R[base]
                    cv.put(gx, yy, c)
            x += w
            k += 1
    # kerb on open sides
    dark, lit, shade = FOOT['outline'], R[-1], hexc('1a1712')
    if not mask & 1:
        for x in range(T):
            cv.put(x, 0, dark); cv.put(x, 1, lit if noise(x, 1, 3) > 0.3 else R[-2])
    if not mask & 8:
        for y in range(T):
            cv.put(0, y, dark); cv.put(1, y, lit if noise(1, y, 4) > 0.3 else R[-2])
    if not mask & 4:
        for x in range(T):
            cv.put(x, T - 2, R[1]); cv.put(x, T - 1, shade)
    if not mask & 2:
        for y in range(T):
            cv.put(T - 2, y, R[1]); cv.put(T - 1, y, shade)
    grime(cv, 90, 0.12)
    return cv


def footing_icon():
    """A few flat stones stacked, 8x8."""
    cv = Canvas(8, 8)
    R = FOOT['ramp']
    for i, (x0, y0, w) in enumerate(((0, 5, 6), (1, 3, 6), (0, 1, 5))):
        cells = {(x, y) for x in range(x0, x0 + w) for y in range(y0, y0 + 2)}
        for (x, y) in cells:
            cv.put(x, y, R[-1] if y == y0 else R[1])
        outline_shape(cv, cells, FOOT)
    return cv


def footing_sheet():
    im = Image.new('RGBA', (4 * T, 4 * T + 8), (0, 0, 0, 0))
    for m in range(16):
        im.alpha_composite(footing_tile(m).image(), ((m % 4) * T, (m // 4) * T))
    im.alpha_composite(footing_icon().image(), (0, 4 * T))
    return im


def door_item():
    """A door leaning, ready to hang."""
    cv = Canvas(T, T)
    ground_shadow(cv, 8.5, 14.8, 6, 1.4)
    cells = {(x, y) for x in range(4, 12) for y in range(1, 15)}
    for (x, y) in cells:
        c = WOOD['ramp'][3] if (x - 4) % 2 == 0 else WOOD['ramp'][2]
        if y in (4, 11):
            c = WOOD['ramp'][1]
        cv.put(x, y, c)
    outline_shape(cv, cells, WOOD)
    cv.put(10, 8, IRON['ramp'][3]); cv.put(10, 9, IRON['ramp'][1])
    return cv


def window_item():
    """A window frame with its shutters closed over it."""
    cv = Canvas(T, T)
    ground_shadow(cv, 8.5, 14.6, 7, 1.4)
    cells = {(x, y) for x in range(2, 15) for y in range(4, 14)}
    for (x, y) in cells:
        c = WOOD['ramp'][3] if x < 8 else WOOD['ramp'][2]
        if x in (8,):
            c = WOOD['outline']
        if y in (6, 11):
            c = WOOD['ramp'][1]
        cv.put(x, y, c)
    outline_shape(cv, cells, WOOD)
    cv.put(7, 9, IRON['ramp'][3]); cv.put(9, 9, IRON['ramp'][2])
    return cv


# ------------------------------------------------------------------ build

# ------------------------------------------------------------------ stairs
# A flight of stone steps up one storey (World/Heights.cs), laid at the foot of a face and climbing
# north onto its top. Seen from the front and above, a flight one tile deep and one storey high
# spans two tiles of screen: four steps, each a tread (lit, facing the sky) over a riser (in shade),
# between cheek walls lit on the left.

def stair_tread(x, y):
    v = 0.78 + 0.1 * (noise(x // 5, y // 4, 201) - 0.5) + 0.04 * (noise(x, y, 202) - 0.5)
    return ramp(DRESSED, v)


def stair_riser(x, y, i):
    if x % 8 == (3 + 4 * (i % 2)) % 8:
        return DRESSED['ramp'][0]                             # the joint between blocks
    v = 0.42 + 0.1 * (noise(x // 4, i, 203) - 0.5) + 0.05 * (noise(x, y, 204) - 0.5)
    return ramp(DRESSED, v)


def stairs_flight():
    cv = Canvas(T, 2 * T)
    for i in range(4):                                        # i = 0 the bottom step
        top = 2 * T - 8 * (i + 1)
        for y in range(top, top + 8):
            for x in range(T):
                if y < top + 4:
                    c = stair_tread(x, y)
                    if y == top:
                        c = tone(c, 1.12)                     # the nosing catches the light
                else:
                    c = stair_riser(x, y, i)
                    if y == top + 4:
                        c = tone(c, 0.7)                      # shadow under the nosing
                cv.put(x, y, c)
    for y in range(2 * T):                                    # cheek walls
        for x, lit in ((0, True), (1, True), (T - 2, False), (T - 1, False)):
            c = DRESSED['ramp'][3 if lit else 1] if x in (1, T - 2) else DRESSED['outline']
            if (y // 4) % 2 and x in (1, T - 2):
                c = tone(c, 0.9)
            cv.put(x, y, c)
    grime(cv, 211, 0.12)
    return cv


def stairs_item():
    """A short flight of stone steps, seen from the side."""
    cv = Canvas(T, T)
    ground_shadow(cv, 8.5, 14.8, 7, 1.4)
    cells = set()
    for i in range(3):
        for x in range(3 + 3 * i, 14):
            for y in range(11 - 3 * i, 14 - 3 * i):
                cells.add((x, y))
        for x in range(3 + 3 * i, 14):
            for y in range(14 - 3 * i, 14):
                cells.add((x, y))
    for (x, y) in cells:
        step_top = (x, y - 1) not in cells
        c = ramp(DRESSED, 0.85 if step_top else 0.55 + 0.1 * (noise(x // 3, y // 3, 205) - 0.5))
        cv.put(x, y, c)
    outline_shape(cv, cells, DRESSED)
    return cv


def build():
    imgs = {
        'thatch_roof': roof_sheet('thatch'), 'shingle_roof': roof_sheet('shingle'), 'slate_roof': roof_sheet('slate'),
        'wattle_wall': wall_sheet('wattle'), 'plank_wall': wall_sheet('plank'), 'stone_wall': wall_sheet('stone'),
        'door_fit': door_fit().image(), 'window_fit': window_fit().image(),
        'workbench': workbench().image(),
        'wattle': wattle_stack().image(), 'thatch': thatch_stack().image(), 'plank_walling': plank_stack().image(),
        'shingles': shingle_stack().image(), 'stone_blocks': block_stack().image(), 'slates': slate_stack().image(),
        'door': door_item().image(), 'window': window_item().image(),
        'stairs': stairs_item().image(), 'stairs_flight': stairs_flight().image(),
        'brick_wall': wall_sheet('brick'), 'bricks': brick_stack().image(),
        'wattle_wall_top': cap_sheet('wattle'), 'plank_wall_top': cap_sheet('plank'),
        'stone_wall_top': cap_sheet('stone'), 'brick_wall_top': cap_sheet('brick'),
    }
    for name, im in imgs.items():
        im.save(os.path.join(OUT, name + '.png'))
    return imgs


if __name__ == '__main__':
    ap = argparse.ArgumentParser()
    ap.add_argument('--preview')
    a = ap.parse_args()
    imgs = build()
    if a.preview:
        os.makedirs(a.preview, exist_ok=True)
        items = ['workbench', 'wattle', 'thatch', 'plank_walling', 'shingles', 'stone_blocks', 'slates', 'door', 'window', 'stairs']
        sh = Image.new('RGBA', (len(items) * 20 + 4, 24), (78, 96, 60, 255))
        for i, n in enumerate(items):
            sh.alpha_composite(imgs[n], (4 + i * 20, 24 - imgs[n].height - 2))
        sh.resize((sh.width * 6, sh.height * 6), Image.NEAREST).save(os.path.join(a.preview, 'house_items.png'))
    print('wrote', ', '.join(sorted(imgs)))
