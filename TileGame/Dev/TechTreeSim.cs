using System;
using System.Collections.Generic;
using System.Linq;
using TileGame.Entities;
using TileGame.World;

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

    private static List<string> Labels() => Interactions.For(_a, _map, _o).Select(o => o.Label).ToList();

    private static bool Do(string label)
    {
        var opt = Interactions.For(_a, _map, _o).FirstOrDefault(o => o.Label == label);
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
        for (int i = 0; i < 12 && Interactions.CurrentRecipe(_o.GetAll(x, y)[0])?.Name != name; i++)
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
        Check(Do("PICK UP") && _a.Held?.Type == WorldObjectType.Stick, "pick up a stick");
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
        _a.Held = null; Check(Do("PICK UP") && _a.Held == new Stack(WorldObjectType.BoardStack, 4), "pick up the whole stack (x4)");
        Check(Do("BUILD TABLE") && At(5, Y, WorldObjectType.Table) != null && _a.Held == null, "4 boards build a table");
        int tableX = 5;

        Console.WriteLine("-- Tier 1: settler");
        ClearAround(9, Y);
        Give(WorldObjectType.Stick); _o.TryPlace(9, Y, new WorldObject(WorldObjectType.Stone)); Face(9, Y);
        l = Labels();
        Check(l.Contains("COMBINE STONE AXE") && l.Contains("COMBINE STONE HAMMER"), "stick + stone offers STONE AXE and STONE HAMMER");
        Check(Do("COMBINE STONE HAMMER") && _a.Held?.Type == WorldObjectType.StoneHammer, "make a stone hammer");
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

        // Water wheel beside the lake, sawmill beside the wheel
        var (ex, ey) = FindWaterEdge(2);
        ClearAround(ex, ey);
        _a.X = ex - 1; _a.Y = ey; _a.Facing = Direction.East;
        Give(WorldObjectType.WaterWheel);
        Check(Do("PLACE") && At(ex, ey, WorldObjectType.WaterWheel) != null, "water wheel placed next to water");
        Give(WorldObjectType.WaterWheel); _a.X = 3; _a.Y = Y; ClearAround(4, Y);
        Check(!Labels().Contains("PLACE"), "a water wheel can't go down away from water");
        int sx = ex - 1, sy = ey;
        if (_map.IsSolid(sx, sy) || _o.GetAll(sx, sy).Count > 0) { sx = ex; sy = ey + 1; }
        _o.TryPlace(sx, sy, new WorldObject(WorldObjectType.Sawmill));
        Check(Interactions.Powered(_o, sx, sy), "sawmill next to the wheel is powered");
        Face(sx, sy);
        for (int i = 0; i < 4; i++) { Give(WorldObjectType.Log); Do("DEPOSIT LOG"); }
        var mill = At(sx, sy, WorldObjectType.Sawmill);
        Check(mill.CountOf(WorldObjectType.Log) == 4, "sawmill queues 4 logs");
        Tick(17);
        Check(mill.CountOf(WorldObjectType.Log) == 0 && CountAround(sx, sy, WorldObjectType.BoardStack) >= 1, "powered sawmill turns all 4 logs to boards on its own");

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
        ClearArea(20, 1, 36, 3);
        var wood = new Villager(new Microsoft.Xna.Framework.Vector2(22 * 16, 2 * 16), null, null);
        var player = new Player(new Microsoft.Xna.Framework.Vector2(21 * 16, 2 * 16), null, null) { Held = new Stack(WorldObjectType.Wheat) };
        Check(wood.OptionsFor(player).Any(o => o.Label == "OFFER WHEAT: RECRUIT"), "a wanderer can be recruited with wheat");
        wood.OptionsFor(player).First().Do();
        Check(wood.Job == Villager.Role.Idle && player.Held == null, "recruited: wheat eaten, villager joins");
        player.Held = new Stack(WorldObjectType.StoneAxe);
        wood.OptionsFor(player).First(o => o.Label.StartsWith("GIVE AXE")).Do();
        Check(wood.Job == Villager.Role.Woodcutter && wood.Held?.Type == WorldObjectType.StoneAxe, "given an axe, it becomes a woodcutter");
        _o.TryPlace(26, 2, new WorldObject(WorldObjectType.Tree, isNatural: true));
        Think(wood, 60);
        Check(At(26, 2, WorldObjectType.Stump) != null, "woodcutter walks over and fells the tree");
        Check(CountArea(20, 1, 36, 3, WorldObjectType.BoardStack) == 6, "then chops its log into boards (stone axe: 6)");

        var hauler = new Villager(new Microsoft.Xna.Framework.Vector2(30 * 16, 2 * 16), null, null);
        player.Held = new Stack(WorldObjectType.Wheat); hauler.OptionsFor(player).First().Do();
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

        Console.WriteLine($"== {_pass} passed, {_fail} failed");
        return _fail;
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
}
