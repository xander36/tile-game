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
        if (_beltClock >= 0.5f) { _beltClock -= 0.5f; MoveBelts(map, objects); }
        MoveMinecarts(map, objects, dt);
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
