using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using TileGame.Entities;
using TileGame.World;


namespace TileGame.Dev;

// What the generated scripts (Dev/FromScratch.cs, Dev/Playthrough.cs) share: walking beside a
// tile and acting on it with the real controls, taking and dropping things, finding the nearest
// of something on foot, and filling a station's plan. Each line is made only once the one before
// it has played out, so it always reads the world as it is.
public abstract class ScriptBot
{
    protected readonly Func<SceneState> _scene;
    protected readonly Player _p;
    private readonly Func<double> _time;
    protected double _clock => _time();

    protected ScriptBot(Func<SceneState> scene, Player player, Func<double> time) { _scene = scene; _p = player; _time = time; }

    protected TileMap Map => _scene().Map;
    protected WorldObjectMap Obj => _scene().Objects;
    protected List<Villager> Folk => _scene().Villagers;
    protected Point Me => new((int)MathF.Round(_p.Position.X / TileMap.TileSize), (int)MathF.Round(_p.Position.Y / TileMap.TileSize));
    protected WorldObjectType? Held => _p.Held?.Type;
    protected int HeldCount => _p.Held?.Count ?? 0;

    protected static readonly Point[] Dirs = { new(0, 1), new(1, 0), new(0, -1), new(-1, 0) };

    // Tiles kept clear of dropped things: footprints to come, fields, paths.
    protected readonly HashSet<Point> _keep = new();

    // Gets n of a thing into the hand (each script knows its own ways of making things).
    protected abstract IEnumerable<string> Hold(WorldObjectType t, int n);
    protected virtual string Tag => "script";

    // Puts a station on the named plan (empty-handed: SWITCH TO steps through them) and fills it.
    protected IEnumerable<string> Make(Point station, string plan)
    {
        var o = At(station);
        if (o == null) { Warn($"no station at {station}"); yield break; }
        for (int i = 0; i < 16 && Interactions.CurrentRecipe(o).Name != plan; i++)
        {
            foreach (var l in Drop()) yield return l;
            foreach (var l in Use(station, "SWITCH TO")) yield return l;
        }
        if (Interactions.CurrentRecipe(o).Name != plan) { Warn($"could not set {plan}"); yield break; }
        foreach (var l in Fill(station)) yield return l;
    }

    // Brings each thing the station's plan still needs until it makes its output.
    protected IEnumerable<string> Fill(Point station)
    {
        var o = At(station);
        var rec = Interactions.CurrentRecipe(o);
        int before = Count(rec.Out);
        for (int guard = 0; guard < 30 && Count(rec.Out) <= before; guard++)
        {
            var need = rec.In.Select(s => (s.Type, N: s.Count - o.CountOf(s.Type))).FirstOrDefault(s => s.N > 0);
            if (need.N <= 0) yield break;
            foreach (var l in Hold(need.Type, Math.Min(need.N, GameData.Info(need.Type).Stack))) yield return l;
            if (Held != need.Type) { Warn($"couldn't get {need.Type} for {rec.Name}"); yield break; }
            foreach (var l in Use(station, "DEPOSIT")) yield return l;
            if (Held != null) foreach (var l in Drop()) yield return l;     // boards left over
        }
    }

    // ------------------------------------------------------------------ moving and doing

    protected static IEnumerable<string> L(params string[] lines) => lines;

    protected IEnumerable<string> Take(WorldObjectType t)
    {
        if (Held == t) yield break;
        foreach (var l in Drop()) yield return l;
        if (Nearest(t) is not { } at) { Warn($"no {t} to take"); yield break; }
        foreach (var l in Use(at, "PICK UP " + GameData.Display(t))) yield return l;
        // Someone else (a hauler) may have got there first; that's not a fault.
        if (Held != t && Has(at, t)) Warn($"took {Held} not {t}");
    }

    // Lifts a station from wherever it was made and sets it down at dest (standing on `from` side).
    protected IEnumerable<string> Relocate(WorldObjectType t, Point dest, char from)
    {
        var at = Obj.AllObjects().Where(p => p.Obj.Type == t).Select(p => new Point(p.X, p.Y)).FirstOrDefault();
        if (at == dest || at == default) yield break;
        foreach (var l in Drop()) yield return l;
        foreach (var l in Use(at, "LIFT")) yield return l;
        if (Held != t) { Warn($"couldn't lift {t}"); yield break; }
        foreach (var l in Use(dest, "DROP", from: from)) yield return l;
    }

    // Puts the held thing down beside you, never on a kept tile. Something that blocks (boards, a
    // kit) goes only where it leaves open ground round it and a way out for you, so piles never
    // wall anyone in.
    protected IEnumerable<string> Drop() => Drop(0);

    private IEnumerable<string> Drop(int depth)
    {
        if (Held == null) yield break;
        var me = Me;
        bool blocks = GameData.Info(Held.Value).Blocking;
        foreach (var (d, c) in new[] { (new Point(0, 1), 'S'), (new Point(1, 0), 'E'), (new Point(0, -1), 'N'), (new Point(-1, 0), 'W') })
        {
            var t = me + d;
            if (!Free(t) || _keep.Contains(t)) continue;
            if (blocks && (Dirs.Count(k => Open(t + k) && t + k != me) < 3 || Dirs.Count(k => Open(me + k) && me + k != t) < 2 || Cuts(t))) continue;
            yield return $"face {c}";
            yield return "act DROP";
            yield break;
        }
        // Nowhere good here: step to a tile that has a good side, and try again.
        var spot = Nearest(p => p != me && Open(p) && !_keep.Contains(p) && Dirs.Any(k => Free(p + k) && !_keep.Contains(p + k)
                         && (!blocks || Dirs.Count(j => Open(p + k + j) && p + k + j != p) >= 3 && Dirs.Count(j => Open(p + j) && p + j != p + k) >= 2
                             && !Cuts(p + k))), standOn: true);
        if (spot == null || depth >= 3) { Warn("nowhere to drop"); yield break; }
        yield return $"goto {spot.Value.X} {spot.Value.Y}";
        if (Me == spot.Value) foreach (var l in Drop(depth + 1)) yield return l;
    }

    // Debugging: the whole map, '+' ground the player can reach, '.' ground they can't,
    // letters for solid things (first letter), '@' the player, '*' the point asked about.
    protected void TraceMap(Point mark)
    {
        var reach = Reach();
        for (int y = 0; y < Map.Height; y++)
        {
            var row = new System.Text.StringBuilder("   ");
            for (int x = 0; x < Map.Width; x++)
            {
                var q = new Point(x, y);
                row.Append(q == mark ? '*' : q == Me ? '@' : Map.IsSolid(x, y) ? '#'
                    : Obj.GetAll(x, y).FirstOrDefault(o => o.Info.Blocking) is { } o ? o.Type.ToString()[0]
                    : reach.ContainsKey(q) ? '+' : '.');
            }
            Console.Error.WriteLine(row);
        }
    }

    // Something stands between the player and t that a player could deal with (a beast).
    protected virtual IEnumerable<string> Unblock(Point t) { yield break; }

    // Debugging (NP_TRACE_BLOCK=1): walk to t ignoring objects and list the solid ones on the way.
    protected void TraceWay(Point t)
    {
        var prev = new Dictionary<Point, Point> { [Me] = Me };
        var qq = new Queue<Point>(new[] { Me });
        Point? hit = null;
        while (qq.Count > 0 && hit == null)
        {
            var c = qq.Dequeue();
            foreach (var k in Dirs)
            {
                var nn = c + k;
                if (prev.ContainsKey(nn) || Map.IsSolid(nn.X, nn.Y)) continue;
                prev[nn] = c; qq.Enqueue(nn);
                if (Dirs.Any(j => nn + j == t)) { hit = nn; break; }
            }
        }
        if (hit == null) Console.Error.WriteLine($"   {t}: walled off by the map itself");
        for (int y = t.Y - 6; y <= t.Y + 6; y++)
        {
            var row = new System.Text.StringBuilder("   ");
            for (int x = t.X - 10; x <= t.X + 10; x++)
            {
                var q = new Point(x, y);
                row.Append(q == t ? 'T' : q == Me ? '@' : Map.IsSolid(x, y) ? '#' : Entity.BodyAt(x, y, _p) ? 'b'
                    : Obj.GetAll(x, y).FirstOrDefault(o => o.Info.Blocking) is { } o ? char.ToLowerInvariant(o.Type.ToString()[0]) : '.');
            }
            Console.Error.WriteLine(row);
        }
        for (var c = hit; c != null && c != Me; c = prev[c.Value])
            if (Obj.IsSolid(c.Value.X, c.Value.Y) || Entity.BodyAt(c.Value.X, c.Value.Y, _p))
                Console.Error.WriteLine($"   in the way at {c}: {string.Join(",", Obj.GetAll(c.Value.X, c.Value.Y).Select(o => o.Type))}{(Entity.BodyAt(c.Value.X, c.Value.Y, _p) ? " +body" : "")}");
    }

    protected bool Open(Point t) => !Map.IsSolid(t.X, t.Y) && !Obj.IsSolid(t.X, t.Y);

    // Whether something solid on t would cut off any ground reachable now (a pile across a pass).
    protected bool Cuts(Point t)
    {
        var all = Reach();
        if (!all.ContainsKey(t)) return false;
        var seen = new HashSet<Point> { Me };
        var q = new Queue<Point>(seen);
        while (q.Count > 0)
        {
            var c = q.Dequeue();
            foreach (var k in Dirs)
            {
                var n = c + k;
                if (n == t || seen.Contains(n) || !Open(n)) continue;
                seen.Add(n); q.Enqueue(n);
            }
        }
        return seen.Count < all.Count - 1;
    }

    // Open ground a thing can be put on: nothing there, no body, no field or laid floor, and not
    // grass still to be cut or grain still to be picked.
    protected bool Free(Point t)
    {
        if (Map.IsSolid(t.X, t.Y) || Obj.GetAll(t.X, t.Y).Count > 0 || Entity.BodyAt(t.X, t.Y, _p)) return false;
        var f = Obj.Floor(t.X, t.Y);
        return f == null || f.Info.Natural && f.Type != WorldObjectType.TallGrass && f.Type != WorldObjectType.WildGrain;
    }

    protected IEnumerable<string> GoFace(Point at, char dir)
    {
        yield return $"goto {at.X} {at.Y} {dir}";
    }

    // Walk beside a tile and act on it (n presses). fall: stand where a felled tree drops its log
    // on open ground, away from the village.
    protected IEnumerable<string> Use(Point t, string label, int n = 1, char? from = null, bool fall = false)
    {
        var s = Stand(t, from, fall);
        if (s == null)
        {
            Warn($"can't reach {t} to {label}");
            if (Environment.GetEnvironmentVariable("NP_TRACE_BLOCK") == "1")
            {
                TraceWay(t);
            }
            if (Environment.GetEnvironmentVariable("NP_TRACE_BLOCK") == "1")
                foreach (var k in Dirs)
                    Console.Error.WriteLine($"   side {t + k}: solid={Map.IsSolid((t + k).X, (t + k).Y)} [{string.Join(",", Obj.GetAll((t + k).X, (t + k).Y).Select(o => o.Type))}] body={Entity.BodyAt((t + k).X, (t + k).Y, _p)}");
            foreach (var l in Unblock(t)) yield return l;
            yield return "wait 1.5"; yield break;          // a beast in a pass moves on
        }
        yield return $"goto {s.Value.At.X} {s.Value.At.Y} {s.Value.Dir}";
        if (Me != s.Value.At)
        {
            Warn($"didn't get to {s.Value.At} to {label}");
            foreach (var l in Unblock(s.Value.At)) yield return l;      // a beast stepped into the way
            yield break;
        }
        yield return $"act {label.Replace(' ', '_')} {n}";
    }

    protected (Point At, char Dir)? Stand(Point t, char? from, bool fall)
    {
        var reach = Reach();
        (Point, char)? best = null;
        int bestScore = int.MaxValue;
        // A big structure can be faced from beside any of its tiles.
        var tiles = Obj.GetAll(t.X, t.Y).FirstOrDefault(o => o.Info.IsBig) is { } big && Obj.AnchorOf(big) is { } an
            ? WorldObjectMap.Tiles(an.X, an.Y, big.Type).Select(p => new Point(p.X, p.Y)).ToList() : new List<Point> { t };
        foreach (var tile in tiles)
        foreach (var d in Dirs)
        {
            var s = tile - d;                      // stand there, facing d
            if (tiles.Contains(s)) continue;
            char dir = d.X > 0 ? 'E' : d.X < 0 ? 'W' : d.Y > 0 ? 'S' : 'N';
            char side = d.X > 0 ? 'W' : d.X < 0 ? 'E' : d.Y > 0 ? 'N' : 'S';
            if (from != null && side != from) continue;
            if (!reach.TryGetValue(s, out var dist)) continue;
            int score = dist;
            if (Entity.BodyAt(s.X, s.Y, _p) && s != Me) score += 500;     // someone stands there: they'll make way
            if (fall)
            {
                var drop = tile + d;
                if (!Free(drop) || _keep.Contains(drop)) score += 1000;
            }
            if (score < bestScore) { bestScore = score; best = (s, dir); }
        }
        return best;
    }

    // Walking distance from the player to every tile reachable on foot.
    protected Dictionary<Point, int> Reach()
    {
        var me = Me;
        var d = new Dictionary<Point, int> { [me] = 0 };
        var q = new Queue<Point>();
        q.Enqueue(me);
        while (q.Count > 0)
        {
            var c = q.Dequeue();
            foreach (var k in Dirs)
            {
                var n = c + k;
                if (d.ContainsKey(n) || Map.IsSolid(n.X, n.Y) || Obj.IsSolid(n.X, n.Y)) continue;
                d[n] = d[c] + 1;
                q.Enqueue(n);
            }
        }
        return d;
    }

    // ------------------------------------------------------------------ looking

    protected WorldObject At(Point p) => Obj.GetAll(p.X, p.Y).FirstOrDefault();
    protected bool Has(Point p, WorldObjectType t) => Obj.GetAll(p.X, p.Y).Any(o => o.Type == t);
    protected int Count(WorldObjectType t) => Obj.AllObjects().Where(p => p.Obj.Type == t).Sum(p => Math.Max(1, p.Obj.Count));

    protected static IEnumerable<Point> Around(Point c, int r)
    {
        for (int dy = -r; dy <= r; dy++)
            for (int dx = -r; dx <= r; dx++)
                yield return new Point(c.X + dx, c.Y + dy);
    }

    // The loose (or standing) thing of a type nearest on foot; things on kept tiles count too.
    protected Point? Nearest(WorldObjectType t) =>
        Nearest(p => Obj.GetAll(p.X, p.Y).Any(o => o.Type == t && o.Contents.Count == 0 && (o.Info.Pickup == "bare" || o.Info.Pickup == "never" || t == WorldObjectType.HutKit)));

    // The tile matching `ok` with the shortest walk to a tile beside it (or onto it, standOn).
    protected Point? Nearest(Func<Point, bool> ok, bool standOn = false)
    {
        var reach = Reach();
        Point? best = null;
        int bestD = int.MaxValue;
        var seen = new HashSet<Point>();
        foreach (var (c, dist) in reach)
            foreach (var p in standOn ? new[] { c } : Dirs.Select(d => c + d).ToArray())
            {
                if (dist >= bestD || !seen.Add(p) && !standOn) continue;
                if (ok(p)) { best = p; bestD = dist; }
            }
        return best;
    }

    protected int _warnings;
    protected void Warn(string what) { _warnings++; Console.Error.WriteLine($"{Tag}: {what} (at {Me}, t={_clock:0}s)"); }
}