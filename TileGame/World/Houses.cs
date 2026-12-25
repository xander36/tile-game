using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Microsoft.Xna.Framework;

namespace TileGame.World;

// Walls and houses built a tile at a time. Every built tile is a column:
//   footprint  the first wall piece laid on bare ground claims the tile. From then on it is solid,
//              so a building's shape on the ground is fixed before anything goes up.
//   height     each more wall piece on the column raises it a storey (up to MaxStoreys). Storeys
//              can be different materials: a stone ground floor under planks.
//   top        a column is left a bare wall, its top capped, or roofed. A roof only goes on a column,
//              and stays the top: take it off before raising the wall again.
// The world is seen from the front and above, so a column h storeys high draws its front face over
// h rows of screen and its top on the row above them, over the ground behind it. That ground stays
// open: you walk behind a wall or a house and it draws over you, see-through. Nothing floats:
// pieces come down from the top.
// Each piece picks how it's drawn from its neighbours:
//   face   a storey's front face shows where the column in front of it is lower. Its ends take edge
//          posts where the next face along doesn't show; the bottom storey has a plinth.
//   roof   columns side by side or front to back at the same height, both roofed, are one roof:
//          its front row is the eave, its back row the ridge, rows between them the slope. Rows side
//          by side join when they're the same kind of row, or when the row behind them already joined.
//   cap    a bare top joins the bare tops of the same height around it.
//   door   only on a bottom storey's face, off the corners. window: two faces side by side on the
//          same storey, off the corners (the lowest storey it fits). A fitting that no longer fits
//          after a change drops off.
// A group of columns all roofed, with a door, is a house: a home with room for a villager for every
// StoreyTilesPerRoom storeys in it (a 5x3 house two storeys high has room for 3).
public static class Houses
{
    public const byte None = 0, Door = 1, WinL = 2, WinR = 3;
    // Sheet layout: columns left edge, middle, right edge, single; rows ridge, slope, eave (roof)
    // or upper storey, bottom storey (wall). Caps: frame = the mask of joined sides N1 E2 S4 W8.
    public const int Left = 0, Mid = 1, Right = 2, Single = 3;
    public const int Ridge = 0, Slope = 1, Eave = 2;
    public const int MaxStoreys = 3;
    public const int StoreyTilesPerRoom = 8;

    public sealed record House(Point Door, HashSet<(int X, int Y)> Tiles, int W, int H, int Storeys, int Room)
    {
        public string Name => Storeys > 1 ? $"HOUSE {W}x{H}, {Storeys} STOREYS" : $"HOUSE {W}x{H}";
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
            if (o.Storeys is { Count: > 0 }) c.Pieces[(x, y)] = o;
        c.All = Find(c.Pieces);
        return c;
    }

    public static IReadOnlyList<House> All(WorldObjectMap m) => Of(m).All;
    public static House At(WorldObjectMap m, int x, int y) => Of(m).All.FirstOrDefault(h => h.Tiles.Contains((x, y)));
    public static WorldObject PieceAt(WorldObjectMap m, int x, int y) => Of(m).Pieces.TryGetValue((x, y), out var p) ? p : null;
    public static int Height(WorldObjectMap m, int x, int y) => H(Of(m).Pieces, x, y);

    // Every home in the world: huts first, then houses.
    public static IEnumerable<Home> Homes(WorldObjectMap m)
    {
        foreach (var (x, y, o) in m.AllObjects())
            if (o.Type == WorldObjectType.Hut)
                yield return new Home(new Point(x, y), 1, WorldObjectMap.Tiles(x, y, o.Type).ToHashSet());
        foreach (var h in Of(m).All) yield return new Home(h.Door, h.Room, h.Tiles);
    }

    // A new column of wall where nothing stands: what the game and the demos build with.
    public static WorldObject Column(WorldObjectType wall, int storeys = 1, WorldObjectType? roof = null)
    {
        var o = new WorldObject(wall) { Storeys = new List<Storey>(), Roof = roof };
        for (int i = 0; i < storeys; i++) o.Storeys.Add(new Storey(wall));
        return o;
    }

    private static bool LivedIn(House h) => InUse().Any(p => h.Tiles.Contains((p.X, p.Y)));

    // ------------------------------------------------------------------ the grammar

    private static int H(IReadOnlyDictionary<(int, int), WorldObject> p, int x, int y) =>
        p.TryGetValue((x, y), out var o) ? o.Storeys.Count : 0;

    private static bool Roofed(IReadOnlyDictionary<(int, int), WorldObject> p, int x, int y) =>
        p.TryGetValue((x, y), out var o) && o.Roof != null;

    // Storey k's front face shows: the column in front of it is lower.
    private static bool Face(IReadOnlyDictionary<(int, int), WorldObject> p, int x, int y, int k) =>
        k < H(p, x, y) && H(p, x, y + 1) <= k;

    // The top shows unless the column in front of it is taller.
    private static bool TopShows(IReadOnlyDictionary<(int, int), WorldObject> p, int x, int y) =>
        H(p, x, y + 1) <= H(p, x, y);

    private static bool SameRoof(IReadOnlyDictionary<(int, int), WorldObject> p, int x, int y, int dx, int dy) =>
        Roofed(p, x, y) && Roofed(p, x + dx, y + dy) && H(p, x, y) == H(p, x + dx, y + dy);

    private static bool SameCap(IReadOnlyDictionary<(int, int), WorldObject> p, int x, int y, int dx, int dy) =>
        H(p, x + dx, y + dy) == H(p, x, y) && !Roofed(p, x, y) && !Roofed(p, x + dx, y + dy);

    private static int RoofRow(IReadOnlyDictionary<(int, int), WorldObject> p, int x, int y) =>
        !SameRoof(p, x, y, 0, 1) ? Eave : !SameRoof(p, x, y, 0, -1) ? Ridge : Slope;

    private static bool Joins(IReadOnlyDictionary<(int, int), WorldObject> p, int x, int y, int dx) =>
        SameRoof(p, x, y, dx, 0)
        && (RoofRow(p, x, y) == RoofRow(p, x + dx, y) || SameRoof(p, x, y, 0, -1) && Joins(p, x, y - 1, dx));

    private static int Col(bool openLeft, bool openRight) =>
        openLeft && openRight ? Single : openLeft ? Left : openRight ? Right : Mid;

    public enum Look { Face, Roof, Cap }

    // One piece of a column to draw: which sheet (the face's wall, the roof, or the cap of the top
    // storey's wall), its frame, how many rows above the column's own tile it draws, the fitting
    // over it, and whether it sits in the shadow of a roof's eave.
    public readonly record struct Piece(Look Look, WorldObjectType Type, int Col, int Row, int Up, byte Fit, bool Shade);

    public static IEnumerable<Piece> Pieces(WorldObjectMap m, int x, int y)
    {
        var p = Of(m).Pieces;
        if (!p.TryGetValue((x, y), out var o)) yield break;
        int h = o.Storeys.Count;
        for (int k = H(p, x, y + 1); k < h; k++)
            yield return new Piece(Look.Face, o.Storeys[k].Wall, Col(!Face(p, x - 1, y, k), !Face(p, x + 1, y, k)),
                k == 0 ? 1 : 0, k, o.Storeys[k].Fit, k == h - 1 && o.Roof != null);
        if (!TopShows(p, x, y)) yield break;
        if (o.Roof is { } roof)
            yield return new Piece(Look.Roof, roof, Col(!Joins(p, x, y, -1), !Joins(p, x, y, 1)), RoofRow(p, x, y), h, None, false);
        else
        {
            int mask = (SameCap(p, x, y, 0, -1) ? 1 : 0) | (SameCap(p, x, y, 1, 0) ? 2 : 0)
                     | (SameCap(p, x, y, 0, 1) ? 4 : 0) | (SameCap(p, x, y, -1, 0) ? 8 : 0);
            yield return new Piece(Look.Cap, o.Storeys[h - 1].Wall, mask % 4, mask / 4, h, None, false);
        }
    }

    // Storey k's face shows, and so do the faces either side of it: off the corners.
    private static bool Inner(IReadOnlyDictionary<(int, int), WorldObject> p, int x, int y, int k) =>
        Face(p, x, y, k) && Face(p, x - 1, y, k) && Face(p, x + 1, y, k);

    private static bool DoorFits(IReadOnlyDictionary<(int, int), WorldObject> p, int x, int y) => Inner(p, x, y, 0);

    private static bool WindowFits(IReadOnlyDictionary<(int, int), WorldObject> p, int x, int y, int k) =>
        Inner(p, x, y, k) && Inner(p, x + 1, y, k);

    private static byte FitAt(IReadOnlyDictionary<(int, int), WorldObject> p, int x, int y, int k) =>
        p.TryGetValue((x, y), out var o) && k < o.Storeys.Count ? o.Storeys[k].Fit : None;

    private static bool FitOk(IReadOnlyDictionary<(int, int), WorldObject> p, int x, int y, int k) => FitAt(p, x, y, k) switch
    {
        Door => k == 0 && DoorFits(p, x, y),
        WinL => WindowFits(p, x, y, k) && FitAt(p, x + 1, y, k) == WinR,
        WinR => WindowFits(p, x - 1, y, k) && FitAt(p, x - 1, y, k) == WinL,
        _ => true,
    };

    // The houses among the columns: each 4-connected group, every column roofed, with a door that fits.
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
            if (group.Any(t => !Roofed(p, t.X, t.Y))) continue;
            var doors = group.Where(t => FitAt(p, t.X, t.Y, 0) == Door && DoorFits(p, t.X, t.Y)).OrderBy(t => t.X).ToList();
            if (doors.Count == 0) continue;
            int minX = group.Min(t => t.X), maxX = group.Max(t => t.X), minY = group.Min(t => t.Y), maxY = group.Max(t => t.Y);
            int storeys = group.Sum(t => H(p, t.X, t.Y));
            houses.Add(new House(new Point(doors[0].X, doors[0].Y), group, maxX - minX + 1, maxY - minY + 1,
                group.Max(t => H(p, t.X, t.Y)), Math.Max(1, storeys / StoreyTilesPerRoom)));
        }
        return houses;
    }

    // ------------------------------------------------------------------ building and taking down

    // What can be done to the faced tile with house pieces: BUILD WALL on open ground, RAISE WALL on a
    // column, BUILD ROOF on top of it, TAKE DOWN its top piece, FIT a door or window, TAKE one off.
    public static void Options(IActor a, TileMap map, WorldObjectMap objects, int tx, int ty, List<Option> opts)
    {
        var c = Of(objects);
        var p = c.Pieces;
        var col = PieceAt(objects, tx, ty);
        var held = a.Held;
        var hi = held is { } h0 ? GameData.Info(h0.Type) : null;
        var house = col != null ? At(objects, tx, ty) : null;
        string lived = house != null && LivedIn(house) ? "SOMEONE LIVES HERE" : null;
        void UseOne() { var h = a.Held.Value; a.Held = h.Count > 1 ? new Stack(h.Type, h.Count - 1) : null; }

        if (hi?.Raises is { } raises)
        {
            bool wall = GameData.Info(raises).Part == "wall";
            bool open = col == null && !map.IsSolid(tx, ty) && objects.GetAll(tx, ty).Count == 0;
            if (wall && open)
            {
                string why = WhyNot(map, objects, c, tx, ty);
                opts.Add(why != null ? new Option("BUILD WALL", false, null, why) : new Option("BUILD WALL", false, () =>
                {
                    if (objects.Floor(tx, ty) is { } f && f.Info.Natural) objects.SetFloor(tx, ty, null);
                    objects.TryPlace(tx, ty, Column(raises));
                    UseOne();
                    Settle(map, objects, tx, ty);
                }, "BUILD:WALL"));
            }
            else if (wall && col != null)
            {
                string why = col.Roof != null ? "THE ROOF'S ON" : col.Storeys.Count >= MaxStoreys ? "AS HIGH AS IT GOES" : null;
                opts.Add(why != null ? new Option("RAISE WALL", false, null, why) : new Option("RAISE WALL", false, () =>
                {
                    col.Storeys.Add(new Storey(raises));
                    UseOne();
                    objects.Touch();
                    Settle(map, objects, tx, ty);
                }, "RAISE:WALL"));
            }
            else if (!wall && col != null && col.Roof == null)
                opts.Add(new Option("BUILD ROOF", false, () =>
                {
                    col.Roof = raises;
                    UseOne();
                    objects.Touch();
                }, "BUILD:ROOF"));
            else if (!wall && open)
                opts.Add(new Option("BUILD ROOF", false, null, "NOTHING TO HOLD IT UP"));
        }

        if (col == null) return;

        // A fitting comes off into empty hands: the highest one first.
        int fk = col.Storeys.FindLastIndex(s => s.Fit != None);
        if (fk >= 0 && held == null)
        {
            var t = col.Storeys[fk].Fit == Door ? WorldObjectType.Door : WorldObjectType.Window;
            string label = "TAKE " + GameData.Display(t);
            opts.Add(lived != null ? new Option(label, false, null, lived) : new Option(label, false, () =>
            {
                Unfit(p, tx, ty, fk);
                a.Held = new Stack(t);
                objects.Touch();
            }, "TAKE:" + GameData.NameOf(t)));
        }

        // The top piece comes down: the roof, else the top storey (once its fitting is off).
        var top = col.Storeys[^1];
        var piece = col.Roof ?? top.Wall;
        string partName = col.Roof != null ? "ROOF" : "WALL";
        if (GameData.Info(piece).From is { } from && (col.Roof != null || top.Fit == None)
            && (held == null || held.Value.Type == from && held.Value.Count < GameData.Info(from).Stack))
        {
            string label = "TAKE DOWN " + partName;
            opts.Add(lived != null ? new Option(label, false, null, lived) : new Option(label, true, () =>
            {
                if (col.Roof != null) col.Roof = null;
                else col.Storeys.RemoveAt(col.Storeys.Count - 1);
                if (col.Storeys.Count == 0) objects.Remove(tx, ty, col);
                else objects.Touch();
                a.Held = new Stack(from, (a.Held?.Count ?? 0) + 1);
                Settle(map, objects, tx, ty);
            }, "TAKE DOWN:" + partName));
        }

        if (hi?.Fits is { } fits)
        {
            if (fits == "door")
                opts.Add(DoorFits(p, tx, ty) && FitAt(p, tx, ty, 0) == None
                    ? new Option("FIT DOOR", false, () => { col.Storeys[0].Fit = Door; a.Held = null; objects.Touch(); }, "FIT:DOOR")
                    : new Option("FIT DOOR", false, null, "DOORS GO ON THE BOTTOM STOREY, OFF THE CORNERS"));
            else
            {
                bool Free(int x, int k) => WindowFits(p, x, ty, k) && FitAt(p, x, ty, k) == None && FitAt(p, x + 1, ty, k) == None;
                (int X, int K)? spot = null;
                for (int k = 0; k < col.Storeys.Count && spot == null; k++)
                    spot = Free(tx, k) ? (tx, k) : Free(tx - 1, k) ? (tx - 1, k) : null;
                opts.Add(spot is { } s
                    ? new Option("FIT WINDOW", false, () =>
                    {
                        p[(s.X, ty)].Storeys[s.K].Fit = WinL; p[(s.X + 1, ty)].Storeys[s.K].Fit = WinR;
                        a.Held = null; objects.Touch();
                    }, "FIT:WINDOW")
                    : new Option("FIT WINDOW", false, null, "A WINDOW NEEDS TWO WALL TILES, OFF THE CORNERS"));
            }
        }
    }

    // Why a new column can't go on this open tile, or null.
    private static string WhyNot(TileMap map, WorldObjectMap objects, Cache c, int x, int y)
    {
        if (Interactions.Occupied(x, y)) return "SOMEONE'S THERE";
        if (objects.Floor(x, y) is { } f && !f.Info.Natural) return "NO ROOM HERE";
        if (FitAt(c.Pieces, x, y - 1, 0) == Door) return "THE DOOR'S IN THE WAY";
        // A bare wall joined onto a house someone lives in would leave it unroofed: no longer a house.
        var lived = c.All.Where(LivedIn).ToList();
        if (new[] { (x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1) }.Any(n => lived.Any(h => h.Tiles.Contains(n))))
            return "SOMEONE LIVES HERE";
        if (Interactions.CutsOff(map, objects, x, y)) return "WOULD WALL YOU IN";
        return null;
    }

    private static void Unfit(Dictionary<(int, int), WorldObject> p, int x, int y, int k)
    {
        var s = p[(x, y)].Storeys[k];
        int other = s.Fit == WinL ? x + 1 : s.Fit == WinR ? x - 1 : int.MinValue;
        if (other != int.MinValue && p.TryGetValue((other, y), out var mate) && k < mate.Storeys.Count) mate.Storeys[k].Fit = None;
        s.Fit = None;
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
                for (int k = 0; k < H(p, px, py); k++)
                {
                    byte fit = FitAt(p, px, py, k);
                    if (fit == None || FitOk(p, px, py, k)) continue;
                    drop.Add((px, py, fit == Door ? WorldObjectType.Door : WorldObjectType.Window));
                    Unfit(p, px, py, k);
                }
            }
        if (drop.Count == 0) return;
        objects.Touch();
        foreach (var (px, py, t) in drop) Interactions.Spawn(map, objects, px, py, t, 1);
    }
}
