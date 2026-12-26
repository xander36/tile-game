using System;
using System.Collections.Generic;
using System.Linq;
using TileGame.Entities;
using TileGame.World;
using Microsoft.Xna.Framework;

namespace TileGame.Dev;

// NP_SIM=1: walks a stand-in actor through tech-tree.md tiers 0-4 using the real rules table and
// the real overworld map, printing PASS/FAIL per step. Proves the data and engine, no input needed.
public static class TechTreeSim
{
    private sealed class Actor : IActor
    {
        public Stack? Held { get; set; }
        public int X, Y;
        public Direction Facing { get; set; } = Direction.East;
        public (int X, int Y) FacedTile => Facing switch
        {
            Direction.North => (X, Y - 1), Direction.South => (X, Y + 1), Direction.West => (X - 1, Y), _ => (X + 1, Y),
        };
        public (int X, int Y) BehindTile => Facing switch
        {
            Direction.North => (X, Y + 1), Direction.South => (X, Y - 1), Direction.West => (X + 1, Y), _ => (X - 1, Y),
        };
        public WorldObject Hitched { get; set; }
        public int Healed;
        public void Heal(int amount) => Healed += amount;
    }

    private static int _fail, _pass;
    private static TileMap _map;
    private static WorldObjectMap _o;
    private static Actor _a;

    private static void Check(bool ok, string what)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + what);
        if (ok) _pass++; else _fail++;
    }

    private static void Face(int x, int y)
    {
        // stand west of the target, facing east
        _a.X = x - 1; _a.Y = y; _a.Facing = Direction.East;
    }

    // What the prompt would list; a dimmed option reads as the HUD shows it, "LABEL: WHY".
    private static List<string> Labels() => Interactions.For(_a, _map, _o).Select(o => o.Off ? $"{o.Label}: {o.Tag}" : o.Label).ToList();

    private static bool Do(string label)
    {
        var opt = Interactions.For(_a, _map, _o).FirstOrDefault(o => o.Label == label && !o.Off);
        if (opt == null)
        {
            Console.WriteLine($"     (no '{label}'; have: {string.Join(" | ", Labels())})");
            return false;
        }
        opt.Do();
        // Multi-hit work: keep swinging until the job is done (one Do = one finished piece of work).
        for (int i = 0; i < 10; i++)
        {
            var more = Interactions.For(_a, _map, _o).FirstOrDefault(o => o.Label == label && o.Need > 0 && o.Done > 0);
            if (more == null) break;
            more.Do();
        }
        return true;
    }

    private static WorldObject At(int x, int y, WorldObjectType t) => _o.GetAll(x, y).FirstOrDefault(o => o.Type == t) ?? (_o.Floor(x, y)?.Type == t ? _o.Floor(x, y) : null);

    private static int CountAround(int x, int y, WorldObjectType t)
    {
        int n = 0;
        for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
                foreach (var o in _o.GetAll(x + dx, y + dy))
                    if (o.Type == t) n += Math.Max(1, o.Count);
        return n;
    }

    private static void ClearAround(int x, int y)
    {
        for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
            {
                foreach (var o in _o.GetAll(x + dx, y + dy).ToList()) _o.Remove(x + dx, y + dy, o);
                _o.SetFloor(x + dx, y + dy, null);
            }
    }

    private static void Give(WorldObjectType t, int n = 1) => _a.Held = new Stack(t, n);

    private static void Tick(float seconds)
    {
        for (float t = 0; t < seconds; t += 0.05f)
        {
            _o.Tick(0.05f);
            Interactions.TickMachines(_map, _o, 0.05f);
            Automation.Tick(_map, _o, 0.05f);
        }
    }

    // Deposit everything a station plan needs, from the actor's hands.
    private static void Feed(int x, int y, params (WorldObjectType T, int N)[] items)
    {
        Face(x, y);
        foreach (var (t, n) in items) { Give(t, n); Do($"DEPOSIT {GameData.Display(t)}"); }
    }

    private static void Plan(int x, int y, string name)
    {
        Face(x, y);
        _a.Held = null;
        for (int i = 0; i < 20 && Interactions.CurrentRecipe(_o.GetAll(x, y)[0])?.Name != name; i++)
            Do(Labels().First(l => l.StartsWith("SWITCH TO ")));
        Check(Interactions.CurrentRecipe(_o.GetAll(x, y)[0])?.Name == name, $"station plan set to {name}");
    }

    public static int Run(TileMap map, WorldObjectMap objects)
    {
        _map = map; _o = objects; _a = new Actor();
        const int Y = 16;                               // an open row on the overworld

        Console.WriteLine("-- Tier 0: scavenger");
        ClearAround(5, Y);
        _o.TryPlace(5, Y, new WorldObject(WorldObjectType.Stick)); Face(5, Y);
        Check(Do("PICK UP STICK") && _a.Held?.Type == WorldObjectType.Stick, "pick up a stick");
        _o.TryPlace(5, Y, new WorldObject(WorldObjectType.Flint));
        var l = Labels();
        Check(l.Contains("COMBINE CRUDE AXE") && l.Contains("COMBINE SICKLE"), "stick + flint offers CRUDE AXE and SICKLE");
        Check(Do("COMBINE CRUDE AXE") && _a.Held?.Type == WorldObjectType.CrudeAxe && At(5, Y, WorldObjectType.Flint) == null, "combine: crude axe in hand, flint used up");
        _o.TryPlace(5, Y, new WorldObject(WorldObjectType.Tree, isNatural: true));
        Check(Do("CHOP") && At(5, Y, WorldObjectType.Stump) != null && CountAround(5, Y, WorldObjectType.Log) == 1 && CountAround(5, Y, WorldObjectType.Stick) == 1,
            "chop tree: stump, a log and a stick");
        Tick(181);
        Check(At(5, Y, WorldObjectType.Tree) != null, "stump regrows into a tree");
        ClearAround(5, Y);
        _o.TryPlace(5, Y, new WorldObject(WorldObjectType.Log));
        Check(Do("CHOP") && At(5, Y, WorldObjectType.BoardStack)?.Count == 4, "crude axe chops a log into 4 boards");
        _a.Held = null; Check(Do("PICK UP BOARDS") && _a.Held == new Stack(WorldObjectType.BoardStack, 4), "pick up the whole stack (x4)");
        Check(Do("BUILD TABLE") && At(5, Y, WorldObjectType.Table) != null && _a.Held == null, "4 boards build a table");
        int tableX = 5;

        Console.WriteLine("-- Tier 1: settler");
        ClearAround(9, Y);
        Give(WorldObjectType.Stick); _o.TryPlace(9, Y, new WorldObject(WorldObjectType.Stone)); Face(9, Y);
        l = Labels();
        Check(l.Contains("COMBINE STONE AXE") && l.Contains("COMBINE STONE HAMMER"), "stick + stone offers STONE AXE and STONE HAMMER");
        // You already have an axe by now: plain E makes the hammer (a stone axe used up a stone you then lacked).
        Check(l.Count > 0 && l[0] == "COMBINE STONE HAMMER", "stick + stone: E makes the hammer, the stone axe is a Q away");
        Check(Do("COMBINE STONE HAMMER") && _a.Held?.Type == WorldObjectType.StoneHammer, "make a stone hammer");
        // Hands full on a full tile: SWAP trades what you hold for what lies there.
        _o.TryPlace(9, Y, new WorldObject(WorldObjectType.Log));
        Check(Do("SWAP FOR LOG") && _a.Held?.Type == WorldObjectType.Log && At(9, Y, WorldObjectType.StoneHammer) != null, "hands full: SWAP the hammer for a log lying there");
        Check(Do("SWAP FOR STONE HAMMER") && _a.Held?.Type == WorldObjectType.StoneHammer && At(9, Y, WorldObjectType.Log) != null, "and swap back");
        ClearAround(9, Y);
        Give(WorldObjectType.CrudeAxe); _o.TryPlace(9, Y, new WorldObject(WorldObjectType.Stick));
        l = Labels();
        Check(l.Count > 1 && l[0] == "DROP" && l.Contains("SWAP FOR STICK"), "axe in hand, a stick lying there: E drops beside it, Q swaps");
        // Two things side by side: each is its own named PICK UP; E takes the right, Q the left.
        ClearAround(9, Y); _a.Held = null;
        _o.TryPlace(9, Y, new WorldObject(WorldObjectType.Stick));           // a stick: the left column
        _o.TryPlace(9, Y, new WorldObject(WorldObjectType.CrudeAxe));        // an axe: the right
        var two = Interactions.For(_a, _map, _o);
        Check(two.Count == 2 && two[0].Label == "PICK UP CRUDE AXE" && two[1].Label == "PICK UP STICK" && two[1].QTakes,
            "two lying side by side: E picks up the right one (axe), Q the left (stick)");
        two[1].Do();
        Check(_a.Held?.Type == WorldObjectType.Stick && At(9, Y, WorldObjectType.CrudeAxe) != null, "Q's pickup takes the left one and leaves the right");
        Give(WorldObjectType.StoneHammer); ClearAround(9, Y);
        _o.TryPlace(9, Y, new WorldObject(WorldObjectType.Boulder));
        Check(Do("BREAK") && CountAround(9, Y, WorldObjectType.Stone) == 2 && CountAround(9, Y, WorldObjectType.Flint) == 1, "hammer breaks a boulder: 2 stone + flint");
        ClearAround(9, Y);
        _o.TryPlace(9, Y, new WorldObject(WorldObjectType.CopperVein, isNatural: true));
        for (int i = 0; i < 3; i++) Do("MINE");
        Check(CountAround(9, Y, WorldObjectType.CopperOre) == 3 && At(9, Y, WorldObjectType.SpentVein) != null, "copper vein gives 3 ore, then is spent");

        ClearAround(13, Y);
        _o.SetFloor(13, Y, new WorldObject(WorldObjectType.TallGrass)); Give(WorldObjectType.Sickle); Face(13, Y);
        Check(Do("CUT") && _o.Floor(13, Y)?.Type == WorldObjectType.Stubble && CountAround(13, Y, WorldObjectType.Fiber) == 1 && CountAround(13, Y, WorldObjectType.Seeds) == 1,
            "sickle cuts tall grass: fiber + seeds, stubble left");
        Give(WorldObjectType.Fiber);
        var twist = Interactions.For(_a, _map, _o).FirstOrDefault(o => o.Label == "TWIST ROPE");
        Check(twist is { Hold: true }, "fiber in hand: TWIST ROPE is a hold action");
        twist?.Do(); Check(_a.Held?.Type == WorldObjectType.Rope, "twisted into rope");

        Plan(tableX, Y, "HOE");
        Feed(tableX, Y, (WorldObjectType.Stick, 1), (WorldObjectType.Stone, 1), (WorldObjectType.Rope, 1));
        Check(CountAround(tableX, Y, WorldObjectType.Hoe) == 1, "table makes a hoe from stick + stone + rope");

        ClearAround(17, Y);
        Give(WorldObjectType.Hoe); Face(17, Y);
        Check(Do("TILL") && _o.Floor(17, Y)?.Type == WorldObjectType.Soil, "hoe tills grass into soil");
        Give(WorldObjectType.Seeds);
        Check(Do("PLANT") && _o.Floor(17, Y)?.Type == WorldObjectType.Sprout && _a.Held == null, "plant seeds: sprout");
        Tick(61);
        Check(_o.Floor(17, Y)?.Type == WorldObjectType.CropRipe, "sprout grows to ripe grain in 60 s");
        Check(Do("HARVEST") && _a.Held?.Type == WorldObjectType.Wheat && _o.Floor(17, Y)?.Type == WorldObjectType.Soil, "harvest by hand: wheat, plot back to soil");
        var eat = Interactions.For(_a, _map, _o).FirstOrDefault(o => o.Label == "EAT");
        eat?.Do(); Check(_a.Healed == 2 && _a.Held == null, "eat wheat: heals 2");

        // Kiln from the table, lifted and set down elsewhere
        Plan(tableX, Y, "KILN");
        Feed(tableX, Y, (WorldObjectType.BoardStack, 2), (WorldObjectType.Stone, 3));
        Check(CountAround(tableX, Y, WorldObjectType.Kiln) == 1, "table builds a kiln");
        var kilnAt = FindNear(tableX, Y, WorldObjectType.Kiln);
        _a.Held = null; Face(kilnAt.X, kilnAt.Y);
        var lift = Interactions.For(_a, _map, _o).FirstOrDefault(o => o.Label == "LIFT");
        Check(lift is { Hold: true }, "an empty kiln can be lifted (hold)");
        lift?.Do(); Check(_a.Held?.Type == WorldObjectType.Kiln, "kiln carried overhead");
        ClearAround(21, Y); Face(21, Y); Do("DROP");
        Check(At(21, Y, WorldObjectType.Kiln) != null, "kiln set down where wanted");
        Feed(21, Y, (WorldObjectType.CopperOre, 2), (WorldObjectType.BoardStack, 1));
        Check(CountAround(21, Y, WorldObjectType.CopperIngot) == 1, "kiln smelts 2 copper ore + fuel into an ingot");
        Plan(21, Y, "CLAY JUG");
        Feed(21, Y, (WorldObjectType.Clay, 2), (WorldObjectType.BoardStack, 1));
        Check(CountAround(21, Y, WorldObjectType.ClayJug) == 1, "kiln fires a clay jug");

        // Water: find a grass/sand tile next to the lake
        var (wx, wy) = FindWaterEdge();
        _a.X = wx; _a.Y = wy; _a.Facing = WaterDir(wx, wy);
        Give(WorldObjectType.ClayJug);
        Check(Do("FILL") && _a.Held?.Type == WorldObjectType.WaterJug, "fill the jug at the water");
        ClearAround(17, Y); _o.SetFloor(17, Y, new WorldObject(WorldObjectType.Sprout)); Face(17, Y);
        Check(Do("WATER") && _o.Floor(17, Y).Watered && _a.Held?.Type == WorldObjectType.ClayJug, "water a sprout");
        Tick(16);
        Check(_o.Floor(17, Y)?.Type == WorldObjectType.Crop, "watered sprout grows twice as fast");

        // Cart
        Plan(tableX, Y, "CART");
        Feed(tableX, Y, (WorldObjectType.BoardStack, 4), (WorldObjectType.Rope, 2));
        var cartAt = FindNear(tableX, Y, WorldObjectType.Cart);
        Check(cartAt.X >= 0, "table builds a cart");
        Face(cartAt.X, cartAt.Y);
        Give(WorldObjectType.Log); Check(Do("LOAD"), "load a log into the cart");
        Give(WorldObjectType.Stone); Do("LOAD"); Give(WorldObjectType.Clay); Do("LOAD");
        var cart = At(cartAt.X, cartAt.Y, WorldObjectType.Cart);
        Check(cart.Contents.Count == 3, "cart holds 3 different things at once");
        _a.Held = null;
        var hitch = Interactions.For(_a, _map, _o).FirstOrDefault(o => o.Label == "HITCH");
        hitch?.Do(); Check(_a.Hitched == cart && At(cartAt.X, cartAt.Y, WorldObjectType.Cart) == null, "hitch: the cart comes along, hands busy");
        Check(Labels().SequenceEqual(new[] { "UNHITCH" }) || Labels().Count == 0, "while hitched the only thing to do is unhitch");
        _a.X = 30; _a.Y = 20; _a.Facing = Direction.East; ClearAround(29, 20);
        Check(Do("UNHITCH") && At(29, 20, WorldObjectType.Cart) == cart, "unhitch: cart set down behind");
        Face(29, 20); _a.X = 28; Check(Do("UNLOAD CLAY") && _a.Held?.Type == WorldObjectType.Clay, "unload the last thing loaded");

        Console.WriteLine("-- Tier 2: artisan");
        Plan(tableX, Y, "FORGE");
        Feed(tableX, Y, (WorldObjectType.Stone, 4), (WorldObjectType.Clay, 2));
        var forgeAt = FindNear(tableX, Y, WorldObjectType.Forge);
        Check(forgeAt.X >= 0, "table builds a forge");
        Plan(21, Y, "BRONZE INGOT");
        Feed(21, Y, (WorldObjectType.CopperIngot, 1), (WorldObjectType.TinIngot, 1));
        Check(CountAround(21, Y, WorldObjectType.BronzeIngot) == 1, "kiln alloys copper + tin into bronze");
        Feed(forgeAt.X, forgeAt.Y, (WorldObjectType.BronzeIngot, 2));
        Check(CountAround(forgeAt.X, forgeAt.Y, WorldObjectType.BronzeAxe) == 0, "forge waits for a strike");
        Give(WorldObjectType.StoneAxe);
        Check(!Labels().Contains("STRIKE"), "no strike without a hammer");
        Give(WorldObjectType.StoneHammer);
        Check(Do("STRIKE") && CountAround(forgeAt.X, forgeAt.Y, WorldObjectType.BronzeAxe) == 1 && _a.Held?.Type == WorldObjectType.StoneHammer,
            "strike with the hammer: bronze axe, hammer kept");
        ClearAround(25, Y); _o.TryPlace(25, Y, new WorldObject(WorldObjectType.Log)); Give(WorldObjectType.BronzeAxe); Face(25, Y);
        Check(Do("CHOP") && At(25, Y, WorldObjectType.BoardStack)?.Count == 8, "bronze axe gets 8 boards from a log");

        // Water wheel beside the lake, sawmill beside the wheel: both big, both put up from kits.
        var (ex, ey) = FindWaterEdge(2);
        var wheelAt = BuildNear(WorldObjectType.WheelKit, ex, ey);
        Check(wheelAt.X >= 0 && At(wheelAt.X, wheelAt.Y, WorldObjectType.WaterWheel) != null, "water wheel kit built into a 2x1 wheel beside water");
        Give(WorldObjectType.WheelKit); _a.X = 3; _a.Y = Y; _a.Facing = Direction.East; ClearArea(4, Y - 1, 6, Y + 1);
        Check(Labels().Contains("BUILD WATER WHEEL: NEEDS WATER BESIDE IT") && !Labels().Contains("BUILD WATER WHEEL"), "a water wheel can't go up away from water, and says why");
        var wheelTiles = WorldObjectMap.Tiles(wheelAt.X, wheelAt.Y, WorldObjectType.WaterWheel).ToHashSet();
        var (sx, sy) = BuildNear(WorldObjectType.SawmillKit, wheelAt.X, wheelAt.Y,
            (ax, ay) => WorldObjectMap.Around(ax, ay, WorldObjectType.Sawmill).Any(wheelTiles.Contains));
        Check(sx >= 0 && Interactions.Powered(_o, sx, sy, WorldObjectType.Sawmill), "sawmill built against the wheel is powered");
        Face(sx, sy);
        for (int i = 0; i < 4; i++) { Give(WorldObjectType.Log); Do("DEPOSIT LOG"); }
        var mill = At(sx, sy, WorldObjectType.Sawmill);
        Check(mill.CountOf(WorldObjectType.Log) == 4, "sawmill queues 4 logs");
        Tick(17);
        Check(mill.CountOf(WorldObjectType.Log) == 0 && CountArea(sx - 2, sy - 2, sx + 3, sy + 2, WorldObjectType.BoardStack) >= 1, "powered sawmill turns all 4 logs to boards on its own");

        Console.WriteLine("-- Tier 3: rail + minecart");
        int ry = 22;
        for (int x = 14; x <= 20; x++) { _o.SetFloor(x, ry, null); foreach (var o in _o.GetAll(x, ry).ToList()) _o.Remove(x, ry, o); }
        _a.X = 13; _a.Y = ry; _a.Facing = Direction.East;
        Give(WorldObjectType.Rail, 6);
        for (int x = 14; x <= 19; x++) { _a.X = x - 1; Do("LAY RAIL"); }
        Check(Enumerable.Range(14, 6).All(x => _o.Floor(x, ry)?.Type == WorldObjectType.Rail) && _a.Held == null, "lay 6 rail from a stack of 6");
        ClearAround(20, ry); _o.SetFloor(19, ry, new WorldObject(WorldObjectType.Rail));
        _o.TryPlace(20, ry, new WorldObject(WorldObjectType.Kiln));
        Give(WorldObjectType.Minecart); _a.X = 13; Do("DROP");
        var mc = At(14, ry, WorldObjectType.Minecart);
        Check(mc != null, "minecart set on the rail");
        _a.X = 13; Give(WorldObjectType.CopperOre); Do("LOAD");
        Check(mc.Moving, "loading sets the minecart off");
        Tick(3);
        var kiln2 = At(20, ry, WorldObjectType.Kiln);
        Check(kiln2.CountOf(WorldObjectType.CopperOre) == 1 && mc.Contents.Count == 0, "minecart runs to the end and unloads into the kiln");
        Tick(3);
        Check(At(14, ry, WorldObjectType.Minecart) == mc && !mc.Moving, "empty minecart runs home and waits");

        Console.WriteLine("-- Tier 4: belts");
        int by = 24;
        for (int x = 3; x <= 9; x++) { _o.SetFloor(x, by, null); foreach (var o in _o.GetAll(x, by).ToList()) _o.Remove(x, by, o); }
        _o.TryPlace(9, by, new WorldObject(WorldObjectType.Kiln));
        Give(WorldObjectType.Belt, 4); _a.Facing = Direction.East;
        for (int x = 5; x <= 8; x++) { _a.X = x - 1; _a.Y = by; Do("LAY BELT"); }
        Check(Enumerable.Range(5, 4).All(x => _o.Floor(x, by)?.Type == WorldObjectType.Belt && _o.Floor(x, by).Dir == Direction.East), "lay 4 belts running east");
        _o.TryPlace(5, by, new WorldObject(WorldObjectType.CopperOre));
        _o.TryPlace(6, by, new WorldObject(WorldObjectType.CopperOre));
        Tick(3);
        var kiln3 = At(9, by, WorldObjectType.Kiln);
        Check(kiln3.CountOf(WorldObjectType.CopperOre) == 2, "belt carries 2 ore into the kiln");
        _o.TryPlace(7, by, new WorldObject(WorldObjectType.BoardStack, 3));
        Tick(2);
        Check(CountAround(9, by, WorldObjectType.CopperIngot) == 1, "belt-fed kiln smelts with no hands");
        _a.X = 7; _a.Y = by - 1; _a.Facing = Direction.South; _a.Held = null;
        Check(Do("TURN") && _o.Floor(7, by).Dir != Direction.East, "turn a belt by hand");

        Check(Do("TAKE UP") && _a.Held == new Stack(WorldObjectType.Belt, 1) && _o.Floor(7, by) == null, "take a belt back up");

        Console.WriteLine("-- Villagers (same rules as the player)");
        ClearArea(20, 0, 36, 3);
        var wood = new Villager(new Microsoft.Xna.Framework.Vector2(22 * 16, 2 * 16), null, null);
        var player = new Player(new Microsoft.Xna.Framework.Vector2(21 * 16, 2 * 16), null, null) { Held = new Stack(WorldObjectType.Wheat) };
        Think(wood, 0.1f);
        Check(wood.OptionsFor(player).Any(o => o.Label == "RECRUIT" && o.Off), "no hut near: recruiting is shown but not possible");
        _o.TryPlace(21, 1, new WorldObject(WorldObjectType.Hut));
        _o.TryPlace(23, 1, new WorldObject(WorldObjectType.Hut));
        Check(wood.OptionsFor(player).Any(o => o.Label == "OFFER WHEAT: RECRUIT"), "with a free hut near, a wanderer can be recruited with wheat");
        Check(Villager.Arrival(_map, _o, new[] { wood }, new Microsoft.Xna.Framework.Point(21, 2)) == null, "a wanderer already about: nobody else walks in");
        wood.OptionsFor(player).First().Do();
        Check(wood.Hut != null, "the recruit moves into the hut");
        var gate = Villager.Arrival(_map, _o, new[] { wood }, new Microsoft.Xna.Framework.Point(21, 2));
        Check(gate is { } g && (g.X == 1 || g.Y == 1 || g.X == _map.Width - 2 || g.Y == _map.Height - 2), $"a hut still free: a wanderer walks in from the map's edge ({gate})");
        if (gate is { } gp)
        {
            var newcomer = new Villager(new Microsoft.Xna.Framework.Vector2(gp.X * 16, gp.Y * 16), null, null);
            Think(newcomer, 20);
            var freeHut = wood.Hut == new Microsoft.Xna.Framework.Point(21, 1) ? new Microsoft.Xna.Framework.Point(23, 1) : new Microsoft.Xna.Framework.Point(21, 1);
            Check(Math.Abs(newcomer.Tile.X - freeHut.X) + Math.Abs(newcomer.Tile.Y - freeHut.Y) <= 3 && newcomer.Status.StartsWith("WANTS"),
                $"the newcomer walks to the free hut and waits to be offered wheat (at {newcomer.Tile}, '{newcomer.Status}')");
        }
        Check(wood.Job == Villager.Role.Idle && player.Held == null, "recruited: wheat eaten, villager joins");
        player.Held = new Stack(WorldObjectType.StoneAxe);
        wood.OptionsFor(player).First(o => o.Label.StartsWith("GIVE STONE AXE: WOODCUTTER")).Do();
        Check(wood.Job == Villager.Role.Worker && wood.Held?.Type == WorldObjectType.StoneAxe && wood.Status == "WOODCUTTER", "given an axe, it becomes a woodcutter");
        _o.TryPlace(26, 2, new WorldObject(WorldObjectType.Tree, isNatural: true));
        Think(wood, 60);
        Check(At(26, 2, WorldObjectType.Stump) != null, "woodcutter walks over and fells the tree");
        Check(CountArea(20, 1, 36, 3, WorldObjectType.BoardStack) == 6, "then chops its log into boards (stone axe: 6)");

        var hauler = new Villager(new Microsoft.Xna.Framework.Vector2(30 * 16, 2 * 16), null, null);
        hauler.Join(new Microsoft.Xna.Framework.Point(23, 1));
        player.Held = new Stack(WorldObjectType.BoardStack, 1);
        hauler.OptionsFor(player).First(o => o.Label.StartsWith("ASSIGN: HAUL")).Do();
        Check(hauler.Job == Villager.Role.Hauler && player.Held != null, "shown boards, it becomes a board hauler (you keep yours)");
        _o.TryPlace(34, 2, new WorldObject(WorldObjectType.StorageShed));
        wood.OptionsFor(player).ToList();
        Think(hauler, 30);
        var shed = At(34, 2, WorldObjectType.StorageShed);
        Check(shed.CountOf(WorldObjectType.BoardStack) >= 6 && CountArea(20, 1, 36, 3, WorldObjectType.BoardStack) == 0,
            $"hauler carries the boards into the storage shed ({shed.CountOf(WorldObjectType.BoardStack)})");
        Check(shed.CountOf(WorldObjectType.BoardStack) <= 24, "a shed bay holds at most 24 of one material");

        Expansion();

        Console.WriteLine("-- Feel");
        ClearAround(5, Y); _o.TryPlace(5, Y, new WorldObject(WorldObjectType.Tree, isNatural: true));
        Give(WorldObjectType.CrudeAxe); Face(5, Y);
        var chop = Interactions.For(_a, _map, _o).First(o => o.Label == "CHOP");
        Check(chop.Need == 3 && chop.Done == 0, "a tree takes 3 swings");
        chop.Do();
        Check(At(5, Y, WorldObjectType.Tree) is { Hits: 1, Shake: > 0 }, "one swing: the tree shakes, still standing");
        Interactions.For(_a, _map, _o).First(o => o.Label == "CHOP").Do();
        Interactions.For(_a, _map, _o).First(o => o.Label == "CHOP").Do();
        Check(At(5, Y, WorldObjectType.Stump) != null && At(6, Y, WorldObjectType.Log) != null, "third swing fells it, and the log falls away from you");
        Check(At(6, Y, WorldObjectType.Log).Hop > 0, "the log hops into place");

        Console.WriteLine("-- Bodies collide");
        ClearArea(3, 18, 12, 18);
        var walker = new Player(new Microsoft.Xna.Framework.Vector2(4 * 16, 18 * 16), null, null);
        var blocker = new Villager(new Microsoft.Xna.Framework.Vector2(5 * 16, 18 * 16), null, null);
        var oldBodies = Entity.Bodies; var oldOcc = Interactions.Occupied;
        Entity.Bodies = () => new Entity[] { walker, blocker };
        Interactions.Occupied = (x, y) => Entity.BodyAt(x, y);
        Check(!walker.TryStepForTest(Direction.East, _map, _o), "the player can't walk into a villager");
        Check(walker.TryStepForTest(Direction.West, _map, _o), "but can walk away");
        _a.X = 6; _a.Y = 18; _a.Facing = Direction.West; Give(WorldObjectType.Log);
        Check(!Labels().Contains("DROP"), "nothing solid can be dropped on a villager");
        Give(WorldObjectType.Flint);
        Check(!Labels().Contains("DROP"), "nor anything small, where feet would hide it");
        Entity.Bodies = oldBodies; Interactions.Occupied = oldOcc;

        WorldGenChecks();
        HeightChecks();

        Console.WriteLine($"== {_pass} passed, {_fail} failed");
        return _fail;
    }

    // Tiers 1-4 beyond the first pass: animals, leather and cloth, huts, coal and iron, pipes, steam.
    private static void Expansion()
    {
        const int Y = 18;
        ClearArea(2, Y - 1, 38, Y + 1);
        var water = FindWater();

        Console.WriteLine("-- Animals");
        _o.TryPlace(6, Y, new WorldObject(WorldObjectType.Beast, isNatural: true));
        Face(6, Y); Give(WorldObjectType.Rope);
        Check(Labels().Contains("HALTER") && Interactions.For(_a, _map, _o).First(o => o.Label == "HALTER").Hold, "rope + beast: HALTER (hold)");
        Do("HALTER");
        Check(At(6, Y, WorldObjectType.PackBeast) != null && _a.Held == null, "haltered: a pack beast, rope used");
        Give(WorldObjectType.Stone); Check(Do("LOAD"), "load a pack beast");
        _a.Held = null;
        Check(Do("LEAD") && _a.Hitched?.Type == WorldObjectType.PackBeast, "lead it (no slowdown: light)");
        _a.Facing = Direction.West;
        Check(Do("UNHITCH") && _a.Hitched == null, "let it go again");
        var beast = new WorldObject(WorldObjectType.Beast, isNatural: true);
        _o.TryPlace(12, Y, beast);
        Tick(12);
        Check(At(12, Y, WorldObjectType.Beast) == null, "a wild beast wanders off on its own");
        foreach (var (x, y, o) in _o.AllObjects().Where(p => p.Obj == beast).ToList()) _o.Remove(x, y, o);

        // It shies from a blade (hunting means cornering it), not from rope or wheat in hand.
        var info = GameData.Info(WorldObjectType.Beast);
        bool ShiesFrom(WorldObjectType t) => info.Shies.Any(GameData.Info(t).Has);
        Check(ShiesFrom(WorldObjectType.StoneAxe) && ShiesFrom(WorldObjectType.Sickle) && !ShiesFrom(WorldObjectType.Rope) && !ShiesFrom(WorldObjectType.Wheat),
            "a beast shies from an axe or sickle, not from rope or wheat");
        var shy = new WorldObject(WorldObjectType.Beast, isNatural: true);
        _o.TryPlace(30, Y, shy);
        var (oldTile, oldHeld) = (Automation.PlayerTile, Automation.PlayerHeld);
        Automation.PlayerTile = () => new Point(28, Y);
        Automation.PlayerHeld = () => WorldObjectType.StoneAxe;
        Tick(4);
        var at = _o.AllObjects().First(p => p.Obj == shy);
        Check(Math.Abs(at.X - 28) + Math.Abs(at.Y - Y) > 2, "come at it with an axe and it bolts away");
        (Automation.PlayerTile, Automation.PlayerHeld) = (oldTile, oldHeld);
        _o.Remove(at.X, at.Y, shy);

        _o.TryPlace(16, Y, new WorldObject(WorldObjectType.Beast, isNatural: true));
        Face(16, Y); Give(WorldObjectType.StoneAxe);
        var hunt = Interactions.For(_a, _map, _o).First(o => o.Label == "HUNT");
        Check(hunt.Need == 3, "hunting a beast takes 3 swings");
        Do("HUNT");
        Check(CountAround(16, Y, WorldObjectType.Hide) == 1 && CountAround(16, Y, WorldObjectType.RawMeat) == 1, "a beast gives a hide and meat");

        Console.WriteLine("-- Leather, cloth, huts");
        _o.TryPlace(20, Y, new WorldObject(WorldObjectType.Tannery));
        Face(20, Y); Give(WorldObjectType.Hide); Check(Do("DEPOSIT HIDE"), "deposit a hide in the tannery");
        Give(WorldObjectType.WaterJug);
        Check(Do("POUR WATER") && _a.Held?.Type == WorldObjectType.ClayJug, "pour a jug of water in; you keep the empty jug");
        Check(CountAround(20, Y, WorldObjectType.Leather) == 2, "tannery: hide + water -> 2 leather");
        _o.TryPlace(24, Y, new WorldObject(WorldObjectType.Loom));
        Face(24, Y); Give(WorldObjectType.Fiber); Do("DEPOSIT FIBER");
        for (int i = 0; i < 3; i++) { Give(WorldObjectType.Fiber); Do("DEPOSIT FIBER"); }
        Check(CountAround(24, Y, WorldObjectType.Cloth) == 1, "loom: 4 fiber -> cloth");
        var skin = new Stack(WorldObjectType.Waterskin);
        _a.Held = skin; _a.X = water.X - 1; _a.Y = water.Y; _a.Facing = Direction.East;
        Check(Do("FILL") && _a.Held == new Stack(WorldObjectType.WaterskinFull, 3), "fill a waterskin: 3 uses");
        Check(!Labels().Contains("FILL"), "a full skin doesn't offer FILL");
        ClearAround(28, Y); _o.SetFloor(28, Y, new WorldObject(WorldObjectType.Sprout)); Face(28, Y);
        Check(Do("WATER") && _a.Held == new Stack(WorldObjectType.WaterskinFull, 2) && _o.Floor(28, Y).Watered, "water from the skin: 2 left");
        _a.Held = new Stack(WorldObjectType.WaterskinFull, 1); _o.Floor(28, Y).Watered = false;
        Check(Do("WATER") && _a.Held == new Stack(WorldObjectType.Waterskin), "the last use leaves an empty skin");
        var hutAt = BuildNear(WorldObjectType.HutKit, 32, Y);
        Check(hutAt.X >= 0 && At(hutAt.X, hutAt.Y, WorldObjectType.Hut) != null && At(hutAt.X + 1, hutAt.Y - 1, WorldObjectType.Hut) != null, "pitch a hut from a hut kit: it stands on 2x2");
        _o.SetFloor(28, Y, new WorldObject(WorldObjectType.CropRipe)); Face(28, Y); Give(WorldObjectType.Sickle);
        Check(Do("REAP") && _o.Floor(28, Y).Type == WorldObjectType.Sprout && CountAround(28, Y, WorldObjectType.Wheat) == 1, "reap with a sickle: wheat, and it replants");

        Console.WriteLine("-- Villager jobs by tool");
        ClearArea(2, Y + 3, 20, Y + 5);
        var farmer = new Villager(new Microsoft.Xna.Framework.Vector2(4 * 16, (Y + 4) * 16), null, null);
        farmer.Join(new Microsoft.Xna.Framework.Point(4, Y + 4));
        var boss = new Player(new Microsoft.Xna.Framework.Vector2(3 * 16, (Y + 4) * 16), null, null) { Held = new Stack(WorldObjectType.Sickle) };
        Check(farmer.OptionsFor(boss).Any(o => o.Label == "GIVE SICKLE: FARMER"), "a sickle makes a farmer");
        farmer.OptionsFor(boss).First(o => o.Label == "GIVE SICKLE: FARMER").Do();
        _o.SetFloor(8, Y + 4, new WorldObject(WorldObjectType.CropRipe));
        Think(farmer, 8);
        Check(_o.Floor(8, Y + 4)?.Type == WorldObjectType.Sprout && CountAround(8, Y + 4, WorldObjectType.Wheat) == 1, "the farmer walks to a ripe crop and reaps it (it replants)");
        var miner = new Villager(new Microsoft.Xna.Framework.Vector2(12 * 16, (Y + 4) * 16), null, null);
        miner.Join(new Microsoft.Xna.Framework.Point(12, Y + 4));
        boss.Held = new Stack(WorldObjectType.StoneHammer);
        miner.OptionsFor(boss).First(o => o.Label == "GIVE STONE HAMMER: MINER").Do();
        _o.TryPlace(16, Y + 4, new WorldObject(WorldObjectType.CopperVein, isNatural: true));
        Think(miner, 12);
        Check(CountAround(16, Y + 4, WorldObjectType.CopperOre) >= 2, "a hammer makes a miner: it works the copper vein");
        Think(miner, 12);
        Check(CountAround(16, Y + 4, WorldObjectType.CopperOre) <= 3 && miner.Status.EndsWith("PILE FULL"), $"with ore piling up it stops and says so ({miner.Status})");

        Console.WriteLine("-- Coal, iron, steel");
        _o.TryPlace(6, Y + 1, new WorldObject(WorldObjectType.IronVein, isNatural: true));
        Face(6, Y + 1); Give(WorldObjectType.StoneHammer);
        Check(!Labels().Contains("MINE") && Interactions.Hint(_a, _map, _o) == "MINE NEEDS A PICK", "a hammer can't mine iron: the hint says a pick");
        Give(WorldObjectType.BronzePick);
        Check(Do("MINE") && CountAround(6, Y + 1, WorldObjectType.IronOre) == 1, "a bronze pick mines iron ore");
        {
            // A steel edge takes a swing fewer than bronze for the same job.
            var mine = Interactions.For(_a, _map, _o).FirstOrDefault(o => o.Label == "MINE");
            Give(WorldObjectType.SteelPick);
            var mineSteel = Interactions.For(_a, _map, _o).FirstOrDefault(o => o.Label == "MINE");
            Check(mine != null && mineSteel != null && mineSteel.Need == mine.Need - 1 && mineSteel.Need >= 1,
                $"a steel pick mines iron in fewer swings ({mineSteel?.Need} vs {mine?.Need})");
            Give(WorldObjectType.BronzePick);
        }
        _o.TryPlace(10, Y + 1, new WorldObject(WorldObjectType.CoalSeam, isNatural: true));
        Face(10, Y + 1); Give(WorldObjectType.StoneHammer);
        Check(Do("MINE") && CountAround(10, Y + 1, WorldObjectType.Coal) == 1, "a hammer mines coal");
        foreach (var (x, y, o) in _o.AllObjects().Where(p => p.Obj.Type == WorldObjectType.Coal && Math.Abs(p.X - 10) <= 1).ToList()) _o.Remove(x, y, o);
        _o.TryPlace(13, Y + 1, new WorldObject(WorldObjectType.Coal)); _o.TryPlace(14, Y + 1, new WorldObject(WorldObjectType.Coal));
        Give(WorldObjectType.Coal); _a.X = 12; _a.Y = Y + 1; _a.Facing = Direction.East;
        Check(Do("STACK") && _a.Held == new Stack(WorldObjectType.Coal, 2), "gather loose coal onto the one in hand");

        Console.WriteLine("-- Pipes and steam");
        // A pipe run from the water's edge to a tannery three tiles away.
        var (wx, wy) = (water.X - 1, water.Y);
        var run = new List<(int, int)>();
        for (int k = 0; k < 3; k++) run.Add((wx - k, wy));
        foreach (var (x, y) in run) { foreach (var o in _o.GetAll(x, y).ToList()) _o.Remove(x, y, o); _o.SetFloor(x, y, new WorldObject(WorldObjectType.Pipe)); }
        int tanX = wx - 4;                                   // 2x1: its east end touches the run
        ClearArea(tanX, wy, tanX + 1, wy);
        var tan = new WorldObject(WorldObjectType.Tannery);
        Check(_o.TryPlace(tanX, wy, tan), "a 2x1 tannery set at the end of the pipe");
        Tick(1.2f);
        Check(Networks.WetPipes.Contains((wx - 2, wy)), "a pipe touching water carries it down the run");
        Check(tan.CountOf(WorldObjectType.Water) == 1, "a piped tannery fills its own water");
        // Steam: an engine by the water, a shaft run to a sawmill four tiles off.
        int ey = wy + 2 <= 23 ? wy + 2 : wy - 2;
        var spot = WaterEdgeInRow(ey);
        // engine (2x1) at spot-1..spot with water east of it; shafts spot-5..spot-2; sawmill (2x1) spot-7..spot-6
        ClearArea(spot.X - 8, ey, spot.X, ey);
        var eng = new WorldObject(WorldObjectType.SteamEngine);
        Check(_o.TryPlace(spot.X - 1, ey, eng), "a 2x1 steam engine set beside the water");
        for (int x = spot.X - 5; x < spot.X - 1; x++) _o.SetFloor(x, ey, new WorldObject(WorldObjectType.Shaft));
        var mill = new WorldObject(WorldObjectType.Sawmill);
        _o.TryPlace(spot.X - 7, ey, mill);
        mill.Add(WorldObjectType.Log, 1);
        Tick(1f);
        Check(!Interactions.Powered(_o, spot.X - 7, ey, WorldObjectType.Sawmill), "a cold engine powers nothing");
        _a.X = spot.X; _a.Y = ey - 1; _a.Facing = Direction.South; Give(WorldObjectType.Coal, 2);
        Check(Do("LOAD"), "load coal into the engine");
        Tick(1f);
        Check(eng.On && Interactions.Powered(_o, spot.X - 7, ey, WorldObjectType.Sawmill), "fired and beside water, it powers the sawmill down the shaft");
        Tick(5f);
        Check(mill.CountOf(WorldObjectType.Log) == 0, "the sawmill works the log, four tiles from the engine");
        Tick(GameData.Info(WorldObjectType.SteamEngine).Burn * 2 - 4f);       // two coal's worth, less the time already run
        Check(!eng.On, "out of coal, the engine stops");

        Kits();
        HouseChecks();
    }

    // Big structures stand on 2x1 or 2x2 tiles; you carry them as one-tile kits.
    private static void Kits()
    {
        Console.WriteLine("-- Big structures and kits");
        var (kx, ky) = FindOpenArea(8, 4);
        ClearArea(kx, ky, kx + 7, ky + 3);
        int bx = kx + 2, by = ky + 2;                          // build facing north onto (bx, by)
        _a.X = bx; _a.Y = by + 1; _a.Facing = Direction.North; Give(WorldObjectType.SawmillKit);
        var plan = Interactions.BuildSpot(_a, _map, _o);
        Check(plan is { Why: null } && Interactions.For(_a, _map, _o)[0] is { Label: "BUILD SAWMILL", Hold: true },
            "holding a sawmill kit facing open ground: BUILD SAWMILL comes first (hold)");
        _o.TryPlace(bx + 1, by, new WorldObject(WorldObjectType.Stone));
        plan = Interactions.BuildSpot(_a, _map, _o);
        Check(plan is { Why: null } && plan.X == bx - 1, "a stone in the way: the 2x1 footprint shifts over to fit");
        _o.TryPlace(bx - 1, by, new WorldObject(WorldObjectType.Stone));
        var l = Labels();
        Check(l.Contains("BUILD SAWMILL: NEEDS 2x1 CLEAR") && l[0] == "DROP", "no room either way: dimmed with why, and E just drops the kit");
        ClearArea(kx, ky, kx + 7, ky + 3);
        Check(Do("BUILD SAWMILL") && _a.Held == null, "built");
        var mill = _o.GetAll(bx, by).FirstOrDefault(o => o.Type == WorldObjectType.Sawmill);
        var at = mill == null ? (-1, -1) : _o.AnchorOf(mill) ?? (-1, -1);
        Check(mill != null && _o.GetAll(at.Item1 + 1, at.Item2).FirstOrDefault() == mill && _o.IsSolid(at.Item1, at.Item2) && _o.IsSolid(at.Item1 + 1, at.Item2),
            "the sawmill stands on both tiles: either one is the sawmill, both block");
        Give(WorldObjectType.Stone); _a.X = at.Item1 + 1; _a.Y = at.Item2 + 1; _a.Facing = Direction.North;
        Check(!Labels().Contains("DROP"), "nothing can be dropped onto any part of it");
        // A belt into its far end feeds it; output comes out along its side onto a belt leading away.
        _o.SetFloor(at.Item1 + 2, at.Item2 + 0, new WorldObject(WorldObjectType.Belt) { Dir = Direction.West });
        _o.TryPlace(at.Item1 + 2, at.Item2, new WorldObject(WorldObjectType.Log));
        Tick(0.6f);
        Check(mill?.CountOf(WorldObjectType.Log) == 1, "a belt into the far end of the 2x1 sawmill feeds it");
        _o.SetFloor(at.Item1 - 1, at.Item2, new WorldObject(WorldObjectType.Belt) { Dir = Direction.West });
        mill.Add(WorldObjectType.Log, 0);
        Interactions.Finish(mill, Interactions.CurrentRecipe(mill), _map, _o, at.Item1 + 1, at.Item2);
        Check(_o.GetAll(at.Item1 - 1, at.Item2).Any(o => o.Type == WorldObjectType.BoardStack) || _o.GetAll(at.Item1 - 2, at.Item2).Any(o => o.Type == WorldObjectType.BoardStack),
            "its output goes onto the belt leading away, even from the other end");
        ClearArea(at.Item1 - 2, at.Item2, at.Item1 - 1, at.Item2); _o.SetFloor(at.Item1 + 2, at.Item2, null);
        mill.Add(WorldObjectType.Log, 1);
        _a.Held = null; _a.X = at.Item1; _a.Y = at.Item2 + 1; _a.Facing = Direction.North;
        Check(Labels().Contains("PACK UP: EMPTY IT FIRST") && !Interactions.For(_a, _map, _o).Any(o => o.Label == "PACK UP" && !o.Off), "a loaded sawmill won't pack up, and says why");
        Do("TAKE LOG");
        _a.Held = null;
        var pack = Interactions.For(_a, _map, _o).FirstOrDefault(o => o.Label == "PACK UP" && !o.Off);
        Check(pack is { Hold: true }, "empty, it packs up (hold)");
        pack?.Do();
        Check(_a.Held == new Stack(WorldObjectType.SawmillKit) && _o.GetAll(at.Item1, at.Item2).Count == 0 && _o.GetAll(at.Item1 + 1, at.Item2).Count == 0 && !_o.IsSolid(at.Item1 + 1, at.Item2),
            "packed: a sawmill kit in hand, both tiles clear");

        // A hut someone lives in stays up.
        ClearArea(kx, ky, kx + 7, ky + 3);
        _a.X = bx; _a.Y = by + 1; _a.Facing = Direction.North; Give(WorldObjectType.HutKit);
        Check(Do("PITCH HUT"), "pitch a 2x2 hut");
        var hut = _o.GetAll(bx, by).FirstOrDefault(o => o.Type == WorldObjectType.Hut);
        var hutAt = hut == null ? (-1, -1) : _o.AnchorOf(hut) ?? (-1, -1);
        var oldBusy = Interactions.Busy;
        var tenant = new Villager(new Microsoft.Xna.Framework.Vector2((kx + 6) * 16, (ky + 3) * 16), null, null);
        tenant.Join(new Microsoft.Xna.Framework.Point(hutAt.Item1, hutAt.Item2));
        Interactions.Busy = (o, p) => o.Type == WorldObjectType.Hut && tenant.Hut == new Microsoft.Xna.Framework.Point(p.X, p.Y) ? "SOMEONE LIVES HERE" : null;
        _a.Held = null;
        Check(Labels().Contains("PACK UP: SOMEONE LIVES HERE"), "a lived-in hut won't pack up");
        Interactions.Busy = oldBusy;
        Check(Do("PACK UP") && _a.Held == new Stack(WorldObjectType.HutKit), "an empty hut folds back into its kit");
        ClearArea(kx, ky, kx + 7, ky + 3);

        // What the table and forge make now: kits, not the structures.
        Check(GameData.Stations["table"].Where(r => GameData.Info(r.Out).Builds != null).Select(r => GameData.NameOf(r.Out)).OrderBy(n => n)
                .SequenceEqual(new[] { "furnace_kit", "hut_kit", "sawmill_kit", "shed_kit", "tannery_kit", "wheel_kit" })
            && GameData.Stations["forge"].Any(r => r.Out == WorldObjectType.EngineKit),
            "every big structure comes out of its station as a kit");
    }

    // Houses built a tile at a time (World/Houses.cs): the workbench makes the pieces, walls and
    // roofs pick their look from their neighbours, a door makes it a house, villagers move in.
    private static void HouseChecks()
    {
        Console.WriteLine("-- Houses");
        Check(GameData.Stations["table"].Any(r => r.Out == WorldObjectType.Workbench), "the table makes a workbench");
        var (wx, wy) = FindOpenArea(3, 3);
        wx++; wy++;
        _o.TryPlace(wx, wy, new WorldObject(WorldObjectType.Workbench));
        Plan(wx, wy, "WATTLE");
        Feed(wx, wy, (WorldObjectType.Stick, 2), (WorldObjectType.Clay, 1));
        Check(CountAround(wx, wy, WorldObjectType.Wattle) == 4, "workbench: two sticks and clay make 4 wattle");
        ClearArea(wx - 1, wy - 1, wx + 1, wy + 1);
        _o.TryPlace(wx, wy, new WorldObject(WorldObjectType.Kiln));
        Plan(wx, wy, "BRICKS");
        Feed(wx, wy, (WorldObjectType.Clay, 2), (WorldObjectType.BoardStack, 1));
        Check(CountAround(wx, wy, WorldObjectType.Bricks) == 4, "kiln: two clay fired with boards make 4 bricks");
        ClearArea(wx - 1, wy - 1, wx + 1, wy + 1);
        var (ox, oy) = FindOpenArea(7, 7);
        ox++; oy++;

        // Stand next to (x, y) facing it: from the south (facing north) or the north (facing south).
        void From(int x, int y, Direction f) { _a.X = x; _a.Y = f == Direction.North ? y + 1 : y - 1; _a.Facing = f; }
        // Do it from the front row's side for the front row, from behind for the back row.
        void On(int x, int y, WorldObjectType stack, string label, int hy2)
        {
            From(x, y, y == hy2 ? Direction.North : Direction.South); Give(stack, 8);
            Do(label);
        }
        int Ht(int x, int y) => Houses.Height(_o, x, y);
        Houses.Piece Top(int x, int y) => Houses.Pieces(_o, x, y).Last();
        List<Houses.Piece> Faces(int x, int y) => Houses.Pieces(_o, x, y).Where(p => p.Look == Houses.Look.Face).ToList();

        // A 5-wide house two deep: back row hy + 1, front row hy + 2.
        int hx = ox + 1, hy = oy + 1, front = hy + 2;
        From(hx, front, Direction.North); Give(WorldObjectType.Thatch, 8);
        Check(Labels().Contains("BUILD ROOF: NOTHING TO HOLD IT UP"), "a roof won't go up on bare ground, and says why");
        Give(WorldObjectType.Wattle, 8);
        Check(Do("BUILD WALL") && Ht(hx, front) == 1 && _a.Held == new Stack(WorldObjectType.Wattle, 7) && _o.IsSolid(hx, front),
            "the first wall piece claims the tile: solid, one off the stack");
        for (int x = hx; x < hx + 5; x++)
            foreach (int y in new[] { hy + 1, front })
                if (Ht(x, y) == 0) On(x, y, WorldObjectType.Wattle, "BUILD WALL", front);
        Check(Enumerable.Range(hx, 5).All(x => Ht(x, hy + 1) == 1 && Ht(x, front) == 1) && !_o.IsSolid(hx + 2, hy),
            "the footprint, 5x2, laid out first; the ground behind it stays open");
        From(hx, front, Direction.North); Give(WorldObjectType.Wattle, 8);
        Check(Do("RAISE WALL") && Ht(hx, front) == 2 && _a.Held == new Stack(WorldObjectType.Wattle, 7), "the next piece raises the column a storey");
        for (int x = hx; x < hx + 5; x++)
            foreach (int y in new[] { hy + 1, front })
                if (Ht(x, y) < 2) On(x, y, WorldObjectType.Wattle, "RAISE WALL", front);
        Check(Enumerable.Range(hx, 5).All(x => Ht(x, hy + 1) == 2 && Ht(x, front) == 2), "every column two storeys high");
        From(hx + 4, hy + 1, Direction.South); Give(WorldObjectType.Wattle, 8);
        Do("RAISE WALL");
        Check(Ht(hx + 4, hy + 1) == Houses.MaxStoreys && Labels().Contains("RAISE WALL: AS HIGH AS IT GOES"), "three storeys is as high as a wall goes");
        Check(Houses.Pieces(_o, hx + 4, hy + 1).Where(q => q.Look is Houses.Look.Face or Houses.Look.Step).ToList()
                  is [{ Look: Houses.Look.Step, Row: 2, Col: 1 | 4 }],
            "a part raised above the room in front of it shows its upper floor there, not a wall: back wall above, side wall's end");
        From(hx + 4, hy + 1, Direction.South); Give(WorldObjectType.Window);
        Check(Labels().Contains("FIT WINDOW: NO WALL FACE FREE HERE"), "no window on a room's inside step");
        _a.Held = null; Give(WorldObjectType.Wattle, 8);
        _a.Held = null;
        Check(Do("TAKE DOWN WALL") && Ht(hx + 4, hy + 1) == 2 && _a.Held == new Stack(WorldObjectType.Wattle), "the top storey comes down onto the stack");

        var fr = Faces(hx + 2, front);
        Check(fr.Count == 2 && fr[0] is { Col: Houses.Mid, Row: 1, Up: 0 } && fr[1] is { Col: Houses.Mid, Row: 0, Up: 1 }
              && Top(hx + 2, front) is { Look: Houses.Look.Rim, Up: 2, Col: 3, Row: 2 },
            "a front column draws its two storeys' faces and a rim above them, the room running on back and to the sides");
        Check(Faces(hx + 2, hy + 1).Count == 0 && Top(hx + 2, hy + 1) is { Look: Houses.Look.Rim, Up: 2 } && Faces(hx, front)[1].Col == Houses.Left,
            "the back row's faces hide behind the front's; its top draws over the ground behind; the ends take edge posts");
        Check(Houses.Pieces(_o, hx + 2, front).Any(q => q is { Look: Houses.Look.Floor, Row: 1 })
              && Houses.Pieces(_o, hx + 2, hy + 1).Any(q => q is { Look: Houses.Look.Inner, Col: 0 })
              && Houses.Pieces(_o, hx + 2, front).Any(q => q is { Look: Houses.Look.Inner, Col: 1 }),
            "bare, the block is a room open to the sky: the back wall's inside, the boards of the upper floor");

        From(hx, front, Direction.North); Give(WorldObjectType.Thatch, 8);
        Check(Do("BUILD ROOF") && Houses.PieceAt(_o, hx, front).Roof == WorldObjectType.ThatchRoof && _a.Held == new Stack(WorldObjectType.Thatch, 7),
            "a roof goes on top of a column, one off the stack");
        Give(WorldObjectType.Wattle, 8);
        Check(Labels().Contains("RAISE WALL: THE ROOF'S ON"), "no raising a roofed column");
        for (int x = hx; x < hx + 5; x++)
            foreach (int y in new[] { hy + 1, front })
                if (Houses.PieceAt(_o, x, y).Roof == null) On(x, y, WorldObjectType.Thatch, "BUILD ROOF", front);
        Check(Top(hx, hy + 1) is { Look: Houses.Look.Roof, Mask: Houses.E | Houses.S } && Top(hx + 2, front).Mask == (Houses.N | Houses.E | Houses.W)
              && Top(hx + 4, front).Mask == (Houses.N | Houses.W) && Faces(hx + 2, front)[1].Shade,
            "one roof over the block: ridge at the back, eave at the front, verges at the ends, the top storey in its shadow");
        Check(Houses.CastHeight(_o, hx, front) == 3 && Houses.CastHeight(_o, hx, front + 1) == 0,
            "for its shadow a roofed column stands its storeys and one more for the roof");
        Check(Houses.All(_o).Count == 0, "no door, no house yet");

        From(hx, front, Direction.North); Give(WorldObjectType.Door);
        Check(Labels().Contains("FIT DOOR"), "a door can go on any bottom storey's face, a corner too");
        _a.X = hx + 1;
        Check(Do("FIT DOOR") && Houses.PieceAt(_o, hx + 1, front).Storeys[0].Fit == Houses.Door && _a.Held == null, "fit a door on the bottom storey");
        var house = Houses.All(_o).FirstOrDefault();
        Check(house is { W: 5, H: 2, Storeys: 2, Room: 2 } && house.Door == new Point(hx + 1, front) && house.Name == "HOUSE 5x2, 2 STOREYS",
            "roofed columns with a door: a HOUSE 5x2, 2 storeys, room for 2 (20 storey-tiles)");
        _a.X = hx + 2; Give(WorldObjectType.Window);
        Check(Labels().Contains("FIT WINDOW: GROUND") && Labels().Contains("FIT WINDOW: UPSTAIRS"), "a window: pick the storey it goes on");
        Check(Do("FIT WINDOW: GROUND") && Houses.PieceAt(_o, hx + 2, front).Storeys[0].Fit == Houses.WinL && Houses.PieceAt(_o, hx + 3, front).Storeys[0].Fit == Houses.WinR,
            "with room, a window takes two wall faces side by side");
        Give(WorldObjectType.Window);
        Check(!Labels().Contains("FIT WINDOW: GROUND") && Do("FIT WINDOW: UPSTAIRS") && Houses.PieceAt(_o, hx + 2, front).Storeys[1].Fit == Houses.WinL,
            "the ground floor's taken: the next goes upstairs");
        _a.X = hx + 1; _a.Y = front + 2; Give(WorldObjectType.Wattle, 8);
        Check(Labels().Contains("BUILD WALL: THE DOOR'S IN THE WAY"), "no wall in front of a door");

        // Who lives here keeps it standing.
        var tenant = new Villager(new Vector2((ox + 6) * 16, (oy + 5) * 16), null, null);
        tenant.Join(house.Door);
        var oldUse = Houses.InUse;
        // (huts left standing elsewhere would draw wanderers of their own: set them aside)
        var huts = _o.AllObjects().Where(p => p.Obj.Type == WorldObjectType.Hut).ToList();
        foreach (var (x, y, o) in huts) _o.Remove(x, y, o);
        Houses.InUse = () => new[] { tenant.Hut.Value };
        From(hx + 1, front, Direction.North); _a.Held = null;
        Check(Labels().Contains("TAKE DOWN ROOF: SOMEONE LIVES HERE") && Labels().Contains("TAKE DOOR: SOMEONE LIVES HERE"),
            "not the roof over a lived-in house's door, nor the door itself");
        From(hx, front, Direction.North); _a.Held = null;
        Check(Do("TAKE DOWN ROOF") && Houses.All(_o) is [{ Tiles.Count: 9 }], "but a roof tile at the end can come off: it's still their home");
        Check(Do("BUILD ROOF") && Houses.All(_o) is [{ Tiles.Count: 10 }], "and go back on");
        From(hx + 5, front, Direction.North); Give(WorldObjectType.Bricks, 8);
        Check(Do("BUILD WALL") && Houses.All(_o) is [{ Tiles.Count: 10 }] && Faces(hx + 4, front)[0].Col == Houses.Right,
            "a garden wall can join onto a lived-in house: bare walls stand apart from it, with their own edge");
        _a.Held = null; Do("TAKE DOWN WALL");
        Check(Villager.Arrival(_map, _o, new[] { tenant }, new Point(ox + 6, oy + 5)) != null, "room for 2: with one moved in, it still draws a wanderer");
        var second = new Villager(new Vector2((ox + 5) * 16, (oy + 5) * 16), null, null);
        second.Join(house.Door);
        Check(Villager.Arrival(_map, _o, new[] { tenant, second }, new Point(ox + 6, oy + 5)) == null, "full: no more wanderers for it");
        Houses.InUse = () => new[] { tenant.Hut.Value, second.Hut.Value };
        From(hx, front, Direction.North); _a.Held = null; Do("TAKE DOWN ROOF");
        From(hx, hy + 1, Direction.South); _a.Held = null; Do("TAKE DOWN ROOF");
        From(hx + 1, hy + 1, Direction.South); _a.Held = null;
        Check(Houses.All(_o) is [{ Room: 2 }] && Labels().Contains("TAKE DOWN ROOF: SOMEONE LIVES HERE"),
            "with two living there, the roof can come in only as far as leaves room for two");
        From(hx, hy + 1, Direction.South); Give(WorldObjectType.Thatch, 8); Do("BUILD ROOF");
        From(hx, front, Direction.North); Give(WorldObjectType.Thatch, 8); Do("BUILD ROOF");
        Houses.InUse = oldUse;
        foreach (var (x, y, o) in huts) _o.TryPlace(x, y, o);

        // Taking it apart: from the top down, fittings off first, and a fitting left on a corner drops off.
        From(hx + 2, front, Direction.North); _a.Held = null;
        Check(Do("TAKE WINDOW") && _a.Held == new Stack(WorldObjectType.Window) && Houses.PieceAt(_o, hx + 3, front).Storeys[1].Fit == Houses.None
              && Houses.PieceAt(_o, hx + 3, front).Storeys[0].Fit == Houses.WinR, "take the upper window off: both halves come away, the lower stays");
        From(hx, front, Direction.North); _a.Held = null;
        Check(Do("TAKE DOWN ROOF") && Houses.PieceAt(_o, hx, front).Roof == null && _a.Held == new Stack(WorldObjectType.Thatch), "the roof comes off first");
        _a.Held = null;
        Check(Do("TAKE DOWN WALL") && Do("TAKE DOWN WALL") && Houses.PieceAt(_o, hx, front) == null && _a.Held == new Stack(WorldObjectType.Wattle, 2),
            "then the storeys, top down, until the tile is open ground again");
        Check(Houses.PieceAt(_o, hx + 1, front)?.Storeys[0].Fit == Houses.Door && Houses.All(_o) is [{ Tiles.Count: 9 }],
            "the door, now on the corner, still shows and stays: what's left is still a house");
        int windowsBefore = CountArea(hx - 3, front - 4, hx + 8, front + 5, WorldObjectType.Window);
        From(hx + 3, front + 1, Direction.North); Give(WorldObjectType.Wattle, 8);
        Check(Do("BUILD WALL") && Houses.PieceAt(_o, hx + 2, front).Storeys[0].Fit == Houses.None && Houses.PieceAt(_o, hx + 3, front).Storeys[0].Fit == Houses.None
              && CountArea(hx - 3, front - 4, hx + 8, front + 5, WorldObjectType.Window) == windowsBefore + 1,
            "a wall built in front of a window hides it: the window, both halves, drops off as one");

        // Raw walls: any shape, a storey at a time, materials mixed.
        ClearArea(ox, oy, ox + 6, oy + 5);
        foreach (var (x, h) in new[] { (ox + 1, 1), (ox + 2, 2), (ox + 3, 1) }) _o.TryPlace(x, oy + 3, Houses.Column(WorldObjectType.BrickWall, h));
        _o.Touch();
        Check(Faces(ox + 2, oy + 3) is [{ Col: Houses.Mid }, { Col: Houses.Single }] && Top(ox + 2, oy + 3) is { Look: Houses.Look.Cap, Col: 0, Row: 0, Up: 2 }
              && Top(ox + 1, oy + 3).Col == 0 && !_o.IsSolid(ox + 2, oy + 2),
            "a stepped brick wall: the pier's upper storey stands alone, each top capped on its own");
        From(ox + 1, oy + 3, Direction.North); Give(WorldObjectType.StoneBlocks, 8);
        Check(Do("RAISE WALL") && Houses.PieceAt(_o, ox + 1, oy + 3).Storeys[1].Wall == WorldObjectType.StoneWall && Faces(ox + 1, oy + 3)[1].Type == WorldObjectType.StoneWall
              && Faces(ox + 2, oy + 3)[1].Col == Houses.Single && Faces(ox + 1, oy + 3)[1].Col == Houses.Single && Top(ox + 1, oy + 3).Mask == 0,
            "a stone storey on a brick one: storeys can be different materials, and where they meet each has its edge");
        _a.Held = null;
        Check(Do("TAKE DOWN WALL") && _a.Held == new Stack(WorldObjectType.StoneBlocks), "and each comes back as what it was made of");

        // Roofs of different heights that touch meet as two roofs; a wing's eave runs on along the front.
        ClearArea(ox, oy, ox + 6, oy + 5);
        foreach (var (x, y, h) in new[] { (ox + 1, oy + 1, 2), (ox + 2, oy + 1, 2), (ox + 1, oy + 2, 2), (ox + 2, oy + 2, 2), (ox + 3, oy + 2, 1),
                                         (ox + 1, oy + 3, 1), (ox + 2, oy + 3, 1), (ox + 3, oy + 3, 1) })
            _o.TryPlace(x, y, Houses.Column(WorldObjectType.PlankWall, h, WorldObjectType.ShingleRoof));
        _o.Touch();
        Check(Top(ox + 2, oy + 2).Mask == (Houses.N | Houses.W) && Top(ox + 3, oy + 2).Mask == Houses.S
              && Top(ox + 2, oy + 3).Mask == (Houses.E | Houses.W) && Faces(ox + 2, oy + 2) is [{ Up: 1 }],
            "a tall roof beside a low one: two roofs with their own edges, one eave along the wing, the tall upper storey showing over it");
        ClearArea(ox, oy, ox + 6, oy + 5);

        // Any shape of roof: a ring round a yard, one row deep at the back, and a tower through it.
        void Put(int x, int y, int h, WorldObjectType? roof) => _o.TryPlace(x, y, Houses.Column(WorldObjectType.StoneWall, h, roof));
        foreach (var (x, y) in new[] { (1, 1), (2, 1), (3, 1), (4, 1), (1, 2), (4, 2), (1, 3), (2, 3), (3, 3), (4, 3) })
            Put(ox + x, oy + y, 1, WorldObjectType.SlateRoof);
        _o.Touch();
        Check(Top(ox + 1, oy + 1).Mask == (Houses.E | Houses.S) && Top(ox + 2, oy + 1).Mask == (Houses.E | Houses.W)
              && Top(ox + 1, oy + 2).Mask == (Houses.N | Houses.S) && Faces(ox + 2, oy + 1) is [{ Up: 0 }],
            "a roof round a yard: the back row runs on into the sides, with an eave over the yard and the wall under it showing");
        Check(Houses.All(_o).Count == 0, "no door yet");
        Houses.PieceAt(_o, ox + 2, oy + 3).Storeys[0].Fit = Houses.Door;
        _o.Touch();
        Check(Houses.All(_o) is [{ Tiles.Count: 10, W: 4, H: 3 }], "with a door it's a house, yard and all");
        From(ox + 2, oy + 1, Direction.South); _a.Held = null;
        Check(Do("TAKE DOWN ROOF"), "take one roof tile off the back row...");
        Give(WorldObjectType.StoneBlocks, 8);
        Check(Do("RAISE WALL") && Do("RAISE WALL") && Houses.All(_o) is [{ Tiles.Count: 9 }] && Faces(ox + 2, oy + 1).Count == 3,
            "...and raise a tower there: it stands bare through the roof, and the rest is still a house");
        Check(Top(ox + 1, oy + 1).Mask == Houses.S && Top(ox + 3, oy + 1).Mask == Houses.E && Top(ox + 4, oy + 1).Mask == (Houses.W | Houses.S),
            "the roof either side of the tower ends against it");
        ClearArea(ox, oy, ox + 6, oy + 5);

        // A tower one tile wide takes a narrow window, on whichever storey you pick.
        Put(ox + 2, oy + 2, 3, null);
        _o.Touch();
        From(ox + 2, oy + 2, Direction.North); Give(WorldObjectType.Window);
        Check(Labels().Contains("FIT WINDOW: GROUND") && Labels().Contains("FIT WINDOW: TOP STOREY") && Do("FIT WINDOW: TOP STOREY")
              && Houses.PieceAt(_o, ox + 2, oy + 2).Storeys[2].Fit == Houses.WinS && Faces(ox + 2, oy + 2)[2].Fit == Houses.WinS,
            "a window on a tower one tile wide: a narrow one, on the top storey");
        _a.Held = null;
        Check(Do("TAKE WINDOW") && _a.Held == new Stack(WorldObjectType.Window), "and it comes off again");
        ClearArea(ox, oy, ox + 6, oy + 5);
    }

    // An open patch of ground w x h (not solid, not water), its top-left corner.
    private static (int X, int Y) FindOpenArea(int w, int h)
    {
        for (int y = 1; y < _map.Height - h; y++)
            for (int x = 2; x < _map.Width - w; x++)
            {
                bool ok = true;
                for (int yy = y; yy < y + h && ok; yy++)
                    for (int xx = x; xx < x + w && ok; xx++)
                        ok = !_map.IsSolid(xx, yy) && !Interactions.IsWater(_map, xx, yy) && _o.GetAll(xx, yy).Count == 0;
                if (ok) return (x, y);
            }
        throw new Exception("no open area");
    }

    // Puts a big structure up the way a player would: holding its kit, standing beside a footprint
    // near (x, y) that fits (and that `want` accepts), then building. Returns the anchor or (-1, -1).
    private static (int X, int Y) BuildNear(WorldObjectType kit, int x, int y, Func<int, int, bool> want = null)
    {
        for (int r = 0; r <= 4; r++)
            for (int ay = y - r; ay <= y + r; ay++)
                for (int ax = x - r; ax <= x + r; ax++)
                {
                    if (Math.Max(Math.Abs(ax - x), Math.Abs(ay - y)) != r) continue;
                    if (_map.IsSolid(ax, ay) || _o.IsSolid(ax, ay)) continue;
                    foreach (var f in new[] { Direction.North, Direction.East, Direction.South, Direction.West })
                    {
                        _a.X = ax; _a.Y = ay; _a.Facing = f; Give(kit);
                        var plan = Interactions.BuildSpot(_a, _map, _o);
                        if (plan is not { Why: null } || (want != null && !want(plan.X, plan.Y))) continue;
                        var opt = Interactions.For(_a, _map, _o).FirstOrDefault(o => o.Hold && !o.Off && (o.Label.StartsWith("BUILD ") || o.Label.StartsWith("PITCH ")));
                        if (opt == null) continue;
                        opt.Do();
                        return (plan.X, plan.Y);
                    }
                }
        _a.Held = null;
        return (-1, -1);
    }

    private static Microsoft.Xna.Framework.Point FindWater()
    {
        for (int y = 2; y < 24; y++)
            for (int x = 3; x < 38; x++)
                if (Interactions.IsWater(_map, x, y) && !Interactions.IsWater(_map, x - 1, y) && !_map.IsSolid(x - 1, y) && !_map.IsSolid(x - 2, y)
                    && !_map.IsSolid(x - 3, y) && !_map.IsSolid(x - 4, y) && !Interactions.IsWater(_map, x - 4, y))
                    return new Microsoft.Xna.Framework.Point(x, y);
        throw new Exception("no water");
    }

    // The first tile in row y west of water, with open ground for a few tiles west of it.
    private static Microsoft.Xna.Framework.Point WaterEdgeInRow(int y)
    {
        for (int x = 8; x < 38; x++)
            if (Interactions.IsWater(_map, x + 1, y) && Enumerable.Range(x - 8, 9).All(xx => !_map.IsSolid(xx, y) && !Interactions.IsWater(_map, xx, y)))
                return new Microsoft.Xna.Framework.Point(x, y);
        throw new Exception("no water edge in row " + y);
    }

    private static void Think(Villager v, float seconds)
    {
        var gt = new Microsoft.Xna.Framework.GameTime(TimeSpan.Zero, TimeSpan.FromSeconds(1 / 60.0));
        for (float t = 0; t < seconds; t += 1 / 60f)
        {
            v.Think(_map, _o, null, gt);
            if ((int)(t * 20) != (int)((t + 1 / 60f) * 20)) { _o.Tick(0.05f); Automation.Tick(_map, _o, 0.05f); }
        }
    }

    private static void ClearArea(int x0, int y0, int x1, int y1)
    {
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                foreach (var o in _o.GetAll(x, y).ToList()) _o.Remove(x, y, o);
                _o.SetFloor(x, y, null);
            }
    }

    private static int CountArea(int x0, int y0, int x1, int y1, WorldObjectType t)
    {
        int n = 0;
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
                foreach (var o in _o.GetAll(x, y)) if (o.Type == t) n += Math.Max(1, o.Count);
        return n;
    }

    private static (int X, int Y) FindNear(int x, int y, WorldObjectType t)
    {
        for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
                if (_o.GetAll(x + dx, y + dy).Any(o => o.Type == t)) return (x + dx, y + dy);
        return (-1, -1);
    }

    private static Direction WaterDir(int x, int y) =>
        Interactions.IsWater(_map, x + 1, y) ? Direction.East : Interactions.IsWater(_map, x - 1, y) ? Direction.West :
        Interactions.IsWater(_map, x, y + 1) ? Direction.South : Direction.North;

    // A walkable tile, free of objects, next to water (skip = how many to pass over).
    private static (int, int) FindWaterEdge(int skip = 0)
    {
        for (int y = 1; y < _map.Height - 1; y++)
            for (int x = 2; x < _map.Width - 1; x++)
                if (!_map.IsSolid(x, y) && !Interactions.IsWater(_map, x, y) && _o.GetAll(x, y).Count == 0 && !_map.IsSolid(x - 1, y)
                    && Interactions.NextToWater(_map, x, y) && skip-- <= 0)
                    return (x, y);
        return (-1, -1);
    }

    // Generated worlds (World/WorldGen.cs), checked from the emitted map text alone over many
    // seeds: same seed same world; keys before locks; every tier's resources somewhere a hammer
    // gets you; the map loads; a wanderer can find a way in.
    // World/Heights.cs: rock stands up in storeys, rising toward the heart of a mass.
    private static void HeightChecks()
    {
        Console.WriteLine("-- Heights");
        const int N = 15;
        var l0 = new char[N, N]; var l1 = new char[N, N];
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                l0[y, x] = 'g';
                bool rock = (x >= 2 && x <= 12 && y >= 2 && y <= 12) || (y == 0 && x <= 3);
                l1[y, x] = rock ? (y + 1 < N && x >= 2 && x <= 12 && y + 1 <= 12 ? 'm' : 'M') : '*';
            }
        var m = new TileMap(l0, l1, MapLoader.OverworldDefs);
        Check(m.RockHeight(2, 7) == 1 && m.RockHeight(3, 7) == 1 && m.RockHeight(4, 7) == 2 && m.RockHeight(6, 7) == 3 && m.RockHeight(7, 7) == 3,
            "rock rises toward the heart of a mass: a storey at its edge, two further in, three in the middle");
        Check(m.RockHeight(0, 7) == 0 && m.RockHeight(-1, 7) == Heights.MaxStoreys && m.RockHeight(1, 0) == 1,
            "open ground stands no height; off the map counts as tall rock (no face shows at the edge), rock along it as any other");
        Check(m.IsRock(7, 12) && m.IsCliffFace(7, 12) && !m.IsCliffFace(7, 11), "the foot of a cliff is still its face, where stone is quarried");
        WalkChecks(m);
    }

    // Walking on raised ground and into houses (World/Heights.cs), on the rock test map: rock x 2..12,
    // y 2..12 (a storey high at its edge), open ground in the two columns east of it and rows below.
    private static void WalkChecks(TileMap m)
    {
        Console.WriteLine("-- Walking up and in");
        var o = new WorldObjectMap();
        var p = new Player(new Microsoft.Xna.Framework.Vector2(7 * 16, 14 * 16), null, null);
        var oldBodies = Entity.Bodies;
        Entity.Bodies = () => new Entity[] { p };
        bool Go(Direction d) { if (!p.TryStepForTest(d, m, o)) return false; p.FinishStepForTest(); return true; }
        bool At(int x, int y, int level, float lift) => p.Tile == new Microsoft.Xna.Framework.Point(x, y) && p.Level == level && p.Lift == lift;

        Check(Go(Direction.North) && !Go(Direction.North) && At(7, 13, 0, 0), "rock a storey high can't be walked up onto from the ground");
        Go(Direction.South);
        var lay = new Actor { X = 7, Y = 14, Facing = Direction.North, Held = new Stack(WorldObjectType.Stairs) };
        Interactions.For(lay, m, o).FirstOrDefault(x => x.Label == "LAY STAIRS")?.Do();
        Check(lay.Held == null && Heights.IsStairs(o, 7, 13) && Heights.StairsTop(m, o, 7, 13) == 1, "stairs laid at the foot of the rock climb to its top");
        Check(Go(Direction.North) && At(7, 13, 0, 0.5f) && p.Raised, "onto the stairs from their foot: half way up");
        Check(Go(Direction.North) && At(7, 12, 1, 1f), "and up onto the rock, a storey up");
        Check(Go(Direction.North) && At(7, 11, 1, 1f) && !Go(Direction.North), "along its top, but not up the next storey (no stairs)");
        Check(Go(Direction.West) && Go(Direction.West) && Go(Direction.West) && Go(Direction.West) && At(3, 11, 1, 1f), "the top of the rock is ground to walk along");
        Check(Go(Direction.West) && Go(Direction.West) && At(1, 11, 0, 0f) && !p.Raised, "off the edge you drop down to the ground");
        p.WarpTo(new Microsoft.Xna.Framework.Vector2(6 * 16, 13 * 16));
        Check(!Go(Direction.East) && At(6, 13, 0, 0), "a flight of stairs has walls at its sides");
        p.WarpTo(new Microsoft.Xna.Framework.Vector2(7 * 16, 11 * 16)); p.Settle(m, o);
        Check(At(7, 11, 1, 1f) && Go(Direction.South) && Go(Direction.South) && At(7, 13, 0, 0.5f) && Go(Direction.South) && At(7, 14, 0, 0), "and back down the way it climbs");
        o.TryPlace(1, 14, new WorldObject(WorldObjectType.Stairs));
        p.WarpTo(new Microsoft.Xna.Framework.Vector2(0 * 16, 14 * 16));
        Check(Heights.StairsTop(m, o, 1, 14) == 0 && !Go(Direction.East), "stairs going nowhere are only in the way");

        // A bare wall's top is walked on like rock; a roof isn't.
        o.TryPlace(14, 10, Houses.Column(WorldObjectType.StoneWall, 2));
        o.TryPlace(14, 11, Houses.Column(WorldObjectType.StoneWall, 1));
        o.TryPlace(14, 12, new WorldObject(WorldObjectType.Stairs));
        o.Touch();
        p.WarpTo(new Microsoft.Xna.Framework.Vector2(14 * 16, 13 * 16));
        Check(Go(Direction.North) && Go(Direction.North) && At(14, 11, 1, 1f) && !Go(Direction.North), "up stairs onto a wall's top; a taller wall behind it needs its own");
        Check(Go(Direction.West) && At(13, 11, 0, 0), "and off its side to the ground");
        p.WarpTo(new Microsoft.Xna.Framework.Vector2(14 * 16, 11 * 16)); p.Settle(m, o);
        o.Remove(14, 11, Houses.PieceAt(o, 14, 11)); o.Touch(); p.Settle(m, o);
        Check(At(14, 11, 0, 0), "a wall taken down from under you leaves you on the ground");

        // A house: in through the door from the front, about inside, out the same way.
        o.TryPlace(13, 5, Houses.Column(WorldObjectType.StoneWall, 1, WorldObjectType.SlateRoof));
        o.TryPlace(14, 5, Houses.Column(WorldObjectType.StoneWall, 1, WorldObjectType.SlateRoof));
        o.TryPlace(13, 6, Houses.Column(WorldObjectType.StoneWall, 1, WorldObjectType.SlateRoof));
        o.TryPlace(14, 6, Houses.Column(WorldObjectType.StoneWall, 1, WorldObjectType.SlateRoof));
        o.Touch(); Houses.PieceAt(o, 13, 6).Storeys[0].Fit = Houses.Door; o.Touch();
        p.WarpTo(new Microsoft.Xna.Framework.Vector2(14 * 16, 7 * 16));
        Check(Houses.At(o, 13, 6) != null && !Go(Direction.North), "a house's wall is still a wall from outside");
        Check(Go(Direction.West) && Go(Direction.North) && At(13, 6, 0, 0) && p.Indoors(o), "in through the door");
        Check(Go(Direction.North) && Go(Direction.East) && Go(Direction.South) && At(14, 6, 0, 0) && p.Indoors(o), "and about the room inside");
        Check(!Go(Direction.South) && !Go(Direction.East), "the walls hold from inside too");
        Check(Go(Direction.West) && Go(Direction.South) && At(13, 7, 0, 0) && !p.Indoors(o), "and out through the door again");
        Entity.Bodies = oldBodies;
    }

    private static void WorldGenChecks()
    {
        Console.WriteLine("-- Worldgen");
        var a = WorldGen.Generate(7); var b = WorldGen.Generate(7);
        Check(a.Layer1.SequenceEqual(b.Layer1) && a.Layer0.SequenceEqual(b.Layer0), "the same seed makes the same world");
        ClearAround(5, 16);
        _o.TryPlace(5, 16, new WorldObject(WorldObjectType.Thicket, isNatural: true)); Face(5, 16);
        Give(WorldObjectType.CrudeAxe);
        Check(Do("CLEAR") && At(5, 16, WorldObjectType.Thicket) == null && CountAround(5, 16, WorldObjectType.Stick) == 0, "an axe clears a thicket clean away (no litter in the pass)");
        ClearAround(5, 16);
        _o.TryPlace(5, 16, new WorldObject(WorldObjectType.Stump, isNatural: true)); Face(5, 16);
        Check(Do("GRUB OUT") && At(5, 16, WorldObjectType.Stump) == null, "an axe grubs out a stump: felled ground can be cleared");
        Check(!WorldGen.Generate(8).Layer1.SequenceEqual(a.Layer1), "another seed makes another");
        ClearAround(5, 16);
        _o.TryPlace(5, 16, new WorldObject(WorldObjectType.Rockfall, isNatural: true)); Face(5, 16);
        Give(WorldObjectType.Rope);
        Check(!Labels().Any(l => l.StartsWith("BREAK") || l.StartsWith("LIFT") || l.StartsWith("PICK")), "a rockfall can't be lifted or broken by hand");
        Give(WorldObjectType.StoneHammer);
        var brk = Interactions.For(_a, _map, _o).FirstOrDefault(o => o.Label == "BREAK");
        Check(brk?.Need == 3, "a hammer breaks a rockfall in 3 swings");
        Do("BREAK");
        Check(At(5, 16, WorldObjectType.Rockfall) == null && CountAround(5, 16, WorldObjectType.Stone) >= 2, "a broken rockfall leaves stone and an open way");

        int seeds = 40, ok = 0, gated = 0, tiered = 0, loads = 0, arrive = 0;
        var problems = new List<string>();
        for (int seed = 1; seed <= seeds; seed++)
        {
            var w = WorldGen.Generate(seed);
            int W = w.Layer1[0].Length, H = w.Layer1.Length;
            char At(int x, int y) => x < 0 || y < 0 || x >= W || y >= H ? 'm' : w.Layer1[y][x];
            bool Water(int x, int y) => x >= 0 && y >= 0 && x < W && y < H && w.Layer0[y][x] == 'w';
            bool Open(int x, int y, int stage)
            {
                char c = At(x, y);
                if (c == 'm' || c == 'M' || Water(x, y) || "CNAI".Contains(c)) return false;
                if (c == 'T' || c == 'Z') return stage >= 1;
                if (c == 'Q') return stage >= 2;
                return true;
            }
            HashSet<(int, int)> Reach(int stage)
            {
                var seen = new HashSet<(int, int)> { (w.Spawn.X, w.Spawn.Y) };
                var q = new Queue<(int, int)>(seen);
                while (q.Count > 0)
                {
                    var (x, y) = q.Dequeue();
                    foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                        if (Open(x + dx, y + dy, stage) && seen.Add((x + dx, y + dy))) q.Enqueue((x + dx, y + dy));
                }
                return seen;
            }
            int Near(HashSet<(int, int)> r, char c)
            {
                int n = 0;
                for (int y = 0; y < H; y++)
                    for (int x = 0; x < W; x++)
                        if (At(x, y) == c && (r.Contains((x, y)) || r.Contains((x + 1, y)) || r.Contains((x - 1, y)) || r.Contains((x, y + 1)) || r.Contains((x, y - 1)))) n++;
                return n;
            }
            var r0 = Reach(0); var r1 = Reach(1); var r2 = Reach(2);
            bool keys = Near(r0, 'S') >= 2 && Near(r0, 'F') >= 1 && Near(r1, 'S') + Near(r1, 'O') + Near(r1, 'B') >= 3;
            if (keys) ok++; else problems.Add($"seed {seed}: keys");
            // Gated: the axe and the hammer each open up ground that was shut.
            if (r1.Count > r0.Count && r2.Count > r1.Count) gated++; else problems.Add($"seed {seed}: gates open nothing");
            // Tiered: coal and iron only behind the rockfall or the thicket, never in the home side.
            bool far = Near(r0, 'I') == 0 && Near(r2, 'I') >= 2 && Near(r2, 'A') >= 2 && Near(r2, 'C') >= 2 && Near(r2, 'N') >= 1 && Near(r2, 'Y') >= 3;
            if (far) tiered++; else problems.Add($"seed {seed}: tiers");
            try
            {
                var (map, spawn, _, objs) = MapLoader.Load(w.Layer0, w.Layer1, MapLoader.OverworldDefs);
                loads++;
                // A hut by the start, and a wanderer to walk in to it.
                var om = new WorldObjectMap();
                var solid = new Dictionary<char, WorldObjectType> { ['T'] = WorldObjectType.Tree, ['C'] = WorldObjectType.CopperVein, ['N'] = WorldObjectType.TinVein,
                    ['A'] = WorldObjectType.CoalSeam, ['I'] = WorldObjectType.IronVein, ['Q'] = WorldObjectType.Rockfall, ['Z'] = WorldObjectType.Thicket };
                for (int y = 0; y < H; y++)
                    for (int x = 0; x < W; x++)
                        if (solid.TryGetValue(At(x, y), out var st)) om.TryPlace(x, y, new WorldObject(st, isNatural: true));
                var hutAt = Enumerable.Range(0, 200).Select(i => new Point(w.Spawn.X - 6 + i % 14, w.Spawn.Y - 6 + i / 14))
                    .Where(p => p != w.Spawn && Enumerable.Range(0, 4).All(k => !map.IsSolid(p.X + k % 2, p.Y - k / 2) && "TCNAIQ".IndexOf(At(p.X + k % 2, p.Y - k / 2)) < 0))
                    .First();
                bool placed = om.TryPlace(hutAt.X, hutAt.Y, new WorldObject(WorldObjectType.Hut));
                var entry = Villager.Arrival(map, om, new List<Villager>(), w.Spawn);
                if (entry is { } e && r2.Contains((e.X, e.Y))) arrive++;
                else problems.Add($"seed {seed}: no way in for a wanderer (hut at {hutAt} placed={placed}, entry {entry})");
            }
            catch (Exception e) { problems.Add($"seed {seed}: load {e.Message}"); }
        }
        Check(ok == seeds, $"keys before locks: stick and flint at the start, stone within an axe's reach ({ok}/{seeds} seeds)");
        Check(gated == seeds, $"the axe and then the hammer each open up new ground ({gated}/{seeds})");
        Check(tiered == seeds, $"iron never at home; copper, tin, coal, iron and clay all reachable ({tiered}/{seeds})");
        Check(loads == seeds, $"every world loads as a map ({loads}/{seeds})");
        Check(arrive == seeds, $"a wanderer can always walk in to a hut by the start ({arrive}/{seeds})");
        foreach (var p in problems.Take(8)) Console.WriteLine("   " + p);
    }
}
