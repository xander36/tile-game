#!/usr/bin/env python3
"""Draws the blend-style player character and the tools he holds. Every pixel comes from this code.

    python3 tools/character_art.py                  # writes the sheet, its anchors and the held tools
    python3 tools/character_art.py --preview DIR    # also writes an enlarged preview

Outputs (TileGame/Content/):
  characters/blend/player.png   48 x 288: 16x24 frames, columns = stand, step A, step B;
                                rows = walk S/E/N, hold S/E/N, lift S/E/N, hands-over-tool S/E/N
  characters/blend/player.json  where each held tool's grip goes in a hold frame
  objects/blend/held_<tool>.png 96 x 32: the tool held facing S, E, N; grip at TOOL_GRIP in each cell

The hold anchor is the very pixel the hands close around, and every tool cell puts its grip pixel
at the same place, so a held tool can never drift away from the hands. West is East mirrored.

Design: the ARCRPG hero in ARCRPG's own grammar: flat colours from his palette (hair 663333, skin
ffd1aa, black 1x2 eyes and mouth, red shirt ee1111/cc0000, blue jeans 1111ee/0000cc, grey shoes
505050) and no outlines. From the grim wanderer it keeps only a tufted hairline and boots. The
grids below still mark edges with 'o' so shapes are easy to read and arms can tell body from
empty space; 'o' draws as nothing, and the finished frame drops one row so the feet stay on the
cell's bottom edge. Proportions follow handheld overworld sprites: the head is about half the figure,
the legs are short, and the arms are 2px columns tucked against the torso, sharing its outline,
with a bare hand at belt level.
"""
import argparse
import json
import os
import sys

from PIL import Image

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
CONTENT = os.path.join(ROOT, 'TileGame', 'Content')
FW, FH = 16, 24
TOOL_CELL = 32
TOOL_GRIP = (16, 16)


def hexc(s):
    return tuple(int(s[i:i + 2], 16) for i in (0, 2, 4)) + (255,)


PAL = {
    'e': hexc('000000'), 'z': hexc('000000'),
    'j': hexc('663333'), 'h': hexc('663333'), 'H': hexc('663333'), 'G': hexc('663333'),
    's': hexc('ffd1aa'), 'S': hexc('ffd1aa'), 'b': hexc('ffd1aa'),
    'm': hexc('ee1111'), 'M': hexc('cc0000'),
    'u': hexc('ee1111'), 't': hexc('ee1111'), 'T': hexc('cc0000'),
    'c': hexc('ee1111'), 'C': hexc('cc0000'), 'D': hexc('cc0000'),
    'l': hexc('ee1111'), 'a': hexc('1111ee'), 'y': hexc('1111ee'),
    'p': hexc('1111ee'), 'P': hexc('0000cc'),
    'k': hexc('505050'), 'K': hexc('505050'),
}
OUTLINE = 'o'          # an edge marker in the grids; draws as nothing
DROP = 1               # rows the finished frame moves down (the feet's edge row is gone)


# Head grids: 12 rows, pasted at frame row 1. A short cap of hair over a big face, as in ARCRPG.
HEAD_S = [
    "................",
    "................",
    "...ohoHHohho....",
    "..ohhhhhhhhhho..",
    "..ohhhhhhhhhho..",
    "..ohssssssssho..",
    "..osssssssssso..",
    "..osssessessso..",
    "..osssessessso..",
    "..osssssssssso..",
    "...ossszzssso...",
    "....osssssso....",
]
HEAD_N = [
    "................",
    "................",
    "...ohoHHohho....",
    "..ohhhhhhhhhho..",
    "..ohhhhhhhhhho..",
    "..ohhhhhhhhhho..",
    "..ohhhhhhhhhho..",
    "..ohhhhhhhhhho..",
    "..ohhhhhhhhhho..",
    "..ohhhhhhhhhho..",
    "...ohhhhhhhho...",
    "....osssssso....",
]
HEAD_E = [
    "................",
    "................",
    "....ohoHHoho....",
    "..ohhhhhhhhhho..",
    "..ohhhhhhhhhho..",
    "..ohhhhhhsssso..",
    "..ohhhhhssssso..",
    "..ohhhhsssseso..",
    "..ohhhhsssseso..",
    "..ohhhssssssso..",
    "...ohhssssszo...",
    "....ossssso.....",
]


# Rows: head 1-12 (from the grids above), torso 13-18, legs 19-23. The torso grids leave the arm
# columns (x 2-4 and 11-13 front/back) empty; arms are drawn per pose and outlined only into
# empty pixels, so an arm against the torso shares its edge instead of getting a second outline.
TORSO_S = [
    "...omuttttTMo...",
    ".....ultttT.....",
    ".....utlttT.....",
    ".....uttltT.....",
    ".....aayaaa.....",
    ".....pppPPP.....",
]
TORSO_N = [
    "...omuttttTMo...",
    ".....mmmmmM.....",
    ".....mMmmMM.....",
    ".....uttltT.....",
    ".....aaaaaa.....",
    ".....pppPPP.....",
]
TORSO_E = [
    "....ommmttto....",
    "....ommltTTo....",
    "....oMutlTTo....",
    "....oMuttTTo....",
    "....oaaaaayo....",
    "....oppppppo....",
]
# Legs as in ARCRPG: the jeans are one block as wide as the torso with a darker seam down the
# middle, and the shoes are 3 wide. On a step one foot lifts a row.
LEGS_S = [
    ["....opppPPPo....",
     "....oppPPpPo....",
     "....oppPPpPo....",
     "....okkkkkko....",
     "....oooooooo...."],
    ["....opppPPPo....",
     "....oppPPpPo....",
     "....okkkPpPo....",
     "....ooookkko....",
     "................"],
]
LEGS_E = [
    ["....opppPPo.....",
     "....opppPPo.....",
     "....opppPPo.....",
     "....okkkkkko....",
     "....oooooooo...."],
    ["....opppPPo.....",
     "...opppoPPPo....",
     "..opppo.oPPPo...",
     "..okkko.okkkko..",
     "..ooooo.oooooo.."],
]


def legs_frames(view):
    if view == 'E':
        stand, a = LEGS_E
        b = [row.translate(str.maketrans('pP', 'Pp')) for row in a]   # same stride, other leg lit
        return [stand, a, b]
    stand, a = LEGS_S
    return [stand, a, [row[::-1] for row in a]]


class Frame:
    def __init__(self):
        self.px = [['.'] * FW for _ in range(FH)]

    def paste(self, rows, y0):
        for dy, row in enumerate(rows):
            assert len(row) == FW, (row, len(row))
            for x, c in enumerate(row):
                if c != '.':
                    self.px[y0 + dy][x] = c

    def put(self, x, y, c):
        if 0 <= x < FW and 0 <= y < FH:
            self.px[y][x] = c

    def get(self, x, y):
        return self.px[y][x] if 0 <= x < FW and 0 <= y < FH else '.'

    def image(self):
        """Edge markers draw as nothing; everything moves down a row (DROP) so the feet, whose
        bottom row in the grids is all edge marker, stand on the frame's bottom edge."""
        im = Image.new('RGBA', (FW, FH))
        rows = [['.'] * FW] * DROP + self.px[:FH - DROP]
        im.putdata([PAL[c] if c not in ('.', OUTLINE) else (0, 0, 0, 0) for row in rows for c in row])
        return im


def limb(frame, cells):
    """Draws cells {(x, y): colour} and outlines them only where they meet empty pixels."""
    for (x, y), c in cells.items():
        frame.put(x, y, c)
    for (x, y) in cells:
        for ox, oy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            if frame.get(x + ox, y + oy) == '.':
                frame.put(x + ox, y + oy, 'o')


def column(x, y0, y1, lit, hand_at=None):
    """A 2px arm hanging from the shoulder at row y0 to y1: shirt at the shoulder, sleeve, and a
    bare hand on the last two rows (unless hand_at moves it)."""
    cells = {}
    for y in range(y0, y1 + 1):
        if y == y0:
            a, b = ('m', 'm') if lit else ('M', 'M')
        elif y >= y1 - 1 and hand_at is None and y > y0 + 1:   # a 2-row hand, as in ARCRPG
            a, b = ('s', 'S') if lit else ('S', 'S')
        else:
            a, b = ('c', 'C') if lit else ('D', 'C')   # the shaded arm's inner edge parts it from the body
        cells[(x, y)], cells[(x + 1, y)] = a, b
    return cells


# ------------------------------------------------------------------ poses

HEAD_ROWS = {'S': HEAD_S, 'N': HEAD_N, 'E': HEAD_E}
TORSO_ROWS = {'S': TORSO_S, 'N': TORSO_N, 'E': TORSO_E}

# Where the hands close around a held tool, per view (frame coordinates).
HOLD = {'S': (7, 16), 'E': (11, 16), 'N': (7, 13)}


def base(view, f):
    fr = Frame()
    fr.paste(HEAD_ROWS[view], 1)
    fr.paste(TORSO_ROWS[view], 13)
    fr.paste(legs_frames(view)[f], 19)
    return fr


def walk(view, f):
    fr = base(view, f)
    swing = [0, 1, -1][f]
    if view in 'SN':
        limb(fr, column(3, 14, 17 - swing, lit=True))
        limb(fr, column(11, 14, 17 + swing, lit=False))
    else:
        # the near arm swings: the hand moves a pixel forward or back of the hip
        cells = column(7, 14, 16, lit=True)
        cells[(7 + swing, 17)], cells[(8 + swing, 17)] = 's', 'S'
        limb(fr, cells)
    return fr


def hold_cells(view):
    hx, hy = HOLD[view]
    if view == 'S':        # forearms come in across the belly; the hands meet on the shaft
        cells = column(3, 14, hy, lit=True, hand_at=True)
        cells.update(column(11, 14, hy, lit=False, hand_at=True))
        cells[(5, hy)], cells[(10, hy)] = 'C', 'C'
        for x in range(hx - 1, hx + 3):
            cells[(x, hy)] = 's' if x < hx + 2 else 'S'
        return cells
    if view == 'E':        # the near arm reaches forward to the hand at the front of the body
        cells = column(7, 14, 15, lit=True, hand_at=True)
        cells[(9, 15)], cells[(10, 15)], cells[(10, 16)] = 'c', 'C', 'C'
        for dx in (0, 1):
            for dy in (0, 1):
                cells[(hx + dx, hy + dy)] = 's' if dx == 0 else 'S'
        return cells
    # from behind: the arms bend forward, hands out of sight in front
    cells = column(3, 14, 15, lit=True, hand_at=True)
    cells.update(column(11, 14, 15, lit=False, hand_at=True))
    return cells


def hold(view, f):
    fr = base(view, f)
    limb(fr, hold_cells(view))
    return fr


def hands_over(view):
    """Just the hands of the hold pose, drawn again on top of the tool so they grip it."""
    fr = Frame()
    if view == 'N':
        return fr
    for (x, y), c in hold_cells(view).items():
        if c in 'sS':
            fr.put(x, y, c)
    return fr


def lift(view, f):
    fr = base(view, f)
    if view in 'SN':
        # raised arms run up the sides of the head, hands level with its top
        for x0, lit in ((1, True), (13, False)):
            cells = {}
            for y in range(3, 15):
                if y <= 4:
                    a, b = ('s', 'S') if lit else ('S', 'S')
                elif y >= 12:
                    a, b = ('m', 'm') if lit else ('M', 'M')
                else:
                    a, b = ('c', 'C') if lit else ('C', 'C')
                cells[(x0, y)], cells[(x0 + 1, y)] = a, b
            sx = (3, 4) if lit else (11, 12)            # the shoulder joining arm to torso
            for x in sx:
                cells[(x, 14)] = 'm' if lit else 'M'
            limb(fr, cells)
    else:
        # the near arm rises past the back of the head, red sleeve over brown hair
        cells = {}
        for y in range(3, 15):
            a, b = ('s', 'S') if y <= 4 else ('m', 'm') if y >= 13 else ('c', 'C')
            cells[(5, y)], cells[(6, y)] = a, b
        limb(fr, cells)
    return fr


# ------------------------------------------------------------------ held tools

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from tree_art import WOOD, LASHING  # noqa: E402  the one timber palette
WOOD_L, WOOD_D = WOOD['ramp'][3], WOOD['ramp'][1]
STONE = [hexc('2f3240'), hexc('5f6375'), hexc('8a8e9e'), hexc('a9adba')]   # knapped stone: edge light, not polished


GROUND = [hexc('3b3836'), hexc('5a5550'), hexc('7a746c'), hexc('948d82')]     # ground stone: duller, warmer than knapped
BRONZE = [hexc('4a2f1c'), hexc('7a5230'), hexc('a3743e'), hexc('c49a5c')]     # cast bronze, dull from the forge
STEEL = [hexc('2a2e36'), hexc('4e5560'), hexc('7c8590'), hexc('b0b8c0')]      # forged steel: cold, a bright worked edge
METAL_HEADS = ('bronze_axe', 'steel_axe', 'bronze_pick', 'steel_pick')                       # a socket collar, not cord


def _head(rows):
    """rows: {v: {u: shade index}} -> {(u, v): index}."""
    return {(u, v): i for v, us in rows.items() for u, i in us.items()}


# (u, v) -> palette index. u = cells back from the tip along the shaft (negative = past it);
# v = cells out from the shaft on the blade side (2 = first cell past the 2px shaft; -1 = far side).
HEADS = {
    # ground-stone axe: a heavier, blunter wedge than the knapped one, three wraps of cord
    'stone_axe': (_head({2: {0: 1, 1: 1, 2: 0, 3: 1}, 3: {-1: 1, 0: 2, 1: 2, 2: 1, 3: 2, 4: 1},
                         4: {-2: 1, -1: 2, 0: 2, 1: 2, 2: 2, 3: 2, 4: 1}, 5: {-1: 3, 0: 3, 1: 3, 2: 3, 3: 2},
                         -1: {1: 1, 2: 0}}), GROUND, (1, 2, 3)),
    # cast bronze axe: a flared blade on a socket, a thin bright edge, a collar instead of cord
    'bronze_axe': (_head({2: {0: 1, 1: 1, 2: 1}, 3: {-1: 1, 0: 2, 1: 2, 2: 1}, 4: {-2: 2, -1: 2, 0: 2, 1: 2, 2: 2, 3: 1},
                          5: {-2: 3, -1: 3, 0: 3, 1: 3, 2: 3, 3: 2, 4: 2}, -1: {0: 1, 1: 0}}), BRONZE, (1, 2)),
    # stone hammer: a squared block across the shaft, both faces, lit on top
    'stone_hammer': (_head({-2: {-1: 1, 0: 0, 1: 0, 2: 0}, -1: {-1: 2, 0: 1, 1: 1, 2: 0},
                            2: {-1: 2, 0: 2, 1: 1, 2: 1}, 3: {-1: 3, 0: 2, 1: 2, 2: 1}}), GROUND, (3,)),
    # flint sickle: a short crescent hooking back from the tip, edge on the inside curve
    'sickle': (_head({2: {-1: 2, 0: 1}, 3: {-2: 2, -1: 1}, 4: {-2: 3, -1: 2, 0: 1}, 5: {-1: 3, 0: 3, 1: 2, 2: 1},
                      6: {2: 3, 3: 2}}), STONE, (1, 2)),
    # steel axe: a long bearded blade, narrow at the socket and dropping low, bright worked edge
    'steel_axe': (_head({2: {0: 1, 1: 1, 2: 1, 3: 1}, 3: {-1: 1, 0: 2, 1: 2, 2: 1, 3: 1, 4: 1}, 4: {-1: 2, 0: 2, 1: 2, 2: 2, 3: 2, 4: 1, 5: 1},
                         5: {-1: 3, 0: 3, 1: 3, 2: 3, 3: 3, 4: 3, 5: 2}, -1: {0: 1, 1: 0}}), STEEL, (1, 2)),
    # bronze pick: a curved bar across the shaft end, drawn to a point both ways
    'bronze_pick': (_head({5: {2: 1}, 4: {1: 2, 2: 1}, 3: {0: 2, 1: 2}, 2: {0: 3, 1: 2}, 1: {0: 3}, 0: {0: 3},
                           -1: {0: 3, 1: 2}, -2: {0: 2, 1: 2}, -3: {1: 2, 2: 1}, -4: {2: 1}}), BRONZE, (2, 3)),
    # steel pick: a long straight spike one way, a short chisel blade the other, bright worked points
    'steel_pick': (_head({5: {1: 1}, 4: {0: 2, 1: 1}, 3: {0: 2, 1: 2}, 2: {0: 3, 1: 2}, 1: {0: 3}, 0: {0: 3},
                          -1: {0: 3, 1: 2}, -2: {0: 2, 1: 2}, -3: {0: 2, 1: 1, 2: 1}}), STEEL, (2, 3)),
    # stone hoe: a flat plate set square across the shaft end, digging edge outward
    'hoe': (_head({2: {0: 1, 1: 1}, 3: {-1: 2, 0: 2, 1: 1}, 4: {-1: 2, 0: 2, 1: 1}, 5: {-1: 3, 0: 3, 1: 2}}), GROUND, (1, 2)),
}

REACH = {'S': 13, 'N': 14, 'E': 13}                    # grip to tip, for this 16x24 character


def tool_cell(kind, view, reach=None, blade_flip=False):
    """One held tool in a TOOL_CELL square, grip at TOOL_GRIP. reach = pixels from grip to tip
    (other characters pass their own; tools/object_art.py uses a shorter one for the 16x16 body).
    blade_flip puts the axe blade on the other side of the shaft (right instead of left, or up
    instead of down when facing east)."""
    im = Image.new('RGBA', (TOOL_CELL, TOOL_CELL))
    p = im.load()
    gx, gy = TOOL_GRIP
    r = reach or REACH[view]
    if view == 'S':                                    # pointing down the screen, butt just above the hands
        for y in range(gy - 2, gy + r):
            p[gx, y], p[gx + 1, y] = WOOD_L, WOOD_D
        tip = (gx, gy + r)
        p[gx, gy + r] = WOOD_D
    elif view == 'N':                                  # pointing up, held upright in front
        for y in range(gy - r, gy + 3):
            p[gx, y], p[gx + 1, y] = WOOD_L, WOOD_D
        tip = (gx, gy - r)
    else:                                              # pointing east
        for x in range(gx - 2, gx + r + 1):
            p[x, gy], p[x, gy + 1] = WOOD_L, WOOD_D
        tip = (gx + r, gy)
    if kind == 'crude_axe':
        # a knapped stone hatchet head lashed to one side of the far end: a narrow neck at the
        # shaft that fans out to a long, bright cutting edge, no outline ring, so it reads sharp.
        # Local coordinates: u runs back from the tip along the shaft (negative = past the tip),
        # v away from the shaft (blade side positive).
        tx, ty = tip
        rows = {2: range(0, 3), 3: range(-1, 4), 4: range(-2, 5)}  # v -> u span: neck, body, edge
        wedge = {(u, v) for v, us in rows.items() for u in us}
        butt = {(1, -1), (2, -1)}                                  # a small poll behind the shaft
        def place(u, v):
            if view == 'E':
                # the shaft fills rows gy and gy+1; v = 2 is the first row past it on the blade side
                return (tx - u, gy + 1 - v) if blade_flip else (tx - u, gy + v)
            x0 = gx + v if blade_flip else gx + 1 - v     # blade toward the left (lit) side unless flipped
            return (x0, ty + u) if view == 'N' else (x0, ty - u)
        for (u, v) in wedge | butt:
            if v == 4:
                c = STONE[2] if u in (-2, 4) else STONE[3]           # the edge, its two points a step down
            elif v == 2 and u == 2:
                c = STONE[0]                                         # shade where the neck meets the lashing
            elif v == 3:
                c = STONE[1] if u == 3 else STONE[2]
            elif v < 0:
                c = STONE[0] if u == 2 else STONE[1]
            else:
                c = STONE[1]
            p[place(u, v)] = c
        for k in (1, 2):                               # lashing over the shaft
            if view == 'E':
                p[tx - k, gy], p[tx - k, gy + 1] = LASHING[0], LASHING[1]
            else:
                y = ty + k if view == 'N' else ty - k
                p[gx, y], p[gx + 1, y] = LASHING[0], LASHING[1]
    elif kind in HEADS:
        # Later tools share the same grammar: a head in local (u, v) cells, u back from the tip
        # along the shaft, v out from it (blade side positive; -1 is the far side of the shaft).
        tx, ty = tip
        shape, pal, wraps = HEADS[kind]
        def place(u, v):
            if view == 'E':
                return (tx - u, gy + 1 - v) if blade_flip else (tx - u, gy + v)
            x0 = gx + v if blade_flip else gx + 1 - v
            return (x0, ty + u) if view == 'N' else (x0, ty - u)
        for (u, v), i in shape.items():
            x, y = place(u, v)
            if 0 <= x < TOOL_CELL and 0 <= y < TOOL_CELL:
                p[x, y] = pal[i]
        for k in wraps:                                # lashing or a metal collar over the shaft
            metal = kind in METAL_HEADS
            band = pal if metal else LASHING
            if view == 'E':
                p[tx - k, gy], p[tx - k, gy + 1] = band[-1 if metal else 0], band[1]
            else:
                y = ty + k if view == 'N' else ty - k
                p[gx, y], p[gx + 1, y] = band[-1 if metal else 0], band[1]
    # soft outline on the shaft's open ends only (the long sides already carry the dark wood)
    return im


def tool_sheet(kind):
    sheet = Image.new('RGBA', (TOOL_CELL * 3, TOOL_CELL))
    for i, v in enumerate('SEN'):
        sheet.alpha_composite(tool_cell(kind, v), (i * TOOL_CELL, 0))
    return sheet


# ------------------------------------------------------------------ build

def build():
    sheet = Image.new('RGBA', (FW * 3, FH * 12))
    views = 'SEN'
    for r, v in enumerate(views):
        for f in range(3):
            sheet.alpha_composite(walk(v, f).image(), (f * FW, r * FH))
            sheet.alpha_composite(hold(v, f).image(), (f * FW, (3 + r) * FH))
            sheet.alpha_composite(lift(v, f).image(), (f * FW, (6 + r) * FH))
            sheet.alpha_composite(hands_over(v).image(), (f * FW, (9 + r) * FH))
    out = os.path.join(CONTENT, 'characters', 'blend')
    os.makedirs(out, exist_ok=True)
    sheet.save(os.path.join(out, 'player.png'))
    meta = {
        'frameW': FW, 'frameH': FH,
        'cycle': [0, 1, 0, 2],
        'hold': {v: [HOLD[v][0], HOLD[v][1] + DROP] for v in views},
        'toolGrip': list(TOOL_GRIP),
        'toolBehind': ['N'],
    }
    with open(os.path.join(out, 'player.json'), 'w') as f:
        json.dump(meta, f, indent=2)
    tools = {}
    for kind in ('stick', 'crude_axe'):
        tools[kind] = tool_sheet(kind)
        tools[kind].save(os.path.join(CONTENT, 'objects', 'blend', f'held_{kind}.png'))
    return sheet, tools


def preview(sheet, tools, path):
    """Each pose, plus each tool in the hands, on grass (verification only; the game draws its own)."""
    grass = (79, 184, 90, 255)
    cols, rows = 12, 4
    cw, ch = 40, 48
    im = Image.new('RGBA', (cols * cw, rows * ch), grass)

    def frame(row, f):
        return sheet.crop((f * FW, row * FH, f * FW + FW, row * FH + FH))

    for c in range(cols):
        v, f = 'SEWN'[c // 3], c % 3
        vi = {'S': 0, 'E': 1, 'W': 1, 'N': 2}[v]
        flip = v == 'W'
        for r, kind in enumerate([None, 'stick', 'crude_axe', 'lift']):
            ox, oy = c * cw + 12, r * ch + 20
            pose = 0 if kind is None else 6 if kind == 'lift' else 3
            body = frame(pose + vi, f)
            hands = frame(9 + vi, f)
            if flip:
                body, hands = body.transpose(Image.FLIP_LEFT_RIGHT), hands.transpose(Image.FLIP_LEFT_RIGHT)
            layers = [(body, (ox, oy))]
            if kind in ('stick', 'crude_axe'):
                t = tools[kind].crop((vi * TOOL_CELL, 0, vi * TOOL_CELL + TOOL_CELL, TOOL_CELL))
                hx, hy = HOLD['E' if v == 'W' else v]
                hy += DROP
                gx, gy = TOOL_GRIP
                if flip:
                    t = t.transpose(Image.FLIP_LEFT_RIGHT)
                    hx, gx = FW - 1 - hx, TOOL_CELL - 1 - gx
                at = (ox + hx - gx, oy + hy - gy)
                layers = [(t, at), (body, (ox, oy))] if v == 'N' else [(body, (ox, oy)), (t, at), (hands, (ox, oy))]
            for img, pos in layers:
                im.alpha_composite(img, pos)
    im.resize((im.width * 4, im.height * 4), Image.NEAREST).save(path)


if __name__ == '__main__':
    ap = argparse.ArgumentParser()
    ap.add_argument('--preview')
    a = ap.parse_args()
    s, t = build()
    if a.preview:
        os.makedirs(a.preview, exist_ok=True)
        preview(s, t, os.path.join(a.preview, 'character.png'))
    print('wrote characters/blend/player.png, player.json, objects/blend/held_*.png')
