using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using TileGame.Entities;

namespace TileGame.World;

// The things that move objects without hands (tech-tree.md tiers 3-4): belts shift whatever lies
// on them one tile at a time, minecarts run along rail with their load. Both hand over to stations
// and holders through Interactions.Accepts/Receive, the same path the player's DEPOSIT uses.
public static class Automation
{
    public static (int, int) Step(Direction d) => d switch
    {
        Direction.North => (0, -1), Direction.East => (1, 0), Direction.South => (0, 1), _ => (-1, 0),
    };

    private static Direction Left(Direction d) => d switch
    {
        Direction.North => Direction.West, Direction.West => Direction.South, Direction.South => Direction.East, _ => Direction.North,
    };
    private static Direction Right(Direction d) => Left(Left(Left(d)));
    private static Direction Back(Direction d) => Left(Left(d));

    private const float MinecartStep = 0.22f;
    private static float _beltClock;

    public static void Tick(TileMap map, WorldObjectMap objects, float dt)
    {
        foreach (var (_, _, o) in objects.AllObjects())
        {
            if (o.Hop > 0) o.Hop = Math.Max(0, o.Hop - dt);
            if (o.Shake > 0) o.Shake = Math.Max(0, o.Shake - dt);
            if (o.Slide != Vector2.Zero)
            {
                float k = Math.Max(0f, 1f - dt / MinecartStep * 1.0f);
                o.Slide = o.Slide.Length() < 0.5f ? Vector2.Zero : o.Slide * k;
            }
        }

        _beltClock += dt;
        Dev.Prof.Start("belts"); if (_beltClock >= 0.5f) { _beltClock -= 0.5f; MoveBelts(map, objects); } Dev.Prof.Stop("belts");
        Dev.Prof.Start("minecarts"); MoveMinecarts(map, objects, dt); Dev.Prof.Stop("minecarts");
        Dev.Prof.Start("networks"); Networks.Tick(map, objects, dt); Dev.Prof.Stop("networks");
        Dev.Prof.Start("animals"); MoveAnimals(map, objects, dt); Dev.Prof.Stop("animals");
        Dev.Prof.Start("respawn"); Respawn(map, objects, dt); Dev.Prof.Stop("respawn");
    }

    // ------------------------------------------------------------------ animals

    // Set by the game: the player's tile and what they hold, so a beast can shy from a blade.
    public static Func<Point?> PlayerTile;
    public static Func<WorldObjectType?> PlayerHeld;
    private static readonly Random Rng = new(11);

    // Animals step one tile at a time around where they were born, pausing to graze. One that
    // shies from what the player holds (a beast, from an axe or blade) bolts away when they come
    // within two tiles; a hit stuns it for a second, and it calms down a few seconds after.
    private static bool Shies(ObjectInfo info) =>
        info.Shies.Length > 0 && PlayerHeld?.Invoke() is { } h && info.Shies.Any(GameData.Info(h).Has);

    private static void MoveAnimals(TileMap map, WorldObjectMap objects, float dt)
    {
        foreach (var (x, y, o) in objects.AllObjects().Where(p => p.Obj.Info.Wanders > 0).ToList())
        {
            var info = o.Info;
            o.Home ??= new Point(x, y);
            if (o.Hits > 0 && (o.Timer += dt) > 3f) { o.Hits = 0; o.Timer = 0; }
            if (o.Shake > 0) { o.Clock = 1f; o.Timer = 0; continue; }
            bool scared = false;
            (int, int) away = (0, 0);
            if (o.Hits == 0 && Shies(info) && PlayerTile?.Invoke() is { } p && Math.Abs(p.X - x) + Math.Abs(p.Y - y) <= 2)
            {
                scared = true;
                away = (Math.Sign(x - p.X), Math.Sign(y - p.Y));
            }
            // A narrow pass is no place to stand: one there moves on soon and never stops to graze,
            // so it never corks the only way through for long.
            // Narrow: a pass, or a tile where it stands between the player and some ground (checked
            // only when it's about to move: a whole-map look is too dear to take every frame).
            bool narrow = Narrow(map, objects, x, y);
            o.Clock -= dt * (scared ? 3f : narrow ? 4f : 1f);
            if (o.Clock > 0) continue;
            narrow = narrow || Interactions.CutsOff(map, objects, x, y, standing: true);
            if (!narrow && Narrow(map, objects, o.Home.Value.X, o.Home.Value.Y)) o.Home = new Point(x, y);   // out of the pass: home is here now
            o.Clock = info.Wanders * (0.6f + (float)Rng.NextDouble() * 0.8f) * (narrow ? 0.25f : 1f);
            if (!scared && !narrow && Rng.NextDouble() < 0.35) continue;         // stand and graze

            var dirs = new[] { (0, -1), (1, 0), (0, 1), (-1, 0) }.OrderBy(_ => Rng.Next())
                .OrderBy(d => Narrow(map, objects, x + d.Item1, y + d.Item2) ? 1 : 0).ToList();
            // In a pass: make for the nearest open ground, however far from home that is.
            if (narrow && !scared && WayOut(map, objects, x, y) is { } outStep)
            {
                dirs.Remove(outStep); dirs.Insert(0, outStep);
                o.Home = new Point(x + outStep.Item1, y + outStep.Item2);
            }
            if (scared) dirs = dirs.OrderByDescending(d => d.Item1 * away.Item1 + d.Item2 * away.Item2).ToList();
            int leash = scared ? 7 : 4;
            foreach (var (dx, dy) in dirs)
            {
                int nx = x + dx, ny = y + dy;
                if (Math.Abs(nx - o.Home.Value.X) + Math.Abs(ny - o.Home.Value.Y) > leash) continue;
                if (!scared && !narrow && Narrow(map, objects, nx, ny)) continue;     // never wanders into a pass
                if (map.IsSolid(nx, ny) || objects.GetAll(nx, ny).Count > 0 || Interactions.Occupied(nx, ny)) continue;
                if (objects.Floor(nx, ny) is { } f && !f.Info.Natural) continue;     // keeps off fields, rail, belts
                objects.Remove(x, y, o);
                if (!objects.TryPlace(nx, ny, o)) { objects.TryPlace(x, y, o); break; }
                o.Slide = new Vector2(-dx, -dy) * TileMap.TileSize;
                o.Dir = dx > 0 ? Direction.East : dx < 0 ? Direction.West : o.Dir;
                break;
            }
        }
    }

    // The first step toward the nearest tile that isn't narrow (open ground out of a pass).
    private static (int, int)? WayOut(TileMap map, WorldObjectMap objects, int x, int y)
    {
        var first = new Dictionary<(int, int), (int, int)> { [(x, y)] = (0, 0) };
        var q = new Queue<(int, int)>(new[] { (x, y) });
        while (q.Count > 0 && first.Count < 200)
        {
            var c = q.Dequeue();
            foreach (var d in new[] { (0, -1), (1, 0), (0, 1), (-1, 0) })
            {
                var n = (c.Item1 + d.Item1, c.Item2 + d.Item2);
                if (first.ContainsKey(n) || map.IsSolid(n.Item1, n.Item2) || objects.IsSolid(n.Item1, n.Item2)) continue;
                first[n] = c == (x, y) ? d : first[c];
                if (!Narrow(map, objects, n.Item1, n.Item2)) return first[n];
                q.Enqueue(n);
            }
        }
        return null;
    }

    // A tile with open ground on at most two sides: a pass or a gap between things.
    private static bool Narrow(TileMap map, WorldObjectMap objects, int x, int y) =>
        new[] { (0, -1), (1, 0), (0, 1), (-1, 0) }.Count(d => !map.IsSolid(x + d.Item1, y + d.Item2)
            && !objects.GetAll(x + d.Item1, y + d.Item2).Any(o => o.Info.Blocking && o.Info.Wanders == 0)) <= 2;

    // Natural things come back: where one was found at the start, a new one turns up a while
    // after the count of its kind drops (a beast hunted or haltered, a tree grubbed out, a boulder
    // broken up) -- never in view of the player, and never on built or laid ground.
    private static readonly List<(WorldObjectType Type, int X, int Y)> Spawners = new();
    private static readonly Dictionary<WorldObjectType, float> RespawnClock = new();
    private static WorldObjectMap _spawnMap;

    public static void RegisterSpawners(WorldObjectMap objects)
    {
        Spawners.Clear(); RespawnClock.Clear();
        _spawnMap = objects;
        foreach (var (x, y, o) in objects.AllObjects())
            if (o.IsNatural && o.Info.Respawn > 0) Spawners.Add((o.Type, x, y));
    }

    private static float _respawnTick;

    private static void Respawn(TileMap map, WorldObjectMap objects, float dt)
    {
        if (objects != _spawnMap) return;
        if ((_respawnTick += dt) < 1f) return;                 // a look once a second is plenty
        dt = _respawnTick; _respawnTick = 0;
        foreach (var group in Spawners.GroupBy(s => s.Type))
        {
            var type = group.Key;
            int live = objects.AllObjects().Count(p => p.Obj.Type == type);
            if (live >= group.Count()) { RespawnClock[type] = 0; continue; }
            float t = RespawnClock.GetValueOrDefault(type) + dt;
            RespawnClock[type] = t;
            if (t < GameData.Info(type).Respawn) continue;
            var me = PlayerTile?.Invoke();
            foreach (var (_, x, y) in group)
            {
                if (me is { } p && Math.Abs(p.X - x) + Math.Abs(p.Y - y) < 9) continue;
                if (objects.GetAll(x, y).Count > 0 || Interactions.Occupied(x, y)) continue;
                if (objects.Floor(x, y) is { } f && !f.Info.Natural) continue;           // not on a field, rail or belt
                if (Interactions.CutsOff(map, objects, x, y)) continue;                 // never cuts a way off
                if (objects.TryPlace(x, y, new WorldObject(type, isNatural: true))) { RespawnClock[type] = 0; break; }
            }
            if (RespawnClock[type] > 0) RespawnClock[type] = GameData.Info(type).Respawn - 1f;   // nowhere yet: look again in a second
        }
    }

    // ------------------------------------------------------------------ belts

    private static void MoveBelts(TileMap map, WorldObjectMap objects)
    {
        var moved = new HashSet<WorldObject>();
        foreach (var (x, y, belt) in objects.AllFloor().Where(f => f.Obj.Info.Moves > 0).ToList())
        {
            var item = objects.GetAll(x, y).FirstOrDefault(o => o.Info.Pickup != "never" && o.Info.Rides == null && !moved.Contains(o));
            if (item == null) continue;
            var (dx, dy) = Step(belt.Dir);
            int nx = x + dx, ny = y + dy;
            var stack = new Stack(item.Type, Math.Max(1, item.Count));

            var receiver = objects.GetAll(nx, ny).FirstOrDefault(o => Interactions.Accepts(o, stack) > 0);
            if (receiver != null)
            {
                int n = Interactions.Accepts(receiver, stack);
                Interactions.Receive(receiver, item.Type, n, map, objects, nx, ny);
                if (n >= stack.Count) objects.Remove(x, y, item);
                else item.Count -= n;
                continue;
            }
            if (map.IsSolid(nx, ny) || !objects.HasRoomFor(nx, ny, item.Type)) continue;
            objects.Remove(x, y, item);
            objects.TryPlace(nx, ny, item);
            item.Slide = new Vector2(-dx, -dy) * TileMap.TileSize;
            moved.Add(item);
        }
    }

    // ------------------------------------------------------------------ minecarts

    private static bool IsRail(WorldObjectMap objects, int x, int y) => objects.Floor(x, y)?.Type == WorldObjectType.Rail;

    // Neighbour mask for drawing rail: N=1 E=2 S=4 W=8.
    public static int RailMask(WorldObjectMap objects, int x, int y) =>
        (IsRail(objects, x, y - 1) ? 1 : 0) | (IsRail(objects, x + 1, y) ? 2 : 0) | (IsRail(objects, x, y + 1) ? 4 : 0) | (IsRail(objects, x - 1, y) ? 8 : 0);

    // empty -> loaded -> moving -> arrived -> unloading -> (back) -> empty again at the start.
    private static void MoveMinecarts(TileMap map, WorldObjectMap objects, float dt)
    {
        foreach (var (x, y, cart) in objects.AllObjects().Where(o => o.Obj.Info.Rides != null).ToList())
        {
            if (!cart.Moving || !IsRail(objects, x, y)) { cart.Timer = 0; continue; }
            cart.Timer += dt;
            if (cart.Timer < MinecartStep) continue;
            cart.Timer = 0;

            Direction? next = null;
            foreach (var d in new[] { cart.Dir, Left(cart.Dir), Right(cart.Dir) })
            {
                var (dx, dy) = Step(d);
                if (IsRail(objects, x + dx, y + dy)) { next = d; break; }
            }
            if (next is { } dir)
            {
                var (dx, dy) = Step(dir);
                if (objects.GetAll(x + dx, y + dy).Count > 0) continue;       // something on the line: wait
                objects.Remove(x, y, cart);
                objects.TryPlace(x + dx, y + dy, cart);
                cart.Dir = dir;
                cart.Slide = new Vector2(-dx, -dy) * TileMap.TileSize;
                continue;
            }

            // End of the line: hand the load to whatever station or holder stands beside it.
            cart.Moving = false;
            bool unloaded = false;
            foreach (var d in new[] { cart.Dir, Left(cart.Dir), Right(cart.Dir), Back(cart.Dir) })
            {
                var (dx, dy) = Step(d);
                foreach (var r in objects.GetAll(x + dx, y + dy))
                    foreach (var s in cart.Contents.ToList())
                    {
                        int n = Interactions.Accepts(r, s);
                        if (n <= 0) continue;
                        cart.RemoveCount(s.Type, n);
                        Interactions.Receive(r, s.Type, n, map, objects, x + dx, y + dy);
                        unloaded = true;
                    }
            }
            cart.Dir = Back(cart.Dir);
            if (unloaded && cart.Contents.Count == 0) cart.Moving = true;      // run home empty
        }
    }
}
