#!/usr/bin/env python3
"""Checks that the player and whatever he carries always touch: no gaps.

    cd TileGame && NP_STYLE=blend NP_POSES=/tmp/poses.png dotnet run
    python3 tools/check_poses.py /tmp/poses.png

The game draws one cell per carry case x facing x walk frame (NP_POSES). In every cell, the solid
pixels (alpha 200 and up; soft shadows don't count) must form a single 8-connected shape.
Exits 1 and lists the cells that split apart.
"""
import sys

from PIL import Image

CW, CH = 48, 64
HELD = ['nothing', 'stick', 'crude axe', 'flint', 'log', 'board stack', 'boulder', 'stone axe', 'bronze axe',
        'stone hammer', 'sickle', 'hoe', 'copper ingot', 'kiln', 'minecart']
FACINGS = ['S', 'E', 'W', 'N']
FRAMES = ['stand', 'step A', 'step B', 'wind-up', 'swing', 'strike']


def components(px, x0, y0):
    solid = {(x, y) for y in range(y0, y0 + CH) for x in range(x0, x0 + CW) if px[x, y][3] >= 200}
    count, seen = 0, set()
    for start in solid:
        if start in seen:
            continue
        count += 1
        stack = [start]
        seen.add(start)
        while stack:
            x, y = stack.pop()
            for dx in (-1, 0, 1):
                for dy in (-1, 0, 1):
                    q = (x + dx, y + dy)
                    if q in solid and q not in seen:
                        seen.add(q)
                        stack.append(q)
    return count, len(solid)


def main(path):
    im = Image.open(path).convert('RGBA')
    px = im.load()
    cols, rows = im.width // CW, im.height // CH
    bad = []
    for r in range(rows):
        for c in range(cols):
            n, size = components(px, c * CW, r * CH)
            label = f'{HELD[r]:12} facing {FACINGS[c // len(FRAMES)]} {FRAMES[c % len(FRAMES)]}'
            if size == 0:
                bad.append(f'{label}: nothing drawn')
            elif n != 1:
                bad.append(f'{label}: {n} separate pieces')
    print(f'{rows * cols} cases checked, {len(bad)} with gaps')
    for b in bad:
        print('  ' + b)
    return 1 if bad else 0


if __name__ == '__main__':
    sys.exit(main(sys.argv[1]))
