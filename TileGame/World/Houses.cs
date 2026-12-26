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
//          posts where the next face along doesn't show or is another material; the bottom storey
//          has a plinth.
//   roof   columns side by side or front to back at the same height under the same roof are one
//          roof: each tile takes its frame from the sides the roof runs on (N1 E2 S4 W8), so where
//          none runs on behind it is the ridge, in front the eave's lip, beside it a verge. Any
//          shape works: an L, a ring round a yard, a roof one row deep.
//   cap    a bare top joins the bare tops of the same height and material around it, the same way.
//   shell  bare columns in a block at least two across both ways (some may be roofed already), at
//          any heights, are a room open to the sky: each draws a rim of wall on its open sides, the back wall's inside in shade, and
//          the floor of its top storey (earth, or boards upstairs), so a house half built looks like
//          walls going up round a room, not a raised slab.
//   door   on any bottom storey's face. window: on any face, at the storey you pick; a wide one
//          over two faces side by side where there's room, else a narrow one. A fitting that no
//          longer shows after a change drops off.
// A group of roofed columns with a door among them is a house: a home with room for a villager for
// every StoreyTilesPerRoom storeys in it (a 5x3 house two storeys high has room for 3). Bare walls
// beside it (a garden wall, a tower through the roof) stand on their own and don't spoil it. The
// player walks into a house through its door, and on top of bare walls (World/Heights.cs).
public static class Houses
{
    public const byte None = 0, Door = 1, WinL = 2, WinR = 3, WinS = 4;
    // Wall sheet: columns left edge, middle, right edge, single; rows upper storey, bottom storey.
    // Roof and cap sheets: frame (mask % 4, mask / 4), mask = the sides it runs on, N1 E2 S4 W8.
    public const int Left = 0, Mid = 1, Right = 2, Single = 3;
    public const int N = 1, E = 2, S = 4, W = 8;
    public const int MaxStoreys = Heights.MaxStoreys;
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
    // A column you can stand on top of (World/Heights.cs): a bare one, not under a roof.
    public static bool IsBare(WorldObjectMap m, int x, int y) => Bare(Of(m).Pieces, x, y);
    // A house's way in: a door that fits, on the ground storey's face (you step in from the front).
    public static bool IsDoor(WorldObjectMap m, int x, int y) => FitAt(Of(m).Pieces, x, y, 0) == Door && DoorFits(Of(m).Pieces, x, y);
    // How tall a column stands for its shadow (World/Heights.cs): its storeys, and a roof adds one.
    public static int CastHeight(WorldObjectMap m, int x, int y) =>
        Of(m).Pieces.TryGetValue((x, y), out var o) ? o.Storeys.Count + (o.Roof != null ? 1 : 0) : 0;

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

    // A face that's a wall to the world. Inside an open room (a shell, World/Houses.Pieces) the face of
    // a part raised higher than the part in front of it is that part's upper floor seen from above,
    // not a wall: nothing fits on it.
    private static bool WallFace(IReadOnlyDictionary<(int, int), WorldObject> p, int x, int y, int k) =>
        Face(p, x, y, k) && !(Shell(p, x, y) && Shell(p, x, y + 1));

    // The top shows unless the column in front of it is taller.
    private static bool TopShows(IReadOnlyDictionary<(int, int), WorldObject> p, int x, int y) =>
        H(p, x, y + 1) <= H(p, x, y);

    private static WorldObjectType? WallAt(IReadOnlyDictionary<(int, int), WorldObject> p, int x, int y, int k) =>
        p.TryGetValue((x, y), out var o) && k < o.Storeys.Count ? o.Storeys[k].Wall : null;

    // Same height, same roof: one roof.
    private static bool SameRoof(IReadOnlyDictionary<(int, int), WorldObject> p, int x, int y, int dx, int dy) =>
        p.TryGetValue((x, y), out var a) && p.TryGetValue((x + dx, y + dy), out var b)
        && a.Roof != null && a.Roof == b.Roof && a.Storeys.Count == b.Storeys.Count;

    // Same height, both bare, the same stuff on top: one top.
    private static bool SameCap(IReadOnlyDictionary<(int, int), WorldObject> p, int x, int y, int dx, int dy) =>
        p.TryGetValue((x, y), out var a) && p.TryGetValue((x + dx, y + dy), out var b)
        && a.Roof == null && b.Roof == null && a.Storeys.Count == b.Storeys.Count && a.Storeys[^1].Wall == b.Storeys[^1].Wall;

    // A bare column in a block of columns at least two across both ways, beside another bare one, is a
    // shell: walls round an open room, not a solid slab, whatever height each has reached and however
    // much is roofed already, so a house raised and roofed a tile at a time stays a room with its
    // walls going up. A wall one tile thick, or one tower up through a roof, keeps a solid top.
    private static bool Bare(IReadOnlyDictionary<(int, int), WorldObject> p, int x, int y) =>
        p.TryGetValue((x, y), out var o) && o.Roof == null;

    private static bool Shell(IReadOnlyDictionary<(int, int), WorldObject> p, int x, int y)
    {
        if (!Bare(p, x, y)) return false;
        foreach (var (dx, dy) in new[] { (1, 1), (1, -1), (-1, 1), (-1, -1) })
            if (p.ContainsKey((x + dx, y)) && p.ContainsKey((x, y + dy)) && p.ContainsKey((x + dx, y + dy))
                && (Bare(p, x + dx, y) || Bare(p, x, y + dy))) return true;
        return false;
    }

    private static bool ShellJoins(IReadOnlyDictionary<(int, int), WorldObject> p, int x, int y, int dx, int dy) =>
        Shell(p, x, y) && Shell(p, x + dx, y + dy);

    private static int Mask(Func<int, int, bool> joins) =>
        (joins(0, -1) ? N : 0) | (joins(1, 0) ? E : 0) | (joins(0, 1) ? S : 0) | (joins(-1, 0) ? W : 0);

    // Storey k's face runs on into the next face along: it shows too, and it's the same stuff.
    private static bool FaceJoins(IReadOnlyDictionary<(int, int), WorldObject> p, int x, int y, int k, int dx) =>
        WallFace(p, x + dx, y, k) && WallAt(p, x + dx, y, k) == WallAt(p, x, y, k);

    private static int Col(bool openLeft, bool openRight) =>
        openLeft && openRight ? Single : openLeft ? Left : openRight ? Right : Mid;

    // A shell's pieces: the Floor of its top storey (Row 0 earth, 1 boards), the back wall's Inner
    // face (Col = how many tiles in from the back wall: 0 or 1), the Rim (Col/Row = mask frame) and
    // the Notch of an inside corner (Col = 0 NE, 1 SE, 2 SW, 3 NW), and the Step: the floor of storey
    // Row of a part raised above the room in front of it, in place of its face.
    public enum Look { Face, Roof, Cap, Floor, Inner, Rim, Notch, Step }

    // One piece of a column to draw: which sheet (the face's wall, the roof, or the cap of the top
    // storey's wall), its frame, how many rows above the column's own tile it draws, the fitting
    // over it, and whether it sits in the shadow of a roof's eave.
    public readonly record struct Piece(Look Look, WorldObjectType Type, int Col, int Row, int Up, byte Fit, bool Shade)
    {
        public int Mask => Row * 4 + Col;                     // a roof or cap's frame as its mask
    }

    public static IEnumerable<Piece> Pieces(WorldObjectMap m, int x, int y)
    {
        var p = Of(m).Pieces;
        if (!p.TryGetValue((x, y), out var o)) yield break;
        int h = o.Storeys.Count;
        if (Shell(p, x, y) && Shell(p, x, y + 1))
        {
            // raised above the room in front of it: each storey down to it is a floor seen from above,
            // its front edge a beam (Col: 1 the back wall's inside above it, 2 and 4 the ends of the
            // side walls on the left and right)
            int ends = (ShellJoins(p, x, y, -1, 0) ? 0 : 2) | (ShellJoins(p, x, y, 1, 0) ? 0 : 4);
            bool back = !ShellJoins(p, x, y, 0, -1) || H(p, x, y - 1) < h;
            for (int k = H(p, x, y + 1); k < h; k++)
                yield return new Piece(Look.Step, o.Storeys[k].Wall, ends | (back ? 1 : 0), k, k, None, false);
        }
        else for (int k = H(p, x, y + 1); k < h; k++)
            yield return new Piece(Look.Face, o.Storeys[k].Wall, Col(!FaceJoins(p, x, y, k, -1), !FaceJoins(p, x, y, k, 1)),
                k == 0 ? 1 : 0, k, o.Storeys[k].Fit, k == h - 1 && o.Roof != null);
        if (!TopShows(p, x, y)) yield break;
        if (o.Roof == null && Shell(p, x, y))
        {
            // the floor of the top storey (earth, or an upper floor's boards: Row 1), the top storey
            // of the back wall's inside hanging from its rim (Col = 0 here, 1 the tile in front of it),
            // the corners, the rim
            var top = o.Storeys[h - 1].Wall;
            // the back wall shows where the room ends behind, or steps down: the lower wall's top
            // then falls on this one's row (one storey down and one tile back)
            bool Open(int dx, int dy) => ShellJoins(p, x, y, dx, dy) && !(dy == -1 && H(p, x, y - 1) < h);
            bool BackWall(int bx, int by) => !ShellJoins(p, bx, by, 0, -1) || H(p, bx, by - 1) < H(p, bx, by);
            yield return new Piece(Look.Floor, top, 0, h > 1 ? 1 : 0, h, None, false);
            if (!Open(0, -1))
                yield return new Piece(Look.Inner, ShellJoins(p, x, y, 0, -1) ? p[(x, y - 1)].Storeys[^1].Wall : top, 0, 0, h, None, false);
            else if (H(p, x, y - 1) == h && BackWall(x, y - 1))
                yield return new Piece(Look.Inner, p[(x, y - 1)].Storeys[^1].Wall, 1, 0, h, None, false);
            int c = 0;
            foreach (var (dx, dy) in new[] { (1, -1), (1, 1), (-1, 1), (-1, -1) })
            {
                if (Open(dx, 0) && Open(0, dy) && !ShellJoins(p, x, y, dx, dy))
                    yield return new Piece(Look.Notch, top, c, 0, h, None, false);
                c++;
            }
            int rim = Mask(Open);
            yield return new Piece(Look.Rim, top, rim % 4, rim / 4, h, None, false);
            yield break;
        }
        int mask = o.Roof != null ? Mask((dx, dy) => SameRoof(p, x, y, dx, dy)) : Mask((dx, dy) => SameCap(p, x, y, dx, dy));
        yield return o.Roof is { } roof
            ? new Piece(Look.Roof, roof, mask % 4, mask / 4, h, None, false)
            : new Piece(Look.Cap, o.Storeys[h - 1].Wall, mask % 4, mask / 4, h, None, false);
    }

    // A door goes on any bottom storey's face; a wide window on two faces side by side on one storey.
    private static bool DoorFits(IReadOnlyDictionary<(int, int), WorldObject> p, int x, int y) => Face(p, x, y, 0);

    private static bool WindowFits(IReadOnlyDictionary<(int, int), WorldObject> p, int x, int y, int k) =>
        WallFace(p, x, y, k) && WallFace(p, x + 1, y, k);

    private static byte FitAt(IReadOnlyDictionary<(int, int), WorldObject> p, int x, int y, int k) =>
        p.TryGetValue((x, y), out var o) && k < o.Storeys.Count ? o.Storeys[k].Fit : None;

    private static bool FitOk(IReadOnlyDictionary<(int, int), WorldObject> p, int x, int y, int k) => FitAt(p, x, y, k) switch
    {
        Door => k == 0 && DoorFits(p, x, y),
        WinL => WindowFits(p, x, y, k) && FitAt(p, x + 1, y, k) == WinR,
        WinR => WindowFits(p, x - 1, y, k) && FitAt(p, x - 1, y, k) == WinL,
        WinS => WallFace(p, x, y, k),
        _ => true,
    };

    // The houses among the columns: each 4-connected group of roofed columns with a door that fits.
    private static List<House> Find(IReadOnlyDictionary<(int, int), WorldObject> p)
    {
        var houses = new List<House>();
        var seen = new HashSet<(int, int)>();
        foreach (var start in p.Keys)
        {
            if (!Roofed(p, start.Item1, start.Item2) || !seen.Add(start)) continue;
            var group = new HashSet<(int X, int Y)> { start };
            var q = new Queue<(int X, int Y)>(group);
            while (q.Count > 0)
            {
                var (x, y) = q.Dequeue();
                foreach (var n in new[] { (x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1) })
                    if (Roofed(p, n.Item1, n.Item2) && seen.Add(n)) { group.Add(n); q.Enqueue(n); }
            }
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
        // A lived-in house can be changed, so long as everyone living in it still has a home with room.
        string Evicts(Action change, Action undo)
        {
            if (house == null || !LivedIn(house)) return null;
            var homes = InUse().Where(h => house.Tiles.Contains((h.X, h.Y))).ToList();
            change();
            var after = Find(p);
            undo();
            bool ok = homes.GroupBy(h => after.FirstOrDefault(n => n.Tiles.Contains((h.X, h.Y))))
                .All(g => g.Key != null && g.Count() <= g.Key.Room);
            return ok ? null : "SOMEONE LIVES HERE";
        }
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
            byte was = col.Storeys[fk].Fit;
            string lived = Evicts(() => col.Storeys[fk].Fit = None, () => col.Storeys[fk].Fit = was);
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
            var roofWas = col.Roof;
            string lived = col.Roof == null ? null : Evicts(() => col.Roof = null, () => col.Roof = roofWas);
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
                    : new Option("FIT DOOR", false, null, FitAt(p, tx, ty, 0) != None ? "THERE'S ONE THERE" : "DOORS GO ON THE BOTTOM STOREY"));
            else
            {
                // One choice for each storey whose face shows here and has nothing on it: a wide
                // window where the next face along is free too, else a narrow one.
                bool Free(int x, int k) => WallFace(p, x, ty, k) && FitAt(p, x, ty, k) == None;
                var spots = new List<(int K, int X, bool Wide)>();
                for (int k = 0; k < col.Storeys.Count; k++)
                    if (Free(tx, k))
                        spots.Add(Free(tx + 1, k) ? (k, tx, true) : Free(tx - 1, k) ? (k, tx - 1, true) : (k, tx, false));
                foreach (var s in spots)
                {
                    string label = col.Storeys.Count == 1 ? "FIT WINDOW" : "FIT WINDOW: " + StoreyName(s.K);
                    opts.Add(new Option(label, false, () =>
                    {
                        if (s.Wide) { p[(s.X, ty)].Storeys[s.K].Fit = WinL; p[(s.X + 1, ty)].Storeys[s.K].Fit = WinR; }
                        else p[(s.X, ty)].Storeys[s.K].Fit = WinS;
                        a.Held = null; objects.Touch();
                    }, "FIT:WINDOW"));
                }
                if (spots.Count == 0) opts.Add(new Option("FIT WINDOW", false, null, "NO WALL FACE FREE HERE"));
            }
        }
    }

    public static string StoreyName(int k) => k switch { 0 => "GROUND", 1 => "UPSTAIRS", _ => "TOP STOREY" };

    // Why a new column can't go on this open tile, or null.
    private static string WhyNot(TileMap map, WorldObjectMap objects, Cache c, int x, int y)
    {
        if (Interactions.Occupied(x, y)) return "SOMEONE'S THERE";
        if (objects.Floor(x, y) is { } f && !f.Info.Natural) return "NO ROOM HERE";
        if (FitAt(c.Pieces, x, y - 1, 0) == Door) return "THE DOOR'S IN THE WAY";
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
