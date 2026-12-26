#!/usr/bin/env python3
"""Draws the blend-style objects, items and dungeon tiles for No Pockets. Every pixel is drawn
here. The stick and axe sheets keep the original layout; their dropped icon and carry poses are
all drawn by the one tool drawer in tools/character_art.py, so dropped and carried match.

    python3 tools/object_art.py                  # writes TileGame/Content/objects/blend/*.png
                                                 # and TileGame/Content/terrain/blend/dungeon_tiles.png
    python3 tools/object_art.py --preview DIR    # also writes an enlarged preview

Same conventions as tools/tree_art.py: light from the top left, short hue-shifted ramps, a soft
dark outline in the object's own colour (never black), a soft cast shadow on the ground.
"""
import argparse
import math
import os
import sys

from PIL import Image

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from tree_art import Canvas, ground_shadow, hexc, noise, shade_index, CUT, BARK, LIGHT, WOOD, SHADOW  # noqa: E402

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
CONTENT = os.path.join(ROOT, 'TileGame', 'Content')
OUT = os.path.join(CONTENT, 'objects', 'blend')

# WOOD comes from tree_art, shared with the trees, stumps and tool handles.
ROCK = dict(outline=hexc('33353b'), ramp=[hexc('4c4f56'), hexc('676a70'), hexc('80838a'),
                                          hexc('9a9ca0'), hexc('b0b2b4')])   # matches the stone ground
FLINT = dict(outline=hexc('0c0d14'), ramp=[hexc('161822'), hexc('262a3a'), hexc('3c4258'),
                                           hexc('e4ecff')])   # near-black glass, a white glint


def outline_shape(cv, cells, pal, lit_soft=True):
    """Outline the shape's own edge pixels; on the lit top-left side use the darkest fill instead."""
    for (x, y) in cells:
        out = [(x + ox, y + oy) not in cells for ox, oy in ((-1, 0), (0, -1), (1, 0), (0, 1))]
        if not any(out):
            continue
        if lit_soft and (out[0] or out[1]) and not (out[2] or out[3]):
            cv.put(x, y, pal['ramp'][0])
        else:
            cv.put(x, y, pal['outline'])


def ellipse_cells(cx, cy, rx, ry, w=16, h=16):
    return {(x, y) for y in range(h) for x in range(w)
            if ((x + 0.5 - cx) / rx) ** 2 + ((y + 0.5 - cy) / ry) ** 2 <= 1}


def cut_face(cv, cx, cy, rx, ry):
    face = ellipse_cells(cx, cy, rx, ry, cv.w, cv.h)
    for (x, y) in face:
        r = math.hypot((x + 0.5 - cx) / rx, (y + 0.5 - cy) / ry)
        c = CUT[3] if r < 0.45 else CUT[2] if r < 0.8 else CUT[1]
        if 0.5 < r < 0.7:
            c = CUT[1]
        if r < 0.2:
            c = CUT[0]
        cv.put(x, y, c)
    for (x, y) in face:
        if any((x + ox, y + oy) not in face for ox, oy in ((1, 0), (-1, 0), (0, -1), (0, 1))):
            cv.put(x, y, BARK['ramp'][2] if x + 0.5 < cx and y + 0.5 < cy else BARK['outline'])
    return face


# ------------------------------------------------------------------ world objects (16x16)

def log(shadow=True):
    """A log lying left to right, cut end facing the viewer's left, bark lit along its top."""
    cv = Canvas(16, 16)
    if shadow:
        ground_shadow(cv, 9.0, 12.6, 7.4, 1.9)
    body = {(x, y) for x in range(3, 15) for y in range(5, 13)}   # 8 rows thick: a trunk's width
    body |= {(15, y) for y in range(6, 12)}
    ramp = BARK['ramp']
    for (x, y) in body:
        t = (y - 5) / 7                                    # 0 top (lit) .. 1 bottom
        v = 0.95 - 0.85 * t + 0.08 * (noise(x // 3, y, 5) - 0.5)
        c = ramp[shade_index(v, len(ramp))]
        if y in (7, 9, 11) and (x + y) % 5 in (0, 1):
            c = ramp[0]                                    # bark furrows
        cv.put(x, y, c)
    outline_shape(cv, body, dict(outline=BARK['outline'], ramp=ramp))
    cut_face(cv, 3.5, 9.0, 2.8, 4.1)
    return cv


def board_stack(shadow=True):
    """Three planks stacked, each a lit top face over a darker front face, slightly offset."""
    cv = Canvas(16, 16)
    if shadow:
        ground_shadow(cv, 8.8, 14.0, 7.6, 1.8)
    ramp = WOOD['ramp']
    for k, (x0, x1, y0) in enumerate([(1, 13, 10), (2, 14, 7), (1, 13, 4)]):   # bottom to top
        cells = {(x, y) for x in range(x0, x1 + 1) for y in range(y0, y0 + 4)}
        for (x, y) in cells:
            top = y < y0 + 2
            c = ramp[3] if top else ramp[1]
            if top and y == y0 and x < x0 + 6:
                c = ramp[4]                                # light catches the near end
            if not top and (x - x0) % 6 == 5:
                c = ramp[0]                                # plank end grain on the front
            if top and noise(x, y, 11 + k) > 0.86:
                c = ramp[2]                                # grain flecks
            cv.put(x, y, c)
        outline_shape(cv, cells, WOOD)
    return cv


def table():
    """A plank table in 3/4 view: top face with board seams, a front apron, two legs."""
    cv = Canvas(16, 16)
    ground_shadow(cv, 8.8, 14.4, 7.4, 1.7)
    ramp = WOOD['ramp']
    legs = {(x, y) for x in (2, 3, 12, 13) for y in range(11, 16)}
    for (x, y) in legs:
        cv.put(x, y, ramp[1] if x in (2, 12) else ramp[0])
    outline_shape(cv, legs, WOOD, lit_soft=False)
    top = {(x, y) for x in range(0, 16) for y in range(3, 10)}
    apron = {(x, y) for x in range(1, 15) for y in range(10, 12)}
    for (x, y) in top:
        c = ramp[3]
        if y in (5, 7):
            c = ramp[2]                                    # seams between boards
        if (x + 2 * y) % 11 == 0:
            c = ramp[2]
        if y == 3 or (x < 5 and y == 4):
            c = ramp[4]
        cv.put(x, y, c)
    for (x, y) in apron:
        cv.put(x, y, ramp[1] if y == 10 else ramp[0])
    outline_shape(cv, top | apron, WOOD)
    return cv


def boulder(shadow=True):
    """A rounded rock built from three lumps (back to front), each lit from the top left."""
    cv = Canvas(16, 16)
    if shadow:
        ground_shadow(cv, 9.2, 13.4, 7.6, 2.0)
    lumps = [(8.4, 7.0, 5.6, 4.6), (5.0, 10.0, 4.6, 3.8), (11.0, 10.2, 4.6, 3.6)]
    owner = {}
    for k, (cx, cy, rx, ry) in enumerate(lumps):
        for (x, y) in ellipse_cells(cx, cy, rx, ry):
            if y <= 13:
                owner[(x, y)] = k
    ramp, n = ROCK['ramp'], len(ROCK['ramp'])
    for (x, y), k in owner.items():
        cx, cy, rx, ry = lumps[k]
        dx, dy = (x + 0.5 - cx) / rx, (y + 0.5 - cy) / ry
        v = 0.4 + 0.42 * -(dx * LIGHT[0] + dy * LIGHT[1]) - 0.1 * (y / 13)
        idx = shade_index(v, n)
        if owner.get((x, y + 1), -1) > k or owner.get((x, y - 1), -1) > k or owner.get((x - 1, y - 1), -1) > k:
            idx = min(idx, 1)                              # crease where lumps meet
        cv.put(x, y, ramp[idx])
    for (x, y) in ((9, 9), (10, 10), (10, 11), (11, 12)):  # one crack
        if (x, y) in owner:
            cv.put(x, y, ramp[0])
    outline_shape(cv, set(owner), ROCK)
    return cv


# ------------------------------------------------------------------ small items

def flint():
    """An 8x8 knapped flint shard: near-black glass, tip at the top right, with a white glint
    along the ridge. Black, sharp and shiny, so it never passes for stone (a round grey cobble)."""
    cv = Canvas(8, 8)
    rows = {0: (6, 6), 1: (5, 6), 2: (4, 6), 3: (3, 6), 4: (2, 6), 5: (1, 5), 6: (1, 4)}
    shape = {(x, y) for y, (a, b) in rows.items() for x in range(a, b + 1)}
    ramp = FLINT['ramp']
    for (x, y) in shape:
        d = x + y                                          # the ridge runs along x + y = 7
        c = ramp[2] if d < 7 else ramp[3] if d == 7 and 3 <= x <= 5 else ramp[1] if d == 7 else ramp[0]
        cv.put(x, y, c)
    outline_shape(cv, shape, FLINT)
    return cv


def recolour_sheet(path, ground_rect, shaft, head):
    """Keep every opaque pixel's position; give it new colours. Inside the ground rect the item
    is shaded like the rest of the set (lit/shade by position along the item) and gets an
    outline; the carry poses below are only recoloured, so they still meet the player's hands."""
    src = Image.open(path).convert('RGBA')
    W, H = src.size
    cv = Canvas(W, H)
    sp = src.load()
    gx0, gy0, gx1, gy1 = ground_rect
    opaque = {(x, y) for y in range(H) for x in range(W) if sp[x, y][3] > 0 and sp[x, y][:3] != (255, 0, 255)}

    def is_head(c):                                        # the stone/metal part: greyish source pixels
        r, g, b = c[:3]
        return abs(r - g) < 24 and abs(g - b) < 24 and r > 70

    for (x, y) in opaque:
        c = sp[x, y]
        pal = head if is_head(c) else shaft
        ramp = pal['ramp']
        lum = sum(c[:3]) / 3
        idx = 1 if lum < 90 else 2 if lum < 150 else 3
        idx = min(idx, len(ramp) - 1)
        cv.put(x, y, ramp[idx][:3] + (c[3],))             # keep the source's transparency
    ground = {(x, y) for (x, y) in opaque if sp[x, y][3] == 255 and gx0 <= x < gx1 and gy0 <= y < gy1}
    for (x, y) in ground:                                  # outline around the ground sprite, in its rect
        for ox, oy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            nx, ny = x + ox, y + oy
            if gx0 <= nx < gx1 and gy0 <= ny < gy1 and (nx, ny) not in opaque:
                pal = head if is_head(sp[x, y]) else shaft
                cv.put(nx, ny, pal['outline'])
    return cv


# The 16x16 body's carry poses: where each view's tool sits on the item sheet, where its grip
# goes inside that rectangle (the original art's shaft end at the hand), grip-to-tip length, and
# which side the blade goes so it stays inside the rectangle.
CARRY_POSES = {
    'S': ((0, 20, 16, 32), (4, 14), 9, True),       # shaft near the left edge: blade to the right
    'N': ((0, 56, 16, 32), (10, 15), 8, False),
    'E': ((0, 92, 32, 16), (14, 10), 9, True),       # shaft low in a short rect: blade upward
}


def carry_poses(sheet, kind):
    """Repaints the carry poses with the same tool the 16x24 character holds (2px shaft, knapped
    stone head, lashing), shortened for the smaller body, grip at the original's hand point."""
    import character_art
    tx, ty = character_art.TOOL_GRIP
    for view, ((rx, ry, rw, rh), (gx, gy), reach, flip) in CARRY_POSES.items():
        cell = character_art.tool_cell(kind, view, reach, flip)
        pad = Image.new('RGBA', (rw + 64, rh + 64))          # room for the cell to hang off any side
        pad.alpha_composite(cell, (32 + gx - tx, 32 + gy - ty))
        sheet.paste((0, 0, 0, 0), (rx, ry, rx + rw, ry + rh))
        sheet.alpha_composite(pad.crop((32, 32, 32 + rw, 32 + rh)), (rx, ry))
    # The dropped item (top-left 8x16) is the very same tool, lying shaft-up with its head at the
    # top, plus a soft shadow on the ground beside it, so carried and dropped read as one object.
    cell = character_art.tool_cell(kind, 'N', 13)
    gx, gy = character_art.TOOL_GRIP
    upright = cell.crop((gx - 3, gy - 15, gx + 5, gy + 1))    # 8x16: blade, shaft, lashing, butt
    # Lying on the ground, not stuck upright in it: shear so the head leans right and the butt
    # left -- the same pixels as the carried tool, just laid down on a slant.
    icon = Image.new('RGBA', upright.size)
    for y in range(upright.height):
        shift = round(2 - y * 4 / (upright.height - 1))
        for x in range(upright.width):
            px = upright.getpixel((x, y))
            if px[3] and 0 <= x + shift < icon.width:
                icon.putpixel((x + shift, y), px)
    shadow = Image.new('RGBA', icon.size)
    ip, sp = icon.load(), shadow.load()
    for y in range(icon.height):
        for x in range(icon.width):
            if ip[x, y][3] and x + 1 < icon.width and y + 1 < icon.height and not ip[x + 1, y + 1][3]:
                sp[x + 1, y + 1] = SHADOW
    sheet.paste((0, 0, 0, 0), (0, 0, 16, 20))
    sheet.alpha_composite(shadow, (0, 0))
    sheet.alpha_composite(icon, (0, 0))
    return sheet


# ------------------------------------------------------------------ dungeon tiles (32x32 sheet)

def dungeon_sheet():
    """Same layout as dungeon_tiles.png: f floor at (0,0), a second floor at (16,0),
    d wall top at (0,16), D wall face with one course of top at (16,16)."""
    img = Image.new('RGBA', (32, 32))
    px = img.load()
    FLOOR = [hexc('3a3446'), hexc('4c4558'), hexc('5e566a'), hexc('72697e')]
    SLATE = [hexc('2a2a3a'), hexc('3a3b50'), hexc('4c4e66'), hexc('5e6180')]
    BRICK = [hexc('3e4054'), hexc('565a72'), hexc('6e7290'), hexc('8a8eaa')]
    MORTAR = hexc('26263a')

    def flagstones(ox, oy, seed):
        # wide slabs (16x8, every other row offset by 8), low contrast so walls stay the
        # loudest thing in the room: a dark seam, a lit top edge, a few worn specks
        for y in range(16):
            row, ry = divmod(y, 8)
            for x in range(16):
                rx = (x + (8 if row else 0) + 5 * seed) % 16
                if ry == 7 or rx == 15:
                    c = FLOOR[0]
                elif ry == 0:
                    c = FLOOR[2]
                else:
                    c = FLOOR[2] if noise(x, y, seed) > 0.93 else FLOOR[0] if noise(x, y, seed + 9) > 0.96 else FLOOR[1]
                px[ox + x, oy + y] = c

    def bricks(ox, oy, rows, top):
        pal = SLATE if top else BRICK
        for y in rows:
            for x in range(16):
                course, ry = y // 4, y % 4
                jx = (x + (4 if course % 2 else 0)) % 8
                if ry == 3 or jx == 7:
                    c = MORTAR
                elif ry == 0 or jx == 0:
                    c = pal[3]
                elif ry == 2:
                    c = pal[1]
                else:
                    c = pal[2]
                px[ox + x, oy + y] = c

    flagstones(0, 0, 1)
    flagstones(16, 0, 4)
    bricks(0, 16, range(16), True)                      # d: all top
    bricks(16, 16, range(4), True)                      # D: one course of top, then the face
    bricks(16, 16, range(4, 16), False)
    for x in range(16):                                 # the wall's base sits in shadow
        r, g, b, a = px[16 + x, 31]
        px[16 + x, 31] = (int(r * .7), int(g * .7), int(b * .7), a)
    return img


def build():
    os.makedirs(OUT, exist_ok=True)
    out = {
        'log': log().image(), 'board_stack': board_stack().image(), 'table': table().image(),
        'boulder': boulder().image(), 'flint': flint().image(),
        'stick': carry_poses(recolour_sheet(os.path.join(CONTENT, 'objects', 'stick.png'), (0, 0, 16, 16),
                                            WOOD, ROCK).image(), 'stick'),
        'crude_axe': carry_poses(recolour_sheet(os.path.join(CONTENT, 'objects', 'crude_axe.png'), (0, 0, 16, 16),
                                                WOOD, ROCK).image(), 'crude_axe'),
    }
    # carried overhead: the same art without its ground shadow
    out['log_carry'], out['board_stack_carry'], out['boulder_carry'] = \
        log(False).image(), board_stack(False).image(), boulder(False).image()
    for name, im in out.items():
        im.save(os.path.join(OUT, name + '.png'))
    d = dungeon_sheet()
    d.save(os.path.join(CONTENT, 'terrain', 'blend', 'dungeon_tiles.png'))
    out['dungeon_tiles'] = d
    return out


def preview(imgs, path):
    grass = (79, 184, 90, 255)
    tiles = ['log', 'board_stack', 'table', 'boulder']
    W = 16 * 6 + 8 * 2 + 40 + 32
    im = Image.new('RGBA', (W, 112), grass)
    x = 0
    for n in tiles:
        im.alpha_composite(imgs[n], (x, 0))
        x += 20
    im.alpha_composite(imgs['flint'], (x, 4))
    x += 12
    for n in ('stick', 'crude_axe'):
        im.alpha_composite(imgs[n], (x, 0))
        x += 28
    d = imgs['dungeon_tiles']
    room = Image.new('RGBA', (16 * 6, 16 * 4))
    f, f2, top, face = [d.crop(r) for r in ((0, 0, 16, 16), (16, 0, 32, 16), (0, 16, 16, 32), (16, 16, 32, 32))]
    for cx in range(6):
        room.alpha_composite(top, (cx * 16, 0))
        room.alpha_composite(face, (cx * 16, 16))
        for cy in (2, 3):
            room.alpha_composite(f if (cx + cy) % 3 else f2, (cx * 16, cy * 16))
    for i, n in enumerate(tiles):
        room.alpha_composite(imgs[n], (8 + i * 20, 40))
    im.alpha_composite(room, (0, 24))
    im.resize((im.width * 5, im.height * 5), Image.NEAREST).save(path)


if __name__ == '__main__':
    ap = argparse.ArgumentParser()
    ap.add_argument('--preview')
    a = ap.parse_args()
    imgs = build()
    if a.preview:
        os.makedirs(a.preview, exist_ok=True)
        preview(imgs, os.path.join(a.preview, 'objects.png'))
    print('wrote', ', '.join(sorted(imgs)))
