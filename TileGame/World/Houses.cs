using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Microsoft.Xna.Framework;

namespace TileGame.World;

// Houses built a tile at a time. Walls and roofs are laid like rail, one from the stack in hand
// onto the tile you face; doors and windows are fitted onto a wall. Each piece picks how it's
// drawn from its neighbours (any material counts: only wall or roof matters):
//   roof   the row with no roof above it is the ridge, the row with none below it the eave, rows
//          between them the slope; a row's ends take edge pieces. Roofs side by side join when
//          they're the same kind of row, or when the roof above them already joined: a wing built
//          out in front keeps one roof whose eave runs into it, while two roofs of different
//          heights that only touch meet as two roofs, each with its own corners.
//   wall   left edge, right edge or plain middle (both edges when one tile wide), and an upper
//          storey or the bottom row.
//   door   only on a wall's bottom row, off the corners. window: two wall tiles side by side, off
//          the corners. A fitting that no longer fits after a change drops off.
// A group of pieces with roof over wall in every column and a door on its bottom row is a house:
// a home with room for a villager for every six tiles of it.
public static class Houses
{
    public const byte None = 0, Door = 1, WinL = 2, WinR = 3;
    // Sheet layout: columns left edge, middle, right edge, single; rows ridge, slope, eave (roof)
    // or upper storey, bottom row (wall).
    public const int Left = 0, Mid = 1, Right = 2, Single = 3;
    public const int Ridge = 0, Slope = 1, Eave = 2;
    public const int TilesPerRoom = 6;

    public sealed record House(Point Door, HashSet<(int X, int Y)> Tiles, int W, int H, int Room)
    {
        public string Name => $"HOUSE {W}x{H}";
    }

    // A place a villager can live: a hut, or a house (Key = its door). Residents are those whose
    // home point lies on one of its Tiles.
    public sealed record Home(Point Key, int Room, HashSet<(int X, int Y)> Tiles);

    // Set by the game: the home points villagers live at (a hut's anchor, a house's door).
    public static Func<IEnumerable<Point>> InUse = () => Enumerable.Empty<Point>();

    private sealed class Cache
    {
        public int Version = -1;
        public Dictionary<(int, int), WorldObject> Pieces = new();
        public List<House> All = new();
    }
    private static readonly ConditionalWeakTable<WorldObjectMap, Cache> Caches = new();

    private static Cache Of(WorldObjectMap m)
    {
        var c = Caches.GetValue(m, _ => new Cache());
        if (c.Version == m.PartsVersion) return c;
        c.Version = m.PartsVersion;
        c.Pieces.Clear();
        foreach (var (x, y, o) in m.AllObjects())
            if (o.Info.Part != null) c.Pieces[(x, y)] = o;
        c.All = Find(c.Pieces);
        return c;
    }

    public static IReadOnlyList<House> All(WorldObjectMap m) => Of(m).All;
    public static House At(WorldObjectMap m, int x, int y) => Of(m).All.FirstOrDefault(h => h.Tiles.Contains((x, y)));
    public static WorldObject PieceAt(WorldObjectMap m, int x, int y) => Of(m).Pieces.TryGetValue((x, y), out var p) ? p : null;

    // Every home in the world: huts first, then houses.
    public static IEnumerable<Home> Homes(WorldObjectMap m)
    {
        foreach (var (x, y, o) in m.AllObjects())
            if (o.Type == WorldObjectType.Hut)
                yield return new Home(new Point(x, y), 1, WorldObjectMap.Tiles(x, y, o.Type).ToHashSet());
        foreach (var h in Of(m).All) yield return new Home(h.Door, h.Room, h.Tiles);
    }

    private static bool LivedIn(House h) => InUse().Any(p => h.Tiles.Contains((p.X, p.Y)));

    // ------------------------------------------------------------------ the grammar

    private static char Kind(IReadOnlyDictionary<(int, int), WorldObject> p, int x, int y) =>
        p.TryGetValue((x, y), out var o) ? (o.Info.Part == "roof" ? 'R' : 'W') : '\0';

    private static int RoofRow(IReadOnlyDictionary<(int, int), WorldObject> p, int x, int y) =>
        Kind(p, x, y + 1) != 'R' ? Eave : Kind(p, x, y - 1) != 'R' ? Ridge : Slope;

    private static bool Joins(IReadOnlyDictionary<(int, int), WorldObject> p, int x, int y, int dx) =>
        Kind(p, x, y) == 'R' && Kind(p, x + dx, y) == 'R'
        && (RoofRow(p, x, y) == RoofRow(p, x + dx, y) || Joins(p, x, y - 1, dx));

    private static int Col(bool openLeft, bool openRight) =>
        openLeft && openRight ? Single : openLeft ? Left : openRight ? Right : Mid;

    // Which piece of its sheet the piece at (x, y) draws: (column, row).
    public static (int Col, int Row) Frame(WorldObjectMap m, int x, int y)
    {
        var p = Of(m).Pieces;
        if (Kind(p, x, y) == 'R') return (Col(!Joins(p, x, y, -1), !Joins(p, x, y, 1)), RoofRow(p, x, y));
        return (Col(Kind(p, x - 1, y) != 'W', Kind(p, x + 1, y) != 'W'), Kind(p, x, y + 1) == 'W' ? 0 : 1);
    }

    // A wall straight under a roof sits in the eave's shadow.
    public static bool UnderEave(WorldObjectMap m, int x, int y) => Kind(Of(m).Pieces, x, y - 1) == 'R';

    private static bool Inner(IReadOnlyDictionary<(int, int), WorldObject> p, int x, int y) =>
        Kind(p, x, y) == 'W' && Kind(p, x - 1, y) == 'W' && Kind(p, x + 1, y) == 'W';

    private static bool DoorFits(IReadOnlyDictionary<(int, int), WorldObject> p, int x, int y) =>
        Inner(p, x, y) && Kind(p, x, y + 1) != 'W';

    private static bool WindowFits(IReadOnlyDictionary<(int, int), WorldObject> p, int x, int y) =>
        Inner(p, x, y) && Inner(p, x + 1, y);

    private static byte FitAt(IReadOnlyDictionary<(int, int), WorldObject> p, int x, int y) =>
        p.TryGetValue((x, y), out var o) ? o.Fit : None;

    private static bool FitOk(IReadOnlyDictionary<(int, int), WorldObject> p, int x, int y) => FitAt(p, x, y) switch
    {
        Door => DoorFits(p, x, y),
        WinL => WindowFits(p, x, y) && FitAt(p, x + 1, y) == WinR,
        WinR => WindowFits(p, x - 1, y) && FitAt(p, x - 1, y) == WinL,
        _ => true,
    };

    // The houses among the pieces: each 4-connected group whose every column runs roof then wall
    // with no gap (at least one of each) and that has a door that fits.
    private static List<House> Find(IReadOnlyDictionary<(int, int), WorldObject> p)
    {
        var houses = new List<House>();
        var seen = new HashSet<(int, int)>();
        foreach (var start in p.Keys)
        {
            if (!seen.Add(start)) continue;
            var group = new HashSet<(int X, int Y)> { start };
            var q = new Queue<(int X, int Y)>(group);
            while (q.Count > 0)
            {
                var (x, y) = q.Dequeue();
                foreach (var n in new[] { (x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1) })
                    if (p.ContainsKey(n) && seen.Add(n)) { group.Add(n); q.Enqueue(n); }
            }
            bool ok = true;
            foreach (var col in group.GroupBy(t => t.X))
            {
                var ys = col.Select(t => t.Y).OrderBy(y => y).ToList();
                if (ys[^1] - ys[0] + 1 != ys.Count) { ok = false; break; }
                var kinds = string.Concat(ys.Select(y => Kind(p, col.Key, y)));
                int w = kinds.IndexOf('W');
                if (w < 1 || kinds[w..].Contains('R')) { ok = false; break; }
            }
            if (!ok) continue;
            var doors = group.Where(t => FitAt(p, t.X, t.Y) == Door && DoorFits(p, t.X, t.Y)).OrderBy(t => t.X).ToList();
            if (doors.Count == 0) continue;
            int minX = group.Min(t => t.X), maxX = group.Max(t => t.X), minY = group.Min(t => t.Y), maxY = group.Max(t => t.Y);
            houses.Add(new House(new Point(doors[0].X, doors[0].Y), group, maxX - minX + 1, maxY - minY + 1,
                Math.Max(1, group.Count / TilesPerRoom)));
        }
        return houses;
    }

    // ------------------------------------------------------------------ building and taking down

    // What can be done to the faced tile with house pieces: BUILD WALL / ROOF from a stack in hand,
    // TAKE DOWN a piece back onto it, FIT a door or window, TAKE one off again.
    public static void Options(IActor a, TileMap map, WorldObjectMap objects, int tx, int ty, List<Option> opts)
    {
        var c = Of(objects);
        var piece = PieceAt(objects, tx, ty);
        var held = a.Held;
        var hi = held is { } h0 ? GameData.Info(h0.Type) : null;

        if (hi?.Raises is { } raises && piece == null && !map.IsSolid(tx, ty) && objects.GetAll(tx, ty).Count == 0)
        {
            string part = GameData.Info(raises).Part.ToUpperInvariant();
            string label = "BUILD " + part;
            string why = WhyNot(map, objects, c, tx, ty, raises);
            opts.Add(why != null ? new Option(label, false, null, why) : new Option(label, false, () =>
            {
                if (objects.Floor(tx, ty) is { } f && f.Info.Natural) objects.SetFloor(tx, ty, null);
                objects.TryPlace(tx, ty, new WorldObject(raises));
                var h = a.Held.Value;
                a.Held = h.Count > 1 ? new Stack(h.Type, h.Count - 1) : null;
                Settle(map, objects, tx, ty);
            }, "BUILD:" + part));
        }

        if (piece == null) return;
        var house = At(objects, tx, ty);
        string lived = house != null && LivedIn(house) ? "SOMEONE LIVES HERE" : null;
        string partName = piece.Info.Part.ToUpperInvariant();

        if (piece.Fit != None && held == null)
        {
            var t = piece.Fit == Door ? WorldObjectType.Door : WorldObjectType.Window;
            string label = "TAKE " + GameData.Display(t);
            opts.Add(lived != null ? new Option(label, false, null, lived) : new Option(label, false, () =>
            {
                Unfit(c.Pieces, tx, ty);
                a.Held = new Stack(t);
                objects.Touch();
            }, "TAKE:" + GameData.NameOf(t)));
        }
        else if (piece.Fit == None && piece.Info.From is { } from
                 && (held == null || held.Value.Type == from && held.Value.Count < GameData.Info(from).Stack))
        {
            string label = "TAKE DOWN " + partName;
            opts.Add(lived != null ? new Option(label, false, null, lived) : new Option(label, true, () =>
            {
                objects.Remove(tx, ty, piece);
                a.Held = new Stack(from, (a.Held?.Count ?? 0) + 1);
                Settle(map, objects, tx, ty);
            }, "TAKE DOWN:" + partName));
        }

        if (hi?.Fits is { } fits && piece.Info.Part == "wall" && piece.Fit == None)
        {
            var p = c.Pieces;
            if (fits == "door")
                opts.Add(DoorFits(p, tx, ty)
                    ? new Option("FIT DOOR", false, () => { piece.Fit = Door; a.Held = null; objects.Touch(); }, "FIT:DOOR")
                    : new Option("FIT DOOR", false, null, "DOORS GO ON THE BOTTOM ROW, OFF THE CORNERS"));
            else
            {
                bool Free(int x) => WindowFits(p, x, ty) && FitAt(p, x, ty) == None && FitAt(p, x + 1, ty) == None;
                int? left = Free(tx) ? tx : Free(tx - 1) ? tx - 1 : null;
                opts.Add(left is { } lx
                    ? new Option("FIT WINDOW", false, () =>
                    {
                        p[(lx, ty)].Fit = WinL; p[(lx + 1, ty)].Fit = WinR;
                        a.Held = null; objects.Touch();
                    }, "FIT:WINDOW")
                    : new Option("FIT WINDOW", false, null, "A WINDOW NEEDS TWO WALL TILES, OFF THE CORNERS"));
            }
        }
    }

    private static string WhyNot(TileMap map, WorldObjectMap objects, Cache c, int x, int y, WorldObjectType raises)
    {
        if (Interactions.Occupied(x, y)) return "SOMEONE'S THERE";
        if (objects.Floor(x, y) is { } f && !f.Info.Natural) return "NO ROOM HERE";
        bool wall = GameData.Info(raises).Part == "wall";
        if (wall && FitAt(c.Pieces, x, y - 1) == Door) return "THE DOOR'S IN THE WAY";
        // A house someone lives in has to stay a house: try the piece and see.
        var homes = InUse().Where(h => c.All.Any(house => house.Tiles.Contains((h.X, h.Y)))).ToList();
        if (homes.Count > 0 && new[] { (x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1) }.Any(c.Pieces.ContainsKey))
        {
            var trial = new Dictionary<(int, int), WorldObject>(c.Pieces) { [(x, y)] = new WorldObject(raises) };
            var after = Find(trial);
            if (homes.Any(h => !after.Any(house => house.Tiles.Contains((h.X, h.Y))))) return "SOMEONE LIVES HERE";
        }
        if (Interactions.CutsOff(map, objects, x, y)) return "WOULD WALL YOU IN";
        return null;
    }

    private static void Unfit(Dictionary<(int, int), WorldObject> p, int x, int y)
    {
        var o = p[(x, y)];
        int other = o.Fit == WinL ? x + 1 : o.Fit == WinR ? x - 1 : int.MinValue;
        if (other != int.MinValue && p.TryGetValue((other, y), out var mate)) mate.Fit = None;
        o.Fit = None;
    }

    // After a piece goes up or comes down nearby: a door or window that no longer fits drops off
    // onto the ground beside it.
    private static void Settle(TileMap map, WorldObjectMap objects, int x, int y)
    {
        var p = Of(objects).Pieces;
        var drop = new List<(int X, int Y, WorldObjectType T)>();
        for (int dy = -1; dy <= 1; dy++)
            for (int dx = -3; dx <= 3; dx++)
            {
                int px = x + dx, py = y + dy;
                byte fit = FitAt(p, px, py);
                if (fit == None || FitOk(p, px, py)) continue;
                drop.Add((px, py, fit == Door ? WorldObjectType.Door : WorldObjectType.Window));
                Unfit(p, px, py);
            }
        if (drop.Count == 0) return;
        objects.Touch();
        foreach (var (px, py, t) in drop) Interactions.Spawn(map, objects, px, py, t, 1);
    }
}
