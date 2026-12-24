using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;

namespace TileGame.World;

// Builds a fresh overworld from a seed, as the same two text layers a hand-made map uses
// (MapLoader reads either). Ideas taken from Alexander's ARCRPG proc_gen experiments:
//
//  1. Rock (roguelike/processing.py): 50/50 noise smoothed by a cellular automaton -- with the
//     neighbour count fixed to skip the centre cell, ARCRPG counted it -- grown at half size and
//     scaled up 2x (map_writer.scale_level) so ridges come out broad, then smoothed again.
//  2. clean_up: no one-wide pockets or nubs, and no rock one tile tall, so every outcrop shows a
//     top and a face (map_writer.place_end_shaders: rock with open ground below is the face, M).
//  3. keep_largest_space, gentler: specks of open ground walled in are filled; every real pocket
//     is kept and joined to the start by a carved two-wide L hallway (roguelike/rooms.py), making
//     a tree of pockets rooted at the start (roguelike/grid/structure.py).
//  4. Lock and key (roguelike/grid/population.py), with this game's keys: the passes into the
//     first ring of pockets are choked with a thicket (an axe clears it), passes deeper in with a
//     rockfall (a hammer breaks it). Keys come before locks: the generator checks that a stick and
//     flint lie where you can walk at the start, stone and sticks where an axe gets you, and
//     everything else where a hammer gets you, and rerolls otherwise.
//
// What lies where follows the tech tree by walking distance from the start (as a share of the
// map's open ground, so it holds at any size): the home clearing has sticks, flint, stones, wild
// grain, a stand of tall grass and a small pond; woods and meadows with beasts ring it; the big
// lake (clay and reeds on its sand) and the copper and tin at cliff feet sit in the middle
// distance; coal and then iron only show in the far cliffs.
public sealed class GeneratedWorld
{
    public string[] Layer0, Layer1;
    public int Seed, Attempt;
    public Point Spawn;
    public int Pockets, Thickets, Rockfalls;
    public readonly List<string> Notes = new();
}

public static class WorldGen
{
    public const int DefaultW = 64, DefaultH = 44;

    private enum C : byte { Open, Rock, Water, Sand }

    public static GeneratedWorld Generate(int seed, int w = DefaultW, int h = DefaultH)
    {
        string why = "";
        for (int attempt = 0; attempt < 60; attempt++)
        {
            var world = new Builder(w, h, new Random(seed * 7919 + attempt)).Build(out why);
            if (world == null) continue;
            world.Seed = seed;
            world.Attempt = attempt;
            return world;
        }
        throw new InvalidOperationException($"worldgen: seed {seed} gave no good map in 60 tries (last: {why})");
    }

    private sealed class Builder
    {
        private readonly int W, H;
        private readonly Random R;
        private readonly C[,] g;
        private readonly char[,] obj;
        private readonly bool[,] pass;
        private int[,] dist;
        private Point spawn;
        private readonly List<(int Child, int Depth, List<(Point A, Point B)> Steps)> passes = new();
        private readonly GeneratedWorld world = new();
        private static readonly Point[] Four = { new(1, 0), new(-1, 0), new(0, 1), new(0, -1) };

        public Builder(int w, int h, Random r)
        {
            W = w; H = h; R = r;
            g = new C[w, h]; obj = new char[w, h]; pass = new bool[w, h];
        }

        private bool In(int x, int y) => x >= 0 && y >= 0 && x < W && y < H;
        private bool Rock(int x, int y) => !In(x, y) || g[x, y] == C.Rock;
        private bool Walk(int x, int y) => In(x, y) && (g[x, y] == C.Open || g[x, y] == C.Sand);

        public GeneratedWorld Build(out string why)
        {
            spawn = new Point(R.Next(9, Math.Max(10, W / 3)), R.Next(12, H - 12));
            MakeRock();
            Ridges();
            CleanUp();
            var pockets = Pockets(out int home);
            if (pockets[home].Count < 260) { why = "home pocket too small"; return null; }
            Connect(pockets, home);
            CleanUp(onlyThin: true);
            if (!Lake(R.Next(4, 6) + R.NextDouble(), 0.30, 0.65)) { why = "no room for the lake"; return null; }
            Lake(1.6 + R.NextDouble() * 0.6, 0.08, 0.2);           // the home pond (optional)
            Sand();
            dist = Distances(spawn, (x, y) => Walk(x, y));
            Locks();
            Populate();
            Unseal();
            if (world.Thickets == 0 || world.Rockfalls == 0) { why = "no gates"; return null; }
            if (Check() is { } bad) { why = bad; return null; }
            why = null;
            return Emit();
        }

        // ---------------------------------------------------------------- rock

        private void MakeRock()
        {
            int hw = W / 2, hh = H / 2;
            var r = new bool[hw, hh];
            bool Forced(int x, int y, out bool v)
            {
                v = true;
                if (x == 0 || y == 0 || x == hw - 1 || y == hh - 1) return true;
                int dx = x * 2 - spawn.X, dy = y * 2 - spawn.Y;
                if (dx * dx + dy * dy <= 64) { v = false; return true; }    // the home clearing stays open
                return false;
            }
            for (int y = 0; y < hh; y++)
                for (int x = 0; x < hw; x++)
                    r[x, y] = Forced(x, y, out var v) ? v : R.NextDouble() < 0.41;
            for (int pass = 0; pass < 4; pass++) r = Smooth(r, hw, hh, Forced);
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                    g[x, y] = r[Math.Min(hw - 1, x / 2), Math.Min(hh - 1, y / 2)] ? C.Rock : C.Open;
            bool Border(int x, int y, out bool v)
            {
                v = true;
                if (x < 2 || y < 2 || x >= W - 2 || y >= H - 2) return true;
                int dx = x - spawn.X, dy = y - spawn.Y;
                if (dx * dx + dy * dy <= 49) { v = false; return true; }
                return false;
            }
            var full = new bool[W, H];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                    full[x, y] = g[x, y] == C.Rock;
            for (int pass = 0; pass < 2; pass++) full = Smooth(full, W, H, Border);
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                    g[x, y] = Border(x, y, out var v) ? (v ? C.Rock : C.Open) : full[x, y] ? C.Rock : C.Open;
        }

        // Two ridges cross the map from top to bottom between the start and the far side, so the
        // ground falls into a home side, a middle and a far side: the passes Connect carves through
        // them become the gates (a thicket into the middle, a rockfall into the far side).
        private void Ridges()
        {
            for (int k = 1; k <= 2; k++)
            {
                double line = spawn.X + k * (W - spawn.X) / 3.0 + R.Next(-2, 3), x = line;
                double drift = 0;
                for (int y = 0; y < H; y++)
                {
                    drift = Math.Clamp(drift + (R.NextDouble() - 0.5) * 0.5, -0.7, 0.7);
                    x = Math.Clamp(x + drift + (line - x) * 0.12, spawn.X + 10, W - 6);   // wanders, but keeps to its line
                    int half = 1 + R.Next(2);
                    for (int dx = -half; dx <= half + 1; dx++)
                        if (In((int)x + dx, y)) g[(int)x + dx, y] = C.Rock;
                }
            }
        }

        private delegate bool ForcedCell(int x, int y, out bool value);

        // One cellular-automaton step: rock where 5+ of the 8 neighbours are rock, open where 3 or
        // fewer are, unchanged at 4 (off the map counts as rock).
        private static bool[,] Smooth(bool[,] r, int w, int h, ForcedCell forced)
        {
            var o = new bool[w, h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    if (forced(x, y, out var v)) { o[x, y] = v; continue; }
                    int n = 0;
                    for (int dy = -1; dy <= 1; dy++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            if (dx == 0 && dy == 0) continue;
                            int nx = x + dx, ny = y + dy;
                            if (nx < 0 || ny < 0 || nx >= w || ny >= h || r[nx, ny]) n++;
                        }
                    o[x, y] = n >= 5 || (n == 4 && r[x, y]);
                }
            return o;
        }

        // ARCRPG's clean_up, plus: rock must be at least two tiles tall (a top above its face).
        private void CleanUp(bool onlyThin = false)
        {
            for (int round = 0; round < 30; round++)
            {
                bool changed = false;
                for (int y = 1; y < H - 1; y++)
                    for (int x = 1; x < W - 1; x++)
                    {
                        if (pass[x, y]) continue;
                        int rock = Four.Count(d => Rock(x + d.X, y + d.Y));
                        if (g[x, y] == C.Open && !onlyThin && rock >= 3) { g[x, y] = C.Rock; changed = true; }
                        else if (g[x, y] == C.Rock && y < H - 2 && ((!onlyThin && rock <= 1) || (!Rock(x, y - 1) && !Rock(x, y + 1))))
                        { g[x, y] = C.Open; changed = true; }
                    }
                if (!changed) break;
            }
        }

        // ---------------------------------------------------------------- pockets and passes

        private List<List<Point>> Pockets(out int home)
        {
            var label = new int[W, H];
            var list = new List<List<Point>>();
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    if (g[x, y] != C.Open || label[x, y] != 0) continue;
                    var cells = Flood(new Point(x, y), (a, b) => g[a, b] == C.Open, label, list.Count + 1);
                    list.Add(cells);
                }
            home = label[spawn.X, spawn.Y] - 1;
            var keep = new List<List<Point>>();
            int newHome = -1;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].Count < 30 && i != home) { foreach (var p in list[i]) g[p.X, p.Y] = C.Rock; continue; }
                if (i == home) newHome = keep.Count;
                keep.Add(list[i]);
            }
            home = newHome;
            world.Pockets = keep.Count;
            return keep;
        }

        private List<Point> Flood(Point start, Func<int, int, bool> ok, int[,] label, int id)
        {
            var cells = new List<Point>();
            var q = new Queue<Point>();
            q.Enqueue(start); label[start.X, start.Y] = id;
            while (q.Count > 0)
            {
                var c = q.Dequeue();
                cells.Add(c);
                foreach (var d in Four)
                {
                    int nx = c.X + d.X, ny = c.Y + d.Y;
                    if (!In(nx, ny) || label[nx, ny] != 0 || !ok(nx, ny)) continue;
                    label[nx, ny] = id;
                    q.Enqueue(new Point(nx, ny));
                }
            }
            return cells;
        }

        // Prim's tree over the pockets from home: each step joins the not-yet-joined pocket whose
        // nearest edge tile is closest to the joined ground, by a carved two-wide L hallway.
        private void Connect(List<List<Point>> pockets, int home)
        {
            bool Edge(Point p) => Four.Any(d => Rock(p.X + d.X, p.Y + d.Y));
            var edges = pockets.Select(p => p.Where(Edge).ToList()).ToList();
            var joined = new List<(Point P, int Depth)>(edges[home].Select(p => (p, 0)));
            var left = Enumerable.Range(0, pockets.Count).Where(i => i != home).ToHashSet();
            while (left.Count > 0)
            {
                int bestI = -1, bestD = int.MaxValue; Point a = default, b = default; int depth = 0;
                foreach (int i in left)
                    foreach (var q in edges[i])
                        foreach (var (p, dp) in joined)
                        {
                            int d = Math.Abs(p.X - q.X) + Math.Abs(p.Y - q.Y);
                            if (d < bestD) { bestD = d; bestI = i; a = p; b = q; depth = dp + 1; }
                        }
                left.Remove(bestI);
                var steps = Carve(a, b);
                passes.Add((bestI, depth, steps));
                joined.AddRange(edges[bestI].Select(p => (p, depth)));
            }
        }

        private List<(Point, Point)> Carve(Point a, Point b)
        {
            var steps = new List<(Point, Point)>();
            bool xFirst = R.Next(2) == 0;
            var c = a;
            void Dig(Point p, Point side)
            {
                foreach (var q in new[] { p, p + side })
                    if (q.X > 1 && q.Y > 1 && q.X < W - 2 && q.Y < H - 2 && g[q.X, q.Y] == C.Rock) { g[q.X, q.Y] = C.Open; pass[q.X, q.Y] = true; }
                if (pass[p.X, p.Y] || pass[(p + side).X, (p + side).Y]) steps.Add((p, p + side));
            }
            for (int leg = 0; leg < 2; leg++)
            {
                if (xFirst == (leg == 0))
                    while (c.X != b.X) { c.X += Math.Sign(b.X - c.X); Dig(c, new Point(0, 1)); }
                else
                    while (c.Y != b.Y) { c.Y += Math.Sign(b.Y - c.Y); Dig(c, new Point(1, 0)); }
            }
            return steps;
        }

        // ---------------------------------------------------------------- water

        // A lake of about `radius` somewhere between the two shares of the walking distance from
        // home, on open ground clear of passes. Kept only if it cuts nothing off.
        private bool Lake(double radius, double nearQ, double farQ)
        {
            var d = Distances(spawn, (x, y) => Walk(x, y));
            var ranked = Ranked(d);
            int r = (int)Math.Ceiling(radius) + 2;
            var sites = ranked.Where((p, i) => i >= nearQ * ranked.Count && i <= farQ * ranked.Count && Clear(p, r))
                .OrderBy(_ => R.Next()).Take(12).ToList();
            foreach (var site in sites)
            {
                double phase = R.NextDouble() * Math.PI * 2, wob = 0.25 + R.NextDouble() * 0.2;
                var cells = new List<Point>();
                for (int y = site.Y - r; y <= site.Y + r; y++)
                    for (int x = site.X - r; x <= site.X + r; x++)
                    {
                        if (!In(x, y) || g[x, y] != C.Open || pass[x, y]) continue;
                        double ang = Math.Atan2(y - site.Y, x - site.X);
                        double edge = radius * (1 + wob * Math.Sin(ang * 3 + phase) * 0.8);
                        if (Math.Sqrt((x - site.X) * (x - site.X) + (y - site.Y) * (y - site.Y) * 1.3) <= edge) cells.Add(new Point(x, y));
                    }
                if (cells.Count < 4) continue;
                int before = Reach(spawn, (x, y) => Walk(x, y)).Count;
                foreach (var p in cells) g[p.X, p.Y] = C.Water;
                if (Reach(spawn, (x, y) => Walk(x, y)).Count == before - cells.Count) return true;
                foreach (var p in cells) g[p.X, p.Y] = C.Open;                 // it would cut ground off
            }
            return false;
        }

        private bool Clear(Point p, int r)
        {
            for (int y = p.Y - r; y <= p.Y + r; y++)
                for (int x = p.X - r; x <= p.X + r; x++)
                    if (!In(x, y) || g[x, y] != C.Open || pass[x, y]) return false;
            return Math.Abs(p.X - spawn.X) + Math.Abs(p.Y - spawn.Y) > r + 4;
        }

        // A beach round the water: sand on the open ground beside it (and on its corners, mostly).
        private void Sand()
        {
            var add = new List<Point>();
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    if (g[x, y] != C.Open) continue;
                    bool side = Four.Any(d => In(x + d.X, y + d.Y) && g[x + d.X, y + d.Y] == C.Water);
                    bool corner = !side && new[] { (1, 1), (1, -1), (-1, 1), (-1, -1) }.Any(d => In(x + d.Item1, y + d.Item2) && g[x + d.Item1, y + d.Item2] == C.Water);
                    if (side || (corner && R.NextDouble() < 0.7)) add.Add(new Point(x, y));
                }
            foreach (var p in add) g[p.X, p.Y] = C.Sand;
        }

        // ---------------------------------------------------------------- what lies where

        private int[,] Distances(Point from, Func<int, int, bool> ok)
        {
            var d = new int[W, H];
            for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) d[x, y] = -1;
            var q = new Queue<Point>();
            d[from.X, from.Y] = 0; q.Enqueue(from);
            while (q.Count > 0)
            {
                var c = q.Dequeue();
                foreach (var s in Four)
                {
                    int nx = c.X + s.X, ny = c.Y + s.Y;
                    if (!In(nx, ny) || d[nx, ny] >= 0 || !ok(nx, ny)) continue;
                    d[nx, ny] = d[c.X, c.Y] + 1;
                    q.Enqueue(new Point(nx, ny));
                }
            }
            return d;
        }

        private HashSet<Point> Reach(Point from, Func<int, int, bool> ok)
        {
            var d = Distances(from, ok);
            var set = new HashSet<Point>();
            for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) if (d[x, y] >= 0) set.Add(new Point(x, y));
            return set;
        }

        // Walkable tiles nearest first; a tile's share = its rank / count.
        private List<Point> Ranked(int[,] d)
        {
            var all = new List<Point>();
            for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) if (d[x, y] >= 0) all.Add(new Point(x, y));
            return all.OrderBy(p => d[p.X, p.Y]).ToList();
        }

        private double Share(Point p) => _rank.TryGetValue(p, out var s) ? s : 1;
        private Dictionary<Point, double> _rank = new();

        private bool Free(int x, int y) => Walk(x, y) && obj[x, y] == '\0' && !pass[x, y]
                                            && Math.Abs(x - spawn.X) + Math.Abs(y - spawn.Y) > 1;

        // Up to n of `c` on free tiles picked from `where`, at least `gap` apart; returns how many.
        private int Scatter(char c, int n, Func<Point, bool> where, int gap = 1)
        {
            var spots = _rank.Keys.Where(p => Free(p.X, p.Y) && where(p)).OrderBy(_ => R.Next()).ToList();
            var placed = new List<Point>();
            foreach (var p in spots)
            {
                if (placed.Count >= n) break;
                if (placed.Any(q => Math.Abs(q.X - p.X) + Math.Abs(q.Y - p.Y) < gap)) continue;
                obj[p.X, p.Y] = c; placed.Add(p);
            }
            return placed.Count;
        }

        // A patch of n of `c` grown outward from a free tile picked from `where`.
        private int Patch(char c, int n, Func<Point, bool> where)
        {
            var seeds = _rank.Keys.Where(p => Free(p.X, p.Y) && where(p)).OrderBy(_ => R.Next()).Take(1).ToList();
            if (seeds.Count == 0) return 0;
            var front = new List<Point> { seeds[0] };
            var seen = new HashSet<Point> { seeds[0] };
            int placed = 0;
            while (front.Count > 0 && placed < n)
            {
                int i = R.Next(front.Count);
                var p = front[i]; front.RemoveAt(i);
                if (!Free(p.X, p.Y)) continue;
                obj[p.X, p.Y] = c; placed++;
                foreach (var d in Four)
                {
                    var q = p + d;
                    if (seen.Add(q) && R.NextDouble() < 0.85) front.Add(q);
                }
            }
            return placed;
        }

        private bool CliffFoot(Point p) => In(p.X, p.Y - 1) && g[p.X, p.Y - 1] == C.Rock && !pass[p.X, p.Y - 1];

        private void Populate()
        {
            var ranked = Ranked(dist);
            _rank = new Dictionary<Point, double>();
            for (int i = 0; i < ranked.Count; i++) _rank[ranked[i]] = (double)i / ranked.Count;
            int D(Point p) => dist[p.X, p.Y];
            double S(Point p) => Share(p);

            // The home clearing: everything tier 0 asks for, within a short walk.
            Scatter('S', 5, p => D(p) >= 2 && D(p) <= 7);
            Scatter('F', 3, p => D(p) >= 3 && D(p) <= 8, 2);
            Scatter('O', 3, p => D(p) >= 4 && D(p) <= 10, 2);
            Scatter('B', 2, p => D(p) >= 5 && D(p) <= 11, 3);
            Patch('K', 6, p => D(p) >= 5 && D(p) <= 10);
            Patch('G', 22, p => D(p) >= 5 && D(p) <= 12);

            // Woods: blobs from coarse value noise, none in the clearing itself; then a few lone
            // trees, and a stand near home if the noise put too few within reach.
            var forest = new double[W / 6 + 2, H / 6 + 2];
            for (int y = 0; y < forest.GetLength(1); y++) for (int x = 0; x < forest.GetLength(0); x++) forest[x, y] = R.NextDouble();
            double Woods(int x, int y)
            {
                double fx = x / 6.0, fy = y / 6.0; int x0 = (int)fx, y0 = (int)fy; fx -= x0; fy -= y0;
                double a = forest[x0, y0] * (1 - fx) + forest[x0 + 1, y0] * fx;
                double b = forest[x0, y0 + 1] * (1 - fx) + forest[x0 + 1, y0 + 1] * fx;
                return a * (1 - fy) + b * fy;
            }
            foreach (var p in ranked)
            {
                if (!Free(p.X, p.Y) || D(p) < 7 || g[p.X, p.Y] != C.Open) continue;
                double wv = Woods(p.X, p.Y);
                if ((wv > 0.58 && R.NextDouble() < (wv - 0.5) * 1.6) || R.NextDouble() < 0.015) obj[p.X, p.Y] = 'T';
            }
            int near = ranked.Count(p => obj[p.X, p.Y] == 'T' && D(p) <= 20);
            if (near < 24) Scatter('T', 24 - near, p => D(p) >= 7 && D(p) <= 16 && g[p.X, p.Y] == C.Open);

            // Meadows: more tall grass out in the open, and herds of beasts grazing them.
            for (int k = 0; k < 3; k++) Patch('G', 8 + R.Next(8), p => S(p) > 0.15 && S(p) < 0.7 && Open3(p));
            for (int k = 0; k < 3; k++)
            {
                var herd = _rank.Keys.Where(p => Free(p.X, p.Y) && S(p) > 0.12 && S(p) < 0.6 && Open3(p)).OrderBy(_ => R.Next()).FirstOrDefault();
                if (herd == default) break;
                Scatter('H', 3, p => Math.Abs(p.X - herd.X) + Math.Abs(p.Y - herd.Y) <= 3 && Open3(p), 2);
            }

            // Water's edge: reeds and clay on the sand.
            Scatter('E', 10, p => g[p.X, p.Y] == C.Sand && Four.Any(d => In(p.X + d.X, p.Y + d.Y) && g[p.X + d.X, p.Y + d.Y] == C.Water));
            Scatter('Y', 5, p => g[p.X, p.Y] == C.Sand, 2);

            // Cliff feet: scree, boulders, and the ores by distance -- copper and tin in the middle
            // distance, coal further, iron furthest.
            Scatter('O', 4, p => CliffFoot(p) && S(p) > 0.2, 3);                  // loose stone fallen from the cliffs
            // Which side of the gates a tile is on: 0 home, 1 past the thicket, 2 past the rockfall.
            var z0 = Reach(spawn, (x, y) => Walk(x, y) && obj[x, y] != 'Z' && obj[x, y] != 'Q');
            var z1 = Reach(spawn, (x, y) => Walk(x, y) && obj[x, y] != 'Q');
            int Z(Point p) => z0.Contains(p) ? 0 : z1.Contains(p) ? 1 : 2;
            void Ore(char c, int n, int zone, double minShare)
            {
                int got = Scatter(c, n, p => CliffFoot(p) && Z(p) == zone, 3);
                if (got < n) Scatter(c, n - got, p => CliffFoot(p) && Z(p) >= zone && S(p) > minShare, 3);
            }
            Scatter('B', 6, p => CliffFoot(p) && S(p) > 0.2, 4);
            Ore('C', 3, 1, 0.25);
            Ore('N', 3, 1, 0.35);
            Ore('A', 3, 2, 0.5);
            Ore('I', 3, 2, 0.6);
        }

        private bool Open3(Point p)
        {
            for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++) if (!Walk(p.X + dx, p.Y + dy) || g[p.X + dx, p.Y + dy] == C.Sand) return false;
            return true;
        }

        // Trees grow where they like, and sometimes in a ring round an ore or a clay bank. Felling
        // through (chop, then grub out the stump) works but reads as a dead end, so: the fewest
        // trees between the start and each thing you'll need are taken out. Gates (thicket,
        // rockfall) count as open here; they're opened with tools, on purpose.
        private void Unseal()
        {
            const string needed = "CNAIYOBSFK";
            bool Solid(char c) => c is 'C' or 'N' or 'A' or 'I' or 'B';
            var cost = new int[W, H];
            var from = new Point[W, H];
            for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) cost[x, y] = int.MaxValue;
            var dq = new LinkedList<Point>();
            cost[spawn.X, spawn.Y] = 0;
            dq.AddFirst(spawn);
            while (dq.Count > 0)
            {
                var c = dq.First.Value; dq.RemoveFirst();
                foreach (var d in Four)
                {
                    var n = new Point(c.X + d.X, c.Y + d.Y);
                    if (!Walk(n.X, n.Y) || Solid(obj[n.X, n.Y])) continue;
                    int step = obj[n.X, n.Y] == 'T' ? 1 : 0;
                    if (cost[c.X, c.Y] + step >= cost[n.X, n.Y]) continue;
                    cost[n.X, n.Y] = cost[c.X, c.Y] + step;
                    from[n.X, n.Y] = c;
                    if (step == 0) dq.AddFirst(n); else dq.AddLast(n);
                }
            }
            int felled = 0;
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    if (needed.IndexOf(obj[x, y]) < 0) continue;
                    // stand beside a solid thing, or on a loose one
                    var spots = Solid(obj[x, y]) ? Four.Select(d => new Point(x + d.X, y + d.Y)).Where(p => In(p.X, p.Y)) : new[] { new Point(x, y) };
                    var best = spots.OrderBy(p => cost[p.X, p.Y]).First();
                    if (cost[best.X, best.Y] == 0 || cost[best.X, best.Y] == int.MaxValue) continue;
                    for (var p = best; p != spawn; p = from[p.X, p.Y])
                        if (obj[p.X, p.Y] == 'T') { obj[p.X, p.Y] = '\0'; cost[p.X, p.Y] = 0; felled++; }
                }
            if (felled > 0) world.Notes.Add($"{felled} trees cleared so nothing is walled in");
        }

        // ---------------------------------------------------------------- lock and key

        // Each pass gets its lock at its middle: a thicket two steps deep into the first ring of
        // pockets, a rockfall deeper in. A pass that turned out to run through open ground (it
        // carved nothing in the middle) is left alone.
        private void Locks()
        {
            foreach (var (child, depth, steps) in passes)
            {
                if (steps.Count == 0) continue;
                int mid = steps.Count / 2;
                char c = depth <= 1 ? 'Z' : 'Q';
                for (int k = mid; k < Math.Min(steps.Count, mid + 1); k++)
                    foreach (var p in new[] { steps[k].A, steps[k].B })
                        if (Walk(p.X, p.Y)) obj[p.X, p.Y] = c;
                if (c == 'Z') world.Thickets++; else world.Rockfalls++;
            }
        }

        // Keys before locks: what can be reached with no tool, then with an axe, then a hammer.
        private string Check()
        {
            bool Blocks(char c, int stage) => c switch
            {
                'T' or 'Z' => stage < 1,          // an axe fells a tree and grubs out the stump, or clears brush
                'Q' => stage < 2,
                'C' or 'N' or 'A' or 'I' => true,
                _ => false,                     // pickups, floor cover, liftable boulders, beasts
            };
            HashSet<Point> Stage(int s) => Reach(spawn, (x, y) => Walk(x, y) && !Blocks(obj[x, y], s));
            int Count(HashSet<Point> r, char c) =>
                Enumerable.Range(0, W * H).Count(i => obj[i % W, i / W] == c && (r.Contains(new Point(i % W, i / W))
                    || Four.Any(d => r.Contains(new Point(i % W + d.X, i / W + d.Y)))));
            var r0 = Stage(0);
            if (r0.Count < 220) return "home too cramped";
            if (Count(r0, 'S') < 2 || Count(r0, 'F') < 1) return "no stick and flint at home";
            var r1 = Stage(1);
            if (Count(r1, 'O') + Count(r1, 'B') < 1 || Count(r1, 'S') < 2) return "no stone and sticks within an axe's reach";
            var r2 = Stage(2);
            var need = new (char C, int N, string What)[]
            {
                ('T', 24, "trees"), ('G', 30, "tall grass"), ('K', 4, "wild grain"), ('H', 4, "beasts"), ('Y', 3, "clay"),
                ('E', 3, "reeds"), ('C', 2, "copper"), ('N', 2, "tin"), ('A', 2, "coal"), ('I', 2, "iron"),
            };
            foreach (var (c, n, what) in need)
                if (Count(r2, c) < n) return $"too little {what}";
            if (!r2.Any(p => Four.Any(d => In(p.X + d.X, p.Y + d.Y) && g[p.X + d.X, p.Y + d.Y] == C.Water))) return "no water in reach";
            world.Notes.Add($"open ground: {r0.Count} at the start, {r1.Count} with an axe, {r2.Count} with a hammer");
            return null;
        }

        // ---------------------------------------------------------------- out

        private GeneratedWorld Emit()
        {
            var grass = new[] { 'f', 'g', 'h', 'i' };
            var l0 = new string[H]; var l1 = new string[H];
            for (int y = 0; y < H; y++)
            {
                var a = new char[W]; var b = new char[W];
                for (int x = 0; x < W; x++)
                {
                    a[x] = g[x, y] switch
                    {
                        C.Water => 'w', C.Sand => 's',
                        _ => grass[(int)((uint)(x * 73856093 ^ y * 19349663) % 4)],
                    };
                    b[x] = g[x, y] == C.Rock ? (Rock(x, y + 1) ? 'm' : 'M')
                         : x == spawn.X && y == spawn.Y ? '@'
                         : obj[x, y] != '\0' ? obj[x, y] : '*';
                }
                l0[y] = new string(a); l1[y] = new string(b);
            }
            world.Layer0 = l0; world.Layer1 = l1; world.Spawn = spawn;
            world.Notes.Insert(0, $"{world.Pockets} pockets, {world.Thickets} thickets (axe), {world.Rockfalls} rockfalls (hammer)");
            return world;
        }
    }
}
