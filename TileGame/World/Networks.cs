using System;
using System.Collections.Generic;
using System.Linq;

namespace TileGame.World;

// Laid networks (tech-tree.md tiers 3-4). Both are floor tiles you lay from a stack, like rail:
//   pipe  (net "water"): a run that touches water carries it; a station whose plan needs water
//         fills itself from a pipe beside it, and crops beside a wet pipe count as watered.
//   shaft (net "power"): a run that touches a working power source (a water wheel, or a steam
//         engine with fuel and water) powers every machine along it, not just its neighbours.
// A steam engine burns one coal per `burn` seconds, and only while it has water beside it
// (open water or a wet pipe).
public static class Networks
{
    public static readonly HashSet<(int X, int Y)> WetPipes = new();
    public static readonly HashSet<(int X, int Y)> LiveShafts = new();
    private static float _clock;
    private static readonly (int, int)[] Sides = { (0, -1), (1, 0), (0, 1), (-1, 0) };

    public static bool IsSource(WorldObject o) => o.Info.Power > 0 && (o.Info.Fuel == null || o.On);

    public static bool NextToWet(int x, int y) => Sides.Any(d => WetPipes.Contains((x + d.Item1, y + d.Item2)));
    public static bool HasWater(TileMap map, int x, int y) => Interactions.NextToWater(map, x, y) || NextToWet(x, y);
    // Open water or a wet pipe along any side of a thing anchored at (x, y), big or small.
    public static bool WaterBeside(TileMap map, int x, int y, WorldObjectType t) =>
        WorldObjectMap.Around(x, y, t).Any(p => Interactions.IsWater(map, p.X, p.Y) || WetPipes.Contains(p));

    public static void Reset() { WetPipes.Clear(); LiveShafts.Clear(); _clock = 0; }

    public static void Tick(TileMap map, WorldObjectMap objects, float dt)
    {
        foreach (var (x, y, o) in objects.AllObjects())
        {
            if (o.Info.Fuel is not { } fuel) continue;
            bool water = WaterBeside(map, x, y, o.Type);
            if (o.Clock <= 0 && water && o.CountOf(fuel) > 0) { o.RemoveCount(fuel, 1); o.Clock = o.Info.Burn; }
            o.On = o.Clock > 0 && water;
            if (o.On) o.Clock -= dt;
        }

        if ((_clock += dt) < 0.5f) return;
        _clock -= 0.5f;

        Flood(objects, "water", WetPipes, (x, y) => Interactions.IsWater(map, x, y));
        Flood(objects, "power", LiveShafts, (x, y) => objects.GetAll(x, y).Any(IsSource));

        foreach (var (x, y, o) in objects.AllObjects().ToList())
        {
            if (Interactions.CurrentRecipe(o) is not { } rec || !WorldObjectMap.Around(x, y, o.Type).Any(WetPipes.Contains)) continue;
            var water = new Stack(WorldObjectType.Water);
            if (Interactions.Accepts(o, water) > 0) Interactions.Receive(o, WorldObjectType.Water, 1, map, objects, x, y);
        }
        foreach (var (x, y, f) in objects.AllFloor())
            if (f.Info.Field && f.Info.RegrowTo != null && NextToWet(x, y)) f.Watered = true;
    }

    // Every tile of a net reachable from a tile that touches a source.
    private static void Flood(WorldObjectMap objects, string net, HashSet<(int, int)> into, Func<int, int, bool> source)
    {
        into.Clear();
        var q = new Queue<(int, int)>();
        foreach (var (x, y, f) in objects.AllFloor())
            if (f.Info.Net == net && Sides.Any(d => source(x + d.Item1, y + d.Item2)) && into.Add((x, y))) q.Enqueue((x, y));
        while (q.Count > 0)
        {
            var (x, y) = q.Dequeue();
            foreach (var (dx, dy) in Sides)
            {
                var n = (x + dx, y + dy);
                if (objects.Floor(n.Item1, n.Item2)?.Info.Net == net && into.Add(n)) q.Enqueue(n);
            }
        }
    }

    // Which sides a net tile draws as joined: more of the same net, or something it feeds.
    public static int Mask(WorldObjectMap objects, int x, int y, string net, Func<int, int, bool> isWater)
    {
        int m = 0;
        for (int i = 0; i < 4; i++)
        {
            var (dx, dy) = Sides[i];
            int nx = x + dx, ny = y + dy;
            bool join = objects.Floor(nx, ny)?.Info.Net == net
                || (net == "water" && (isWater(nx, ny) || objects.GetAll(nx, ny).Any(o => o.Info.Fuel != null || NeedsWater(o))))
                || (net == "power" && objects.GetAll(nx, ny).Any(o => o.Info.Power > 0 || Interactions.CurrentRecipe(o)?.Powered > 0));
            if (join) m |= 1 << i;
        }
        return m;
    }

    private static bool NeedsWater(WorldObject o) =>
        o.Info.Station is { } st && GameData.Stations[st].Any(r => r.In.Any(i => i.Type == WorldObjectType.Water));
}
