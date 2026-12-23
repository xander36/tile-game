#!/usr/bin/env python3
"""Rewrites TileGame/Content/data/game.json in its hand-kept layout: one object, rule or recipe per
line, names padded into columns.     python3 tools/fmt_game_json.py"""
import collections
import json
import os

P = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'TileGame', 'Content', 'data', 'game.json')


def c(v):
    return json.dumps(v, separators=(', ', ': '))


def main():
    d = json.load(open(P), object_pairs_hook=collections.OrderedDict)
    out = ['{', f'  "_about": {c(d["_about"])},']
    keys = [k for k in d if k != '_about']
    for ki, k in enumerate(keys):
        v = d[k]
        end = ',' if ki < len(keys) - 1 else ''
        out.append('')
        if isinstance(v, list):
            out.append(f'  {c(k)}: [')
            out += [f'    {c(r)}' + (',' if i < len(v) - 1 else '') for i, r in enumerate(v)]
            out.append('  ]' + end)
            continue
        out.append(f'  {c(k)}: {{')
        w = max(len(c(n)) for n in v) + 1
        items = list(v.items())
        for i, (n, e) in enumerate(items):
            sep = ',' if i < len(items) - 1 else ''
            if isinstance(e, list):            # a station's plans
                out.append(f'    {c(n)}: [')
                nw = max(len(c(r.get('name', ''))) for r in e) + 1
                ow = max(len(c(r.get('out', ''))) for r in e) + 1
                for j, r in enumerate(e):
                    rest = collections.OrderedDict((a, b) for a, b in r.items() if a not in ('name', 'out'))
                    body = f'"name": {(c(r["name"]) + ",").ljust(nw)} "out": {(c(r["out"]) + ",").ljust(ow)} ' + c(rest)[1:-1]
                    out.append(f'      {{{body}}}' + (',' if j < len(e) - 1 else ''))
                out.append('    ]' + sep)
            else:
                out.append(f'    {(c(n) + ":").ljust(w)} {c(e)}{sep}')
        out.append('  }' + end)
    out.append('}')
    open(P, 'w').write('\n'.join(out) + '\n')


if __name__ == '__main__':
    main()
