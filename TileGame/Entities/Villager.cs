using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using TileGame.World;

namespace TileGame.Entities;

// A recruitable villager (tech-tree.md tier 2). It IS a Player -- same body, same one hand, same
// options from World/Interactions -- with a brain in place of the keyboard. A role is only a choice
// of which option to walk to next:
//   Worker (given a tool): the tool's job from game.json "jobs" -- an axe makes a woodcutter (logs,
//     then trees), a hammer or pick a miner, a sickle a farmer (reaps ripe crops, which replants).
//   Hauler (shown a kind of thing): carry each loose one to whatever station or holder takes it.
// A wanderer only joins if there's a free hut near it to live in (tech-tree.md: shelter + food).
// A free hut is also what brings one: while a hut stands empty and nobody is looking it over, a
// wanderer walks in from the edge of the map (Arrival) and waits by the hut to be offered wheat.
public class Villager : Player
{
    public enum Role { Wanderer, Idle, Worker, Hauler }

    public Role Job { get; private set; } = Role.Wanderer;
    public WorldObjectType? HaulType { get; private set; }
    public string Status { get; private set; } = "";

    private Point _home;
    private int WorkRadius => Job == Role.Worker ? 9 : Job == Role.Wanderer ? 80 : 18;     // haulers serve the whole village
    private WorldObjectMap _seen;              // the world it last thought about (for hut checks)
    public Point? Hut { get; private set; }
    public const int HutRange = 10;
    private List<Point> _path;
    private Point? _target;
    private string _want;
    private float _beat;          // a short pause before each action, so you can see it happen
    private float _rethink;
    private float _blocked, _idleWait;

    public Villager(Vector2 start, Texture2D sheet, Texture2D lifting) : base(start, sheet, lifting)
    {
        _home = new Point((int)(start.X / TileMap.TileSize), (int)(start.Y / TileMap.TileSize));
    }

    public Point Tile => new((int)MathF.Round(Position.X / TileMap.TileSize), (int)MathF.Round(Position.Y / TileMap.TileSize));

    // ------------------------------------------------------------------ talking to it

    // What the player can do facing this villager, given what the player holds.
    public IEnumerable<Option> OptionsFor(Player p)
    {
        if (Job == Role.Wanderer)
        {
            if (p.Held?.Type == WorldObjectType.Wheat)
            {
                if (FreeHut() is { } hut)
                    yield return new Option("OFFER WHEAT: RECRUIT", false, () =>
                    {
                        p.Held = null; Job = Role.Idle; Status = "JOINED"; Hut = hut; _home = hut;
                    });
                else
                    yield return new Option("RECRUIT", false, null, "NEEDS A FREE HOME NEARBY");
            }
            yield break;
        }
        if (Held is { } mine && p.Held == null)
        {
            yield return new Option($"TAKE BACK {GameData.Display(mine.Type)}", false, () => { p.Held = mine; Held = null; SetJob(Role.Idle); });
            yield break;
        }
        if (p.Held is { } h)
        {
            if (Held == null && JobFor(h.Type) is { } job)
                yield return new Option($"GIVE {GameData.Display(h.Type)}: {job.Name}", false, () => { Held = h; p.Held = null; SetJob(Role.Worker); });
            if (Held == null)
                yield return new Option($"ASSIGN: HAUL {GameData.Display(h.Type)}", false, () => { HaulType = h.Type; SetJob(Role.Hauler); });
        }
        else if (Job != Role.Idle)
            yield return new Option("STOP WORK", false, () => SetJob(Role.Idle));
    }

    private void SetJob(Role r)
    {
        Job = r;
        _path = null; _target = null; _want = null;
        Status = r == Role.Hauler ? "HAULER: " + GameData.Display(HaulType.Value)
               : r == Role.Worker && Held is { } tool && JobFor(tool.Type) is { } job ? job.Name
               : r.ToString().ToUpperInvariant();
    }

    // The job a tool gives, by the first of its tags that names one.
    public static (string Name, WorldObjectType[] Targets)? JobFor(WorldObjectType tool)
    {
        var info = GameData.Info(tool);
        foreach (var (tag, job) in GameData.Jobs)
            if (info.Has(tag)) return job;
        return null;
    }

    // A home within reach with room left in it: a hut no one lives in, or a house with fewer in it
    // than it has room for (Houses.Home). Its key point is where the newcomer lives.
    private Point? FreeHut(int range = HutRange)
    {
        if (_seen == null) return null;
        var taken = Bodies?.Invoke().OfType<Villager>().Where(v => v != this && v.Hut != null).Select(v => v.Hut.Value).ToList() ?? new();
        Point? best = null; int bestD = int.MaxValue;
        foreach (var home in FreeHomes(_seen, taken))
        {
            int d = Math.Abs(home.X - Tile.X) + Math.Abs(home.Y - Tile.Y);
            if (d <= range && d < bestD) { best = home; bestD = d; }
        }
        return best;
    }

    private static IEnumerable<Point> FreeHomes(WorldObjectMap objects, List<Point> taken) =>
        Houses.Homes(objects).Where(h => taken.Count(p => h.Tiles.Contains((p.X, p.Y))) < h.Room).Select(h => h.Key);

    // Where a wanderer would walk in from right now, or null: only while some hut stands free and
    // no wanderer is already about. The open tile reachable from the free hut that lies nearest
    // the map's edge (then nearest the hut), out of the player's way (at least 8 tiles off).
    public static Point? Arrival(TileMap map, WorldObjectMap objects, IEnumerable<Villager> villagers, Point player)
    {
        var all = villagers.ToList();
        if (all.Any(v => v.Job == Role.Wanderer)) return null;
        var taken = all.Where(v => v.Hut != null).Select(v => v.Hut.Value).ToList();
        var free = FreeHomes(objects, taken).ToList();
        if (free.Count == 0) return null;
        var hut = free[0];
        // Walk out from the hut over open ground; the newcomer turns up at the reachable tile
        // closest to the map's edge (on a ringed-in world, the foot of the border cliffs), the
        // one nearest the hut among those, never close to the player or on someone.
        var seen = new HashSet<Point>();
        var queue = new Queue<Point>();
        for (int dy = -2; dy <= 1; dy++)
            for (int dx = -1; dx <= 2; dx++)
                queue.Enqueue(new Point(hut.X + dx, hut.Y + dy));
        Point? best = null; (int Edge, int D) bestKey = (int.MaxValue, int.MaxValue);
        while (queue.Count > 0)
        {
            var c = queue.Dequeue();
            if (!seen.Add(c) || map.IsSolid(c.X, c.Y) || objects.IsSolid(c.X, c.Y)) continue;
            foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }) queue.Enqueue(new Point(c.X + dx, c.Y + dy));
            if (objects.GetAll(c.X, c.Y).Count > 0) continue;
            if (Math.Abs(c.X - player.X) + Math.Abs(c.Y - player.Y) < 8 || all.Any(v => v.Tile == c)) continue;
            var key = (Math.Min(Math.Min(c.X, c.Y), Math.Min(map.Width - 1 - c.X, map.Height - 1 - c.Y)), Math.Abs(c.X - hut.X) + Math.Abs(c.Y - hut.Y));
            if (key.CompareTo(bestKey) < 0) { best = c; bestKey = key; }
        }
        return best;
    }

    // For setting up a ready-made village: joins, living in the given hut.
    public void Join(Point hut) { Hut = hut; _home = hut; Job = Role.Idle; Status = "JOINED"; }

    // ------------------------------------------------------------------ the brain

    public void Think(TileMap map, WorldObjectMap objects, Player player, GameTime gameTime)
    {
        float dt = (float)gameTime.ElapsedGameTime.TotalSeconds;
        _seen = objects;
        TickTimers(dt);
        TickSwing(dt);
        if (IsMoving) { Walk(null, map, dt, objects); return; }

        // Rethink every 1.5 s at work; with nothing to do, look again every half second (not every
        // frame: planning searches the map).
        _idleWait -= dt;
        if ((_target == null && _idleWait <= 0) || (_rethink -= dt) <= 0)
        {
            _rethink = 1.5f;
            Dev.Prof.Start("villager plan"); Plan(map, objects); Dev.Prof.Stop("villager plan");
            if (_target == null) _idleWait = 0.5f;
        }
        if (_target is not { } t) { Walk(Aside(map, objects), map, dt, objects); return; }

        // Adjacent to the target: face it, pause a beat, then take the wanted option.
        if (Math.Abs(t.X - Tile.X) + Math.Abs(t.Y - Tile.Y) == 1)
        {
            var dir = t.X > Tile.X ? Direction.East : t.X < Tile.X ? Direction.West : t.Y > Tile.Y ? Direction.South : Direction.North;
            if (Facing != dir) { Walk(dir, map, dt, objects); return; }
            if (Job == Role.Wanderer) { _target = null; _path = null; return; }     // there: wait to be asked
            // Work takes time: felling and splitting are slow, picking up and handing over quick.
            if ((_beat += dt) < (Job == Role.Worker ? 1.3f : 0.45f)) return;
            _beat = 0;
            Dev.Prof.Start("villager act");
            var opt = Interactions.For(this, map, objects).FirstOrDefault(o => !o.Off && o.Label.StartsWith(_want));
            opt?.Do();
            Dev.Prof.Stop("villager act");
            _target = null; _path = null;
            return;
        }

        if (_path == null || _path.Count == 0) { _target = null; return; }
        var next = _path[0];
        if (next == Tile) { _path.RemoveAt(0); if (_path.Count == 0) return; next = _path[0]; }
        var step = next.X > Tile.X ? Direction.East : next.X < Tile.X ? Direction.West : next.Y > Tile.Y ? Direction.South : Direction.North;
        if (map.IsSolid(next.X, next.Y) || objects.IsSolid(next.X, next.Y)) { _path = null; _target = null; return; }
        // Someone in the way: wait a moment, then look for a way round.
        if (BodyAt(next.X, next.Y, this))
        {
            if ((_blocked += dt) > 0.6f) { _blocked = 0; _target = null; _path = null; }
            Walk(null, map, dt, objects);
            return;
        }
        _blocked = 0;
        Walk(step, map, dt, objects);
    }

    // The player is pushing into this villager: step to any open side that isn't theirs (true), or,
    // with nowhere else to go, step into their tile as they step into this one (false: they squeeze).
    public bool MakeWay(TileMap map, WorldObjectMap objects, Point from)
    {
        foreach (var (d, dir) in new[] { (new Point(0, -1), Direction.North), (new Point(1, 0), Direction.East), (new Point(0, 1), Direction.South), (new Point(-1, 0), Direction.West) }
                     .OrderBy(p => -(Math.Abs(Tile.X + p.Item1.X - from.X) + Math.Abs(Tile.Y + p.Item1.Y - from.Y))))
        {
            var n = Tile + d;
            if (n == from || map.IsSolid(n.X, n.Y) || objects.IsSolid(n.X, n.Y) || BodyAt(n.X, n.Y, this)) continue;
            _facing = dir;
            if (TryStartStep(DirectionVectorFor(dir), map, objects)) { _path = null; _target = null; _rethink = 0.8f; return true; }
        }
        var back = from - Tile;
        _facing = back.X > 0 ? Direction.East : back.X < 0 ? Direction.West : back.Y > 0 ? Direction.South : Direction.North;
        TryStartStep(DirectionVectorFor(_facing), map, objects, squeeze: true);
        _path = null; _target = null; _rethink = 0.8f;
        return false;
    }

    // With nothing to walk to, don't stand about in a pass or a dead end: step to the neighbouring
    // tile with the most open ground round it, so nobody has to wait for you to move.
    private Direction? Aside(TileMap map, WorldObjectMap objects)
    {
        bool Open(int x, int y) => !map.IsSolid(x, y) && !objects.IsSolid(x, y);
        int Sides(int x, int y) => Neighbours.Count(d => Open(x + d.X, y + d.Y));
        int here = Sides(Tile.X, Tile.Y);
        if (here > 2) return null;
        Direction? best = null; int bestSides = here;
        foreach (var (d, dir) in new[] { (new Point(0, -1), Direction.North), (new Point(1, 0), Direction.East), (new Point(0, 1), Direction.South), (new Point(-1, 0), Direction.West) })
        {
            int nx = Tile.X + d.X, ny = Tile.Y + d.Y;
            if (!Open(nx, ny) || BodyAt(nx, ny, this)) continue;
            int sides = Sides(nx, ny);
            if (sides > bestSides) { best = dir; bestSides = sides; }
        }
        return best;
    }

    private static readonly Point[] Neighbours = { new(0, -1), new(1, 0), new(0, 1), new(-1, 0) };

    private void Plan(TileMap map, WorldObjectMap objects)
    {
        _target = null; _path = null;
        switch (Job)
        {
            case Role.Wanderer:
                // Make for the nearest free hut and wait beside it; nothing free, just stand about.
                if (FreeHut(80) is not { } home) { Status = ""; return; }
                if (Math.Abs(home.X - Tile.X) + Math.Abs(home.Y - Tile.Y) <= 3) { Status = "WANTS A HOME: OFFER WHEAT"; return; }
                Seek(map, objects, o => objects.GetAll(home.X, home.Y).Contains(o), "", "LOOKING FOR A HOME");
                return;

            case Role.Worker when Held is { } tool && JobFor(tool.Type) is { } job:
                // Don't bury the place in output: with a pile already lying about, wait for a hauler.
                var outs = Outputs(job.Targets, tool.Type);
                if (Pile(objects, _home, 4, outs) >= 8 && _lastWork is { } lw && Pile(objects, lw, 1, outs, lw) >= 2)
                {
                    Status = $"{job.Name}: PILE FULL";
                    return;
                }
                // Targets in the job's order: a woodcutter finishes felled logs before new trees.
                bool piled = false;
                foreach (var t in job.Targets)
                {
                    var rule = GameData.Rules.FirstOrDefault(r => r.Target == GameData.NameOf(t) && r.Held != null && r.Held[0] == '#' && GameData.Info(tool.Type).Has(r.Held[1..]));
                    if (rule == null) continue;
                    if (Seek(map, objects, o => o.Type == t && !OnMachine(objects, o), rule.Label, $"{rule.Verb}: {GameData.Display(t)}"))
                    {
                        if (Pile(objects, _target.Value, 1, outs, _target.Value) >= 2) { _target = null; _path = null; piled = true; continue; }
                        _lastWork = _target;
                        return;
                    }
                }
                Status = piled ? $"{job.Name}: PILE FULL" : $"{job.Name}: NO WORK NEAR";
                return;

            case Role.Hauler when Held == null:
                if (Seek(map, objects, o => o.Type == HaulType && o.Contents.Count == 0 && !OnMachine(objects, o), "PICK UP", "FETCHING")) return;
                Status = "NOTHING TO HAUL";
                return;

            case Role.Hauler:
                var h = Held.Value;
                // Into stations and sheds -- carts and pack animals are for the player to fill.
                if (Seek(map, objects, o => !o.Info.Hitch && Interactions.Accepts(o, h) > 0, "", "DELIVERING")) { _want = Interactions.CurrentRecipe(Find(objects, _target.Value)) != null ? "DEPOSIT" : "LOAD"; return; }
                Status = "STORE FULL: WAITING";
                return;
        }
    }

    private Point? _lastWork;

    // A job's main output: what its rules spawn first or turn their targets into (logs and
    // boards, ore and stone, wheat), not natural leftovers (stumps), floor (stubble, a replanted
    // sprout) or the by-product each rule drops second (a felled tree's stick, a boulder's flint,
    // seeds). Main output piling up is what stops a worker; by-products just lie about.
    private static HashSet<WorldObjectType> Outputs(WorldObjectType[] targets, WorldObjectType tool)
    {
        var set = new HashSet<WorldObjectType>();
        foreach (var r in GameData.Rules)
        {
            if (r.Held == null || r.Held[0] != '#' || !GameData.Info(tool).Has(r.Held[1..])) continue;
            if (!targets.Any(t => GameData.NameOf(t) == r.Target)) continue;
            foreach (var name in new[] { r.Spawn, r.TargetAfter })
                if (name != null && name is not ("keep" or "use" or "water" or "turn") && GameData.Parse(name) is var t
                    && !GameData.Info(t).Natural && !GameData.Info(t).IsFloor)
                    set.Add(t);
        }
        return set;
    }

    // How many of those lie within r tiles of a point (not counting the tile `skip`: the thing
    // about to be worked).
    private static int Pile(WorldObjectMap objects, Point c, int r, HashSet<WorldObjectType> outs, Point? skip = null)
    {
        int n = 0;
        for (int dy = -r; dy <= r; dy++)
            for (int dx = -r; dx <= r; dx++)
            {
                if (skip is { } sk && sk.X == c.X + dx && sk.Y == c.Y + dy) continue;
                foreach (var o in objects.GetAll(c.X + dx, c.Y + dy))
                    if (outs.Contains(o.Type)) n++;
            }
        return n;
    }

    private static WorldObject Find(WorldObjectMap objects, Point p) => objects.GetAll(p.X, p.Y).FirstOrDefault();

    // Things already on a belt or rail are the machines' business.
    private bool OnMachine(WorldObjectMap objects, WorldObject o)
    {
        foreach (var (x, y, obj) in objects.AllObjects())
            if (obj == o) { var f = objects.Floor(x, y); return f != null && (f.Info.Moves > 0 || f.Info.Lays); }
        return false;
    }

    // Breadth-first search out from the villager (within its work radius of home) for the nearest
    // tile holding a matching object with a walkable tile beside it.
    private bool Seek(TileMap map, WorldObjectMap objects, Func<WorldObject, bool> match, string want, string status)
    {
        var start = Tile;
        var prev = new Dictionary<Point, Point> { [start] = start };
        var q = new Queue<Point>();
        q.Enqueue(start);
        var dirs = new[] { new Point(0, 1), new Point(1, 0), new Point(0, -1), new Point(-1, 0) };
        while (q.Count > 0)
        {
            var c = q.Dequeue();
            foreach (var d in dirs)
            {
                var n = new Point(c.X + d.X, c.Y + d.Y);
                if (prev.ContainsKey(n)) continue;
                if (Math.Abs(n.X - _home.X) + Math.Abs(n.Y - _home.Y) > WorkRadius) continue;
                if (objects.GetAll(n.X, n.Y).Any(match) || (objects.Floor(n.X, n.Y) is { } fl && match(fl)))
                {
                    _target = n;
                    _want = want;
                    Status = status;
                    _path = new List<Point>();
                    for (var p = c; p != start; p = prev[p]) _path.Insert(0, p);
                    return true;
                }
                if (map.IsSolid(n.X, n.Y) || objects.IsSolid(n.X, n.Y) || BodyAt(n.X, n.Y, this)) continue;
                prev[n] = c;
                q.Enqueue(n);
            }
        }
        return false;
    }
}
