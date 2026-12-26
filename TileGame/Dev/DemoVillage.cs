using System;
using System.Linq;
using Microsoft.Xna.Framework;
using TileGame.Entities;
using TileGame.World;

namespace TileGame.Dev;

// NP_DEMO=village: pre-builds a small tier-4 settlement in the overworld's open south half so the
// later tech-tree systems can be seen running together (tools/village_demo.txt records it).
// Everything placed here is something the player can build in normal play.
public static class DemoVillage
{
    public static void Setup(SceneState scene, Player player, Func<Vector2, Villager> makeVillager)
    {
        var o = scene.Objects;
        void Clear(int x, int y) { foreach (var w in o.GetAll(x, y).ToList()) o.Remove(x, y, w); o.SetFloor(x, y, null); }
        WorldObject Put(int x, int y, WorldObjectType t, int count = 0)
        {
            Clear(x, y);
            var w = new WorldObject(t, count);
            o.Place(x, y, w);
            return w;
        }
        // A big structure: its whole footprint cleared first (anchor = bottom-left tile).
        WorldObject Big(int x, int y, WorldObjectType t)
        {
            foreach (var (fx, fy) in WorldObjectMap.Tiles(x, y, t)) Clear(fx, fy);
            var w = new WorldObject(t);
            if (!o.TryPlace(x, y, w)) Console.Error.WriteLine($"demo: no room for {t} at {x},{y}");
            return w;
        }
        WorldObject Station(int x, int y, WorldObjectType t, string plan)
        {
            var w = GameData.Info(t).IsBig ? Big(x, y, t) : Put(x, y, t);
            var list = GameData.Stations[w.Info.Station];
            w.RecipeIndex = Math.Max(0, list.FindIndex(r => r.Name == plan));
            return w;
        }

        // Keep the south lane (row 24) clear of felled timber: no trees right beside it.
        foreach (var (x, y) in new[] { (21, 23), (27, 22), (22, 22), (24, 18), (22, 17) }) Clear(x, y);

        // Rail from the quarry to a kiln, a minecart waiting at the quarry end.
        for (int x = 8; x <= 17; x++) { Clear(x, 23); o.SetFloor(x, 23, new WorldObject(WorldObjectType.Rail) { Dir = Direction.East }); }
        o.TryPlace(8, 23, new WorldObject(WorldObjectType.Minecart) { Dir = Direction.East });
        var kiln = Station(18, 23, WorldObjectType.Kiln, "COPPER INGOT");
        kiln.Add(WorldObjectType.CopperOre, 1);
        kiln.Add(WorldObjectType.BoardStack, 1);

        // Workshop row: table, forge, a second kiln.
        Station(15, 19, WorldObjectType.Table, "CART");
        var forge = Station(17, 19, WorldObjectType.Forge, "RAILS");
        Station(19, 19, WorldObjectType.Kiln, "CLAY JUG");
        Put(16, 21, WorldObjectType.StoneHammer);

        // Stream: a 2x1 water wheel on the bank powering a 2x1 sawmill; a belt feeds it logs from
        // the west, and one tile of belt drops its boards south into a 2x2 shed.
        var wheel = Big(30, 20, WorldObjectType.WaterWheel);
        Station(28, 20, WorldObjectType.Sawmill, "BOARDS");
        for (int x = 23; x <= 27; x++) { Clear(x, 20); o.SetFloor(x, 20, new WorldObject(WorldObjectType.Belt) { Dir = Direction.East }); }
        foreach (var x in new[] { 23, 24, 25, 26 }) o.TryPlace(x, 20, new WorldObject(WorldObjectType.Log));
        Clear(29, 21); o.SetFloor(29, 21, new WorldObject(WorldObjectType.Belt) { Dir = Direction.South });
        Big(29, 23, WorldObjectType.StorageShed);
        Big(26, 23, WorldObjectType.StorageShed).Add(WorldObjectType.Stone, 5);

        // A small farm by the path: plots at every stage.
        var stages = new[] { WorldObjectType.Soil, WorldObjectType.Sprout, WorldObjectType.Crop, WorldObjectType.CropRipe };
        for (int x = 17; x <= 20; x++)
            for (int y = 13; y <= 14; y++)
                Put(x, y, stages[(x - 17 + (y - 13) * 2) % 4]);
        Put(20, 13, WorldObjectType.CropRipe);
        Put(17, 14, WorldObjectType.CropRipe); Put(19, 13, WorldObjectType.CropRipe);

        // Steam by the stream: a 2x1 engine on the bank, a shaft run west to a 2x2 blast furnace
        // with a charge of ore waiting, and loose coal to fire it with.
        var engine = Big(31, 17, WorldObjectType.SteamEngine);
        for (int x = 26; x <= 30; x++) { Clear(x, 17); o.SetFloor(x, 17, new WorldObject(WorldObjectType.Shaft) { Dir = Direction.East }); }
        var furnace = Station(24, 17, WorldObjectType.BlastFurnace, "IRON INGOT");
        furnace.Add(WorldObjectType.IronOre, 4); furnace.Add(WorldObjectType.Coal, 2);
        Put(31, 18, WorldObjectType.Coal, 4);

        // A copper pipe from the stream along row 13, a 2x1 tannery under its end, a loom beside.
        for (int x = 21; x <= 30; x++) { Clear(x, 13); o.SetFloor(x, 13, new WorldObject(WorldObjectType.Pipe) { Dir = Direction.East }); }
        Station(21, 14, WorldObjectType.Tannery, "LEATHER").Add(WorldObjectType.Hide, 1);
        Station(23, 14, WorldObjectType.Loom, "CLOTH").Add(WorldObjectType.Fiber, 2);

        // A pack beast with a load of stone, and a water wheel kit left on the bank to put up.
        Put(25, 18, WorldObjectType.PackBeast).Add(WorldObjectType.Stone, 3);
        Put(29, 15, WorldObjectType.WheelKit);

        // 2x2 huts: the farmer's by the fields, the woodcutter's by the trees, the hauler's by the
        // sheds, the miner's by the quarry, and two free ones so the wanderer can join.
        Big(17, 11, WorldObjectType.Hut); Big(19, 11, WorldObjectType.Hut); Big(21, 11, WorldObjectType.Hut);
        Big(20, 22, WorldObjectType.Hut); Big(24, 23, WorldObjectType.Hut); Big(12, 17, WorldObjectType.Hut);

        // Villagers: a woodcutter by the trees, a board hauler by the shed, a wanderer to recruit.
        var wood = makeVillager(new Vector2(23 * 16, 21 * 16));
        Recruit(wood, new Point(20, 22), new Stack(WorldObjectType.StoneAxe), give: true);
        var hauler = makeVillager(new Vector2(28 * 16, 21 * 16));
        Recruit(hauler, new Point(24, 23), new Stack(WorldObjectType.BoardStack), give: false);
        var wanderer = makeVillager(new Vector2(22 * 16, 13 * 16));      // already waiting by a free hut
        var farmer = makeVillager(new Vector2(18 * 16, 12 * 16));
        Recruit(farmer, new Point(17, 11), new Stack(WorldObjectType.Sickle), give: true);
        var miner = makeVillager(new Vector2(12 * 16, 18 * 16));
        Recruit(miner, new Point(12, 17), new Stack(WorldObjectType.BronzePick), give: true);
        scene.Villagers.AddRange(new[] { wood, hauler, wanderer, farmer, miner });

        // The player starts at the quarry end of the rail with a lump of copper ore.
        player.WarpTo(new Vector2(7 * 16, 23 * 16));
        player.Held = new Stack(WorldObjectType.CopperOre);
    }

    // NP_DEMO=houses: the village plus a street of buildings raised a tile at a time (World/Houses.cs)
    // in the open north-west, a workbench, and the player holding bricks to build more.
    public static void Street(SceneState scene, Player player)
    {
        var o = scene.Objects;
        void Clear(int x, int y) { foreach (var w in o.GetAll(x, y).ToList()) o.Remove(x, y, w); o.SetFloor(x, y, null); }
        for (int y = 1; y <= 9; y++)
            for (int x = 3; x <= 14; x++) Clear(x, y);
        // The footprint row by row, back to front: a digit is the column's storeys, '.' open ground.
        // Fittings go on afterwards with Fit.
        void Build(int x0, int y0, WorldObjectType wall, WorldObjectType? roof, params string[] rows)
        {
            for (int j = 0; j < rows.Length; j++)
                for (int i = 0; i < rows[j].Length; i++)
                {
                    if (rows[j][i] == '.') continue;
                    Clear(x0 + i, y0 + j);
                    o.TryPlace(x0 + i, y0 + j, Houses.Column(wall, rows[j][i] - '0', roof));
                }
        }
        void Fit(int x, int y, int storey, byte fit) => Houses.PieceAt(o, x, y).Storeys[storey].Fit = fit;
        void Window(int x, int y, int storey) { Fit(x, y, storey, Houses.WinL); Fit(x + 1, y, storey, Houses.WinR); }

        Build(3, 5, WorldObjectType.WattleWall, WorldObjectType.ThatchRoof, "111", "111");
        o.Touch(); Fit(4, 6, 0, Houses.Door);
        Build(7, 3, WorldObjectType.PlankWall, WorldObjectType.ShingleRoof, "22222", "22222", "22222");
        o.Touch(); Fit(10, 5, 0, Houses.Door); Window(8, 5, 0); Window(8, 5, 1);
        // A brick garden wall with a taller gate pier, and a stone tower on its own.
        Build(3, 8, WorldObjectType.BrickWall, null, "11112");
        Build(13, 4, WorldObjectType.StoneWall, null, "3");
        // Out east: a stone house two storeys high with a one-storey wing in front.
        Build(21, 2, WorldObjectType.StoneWall, WorldObjectType.SlateRoof, "222222", "222222", "....111");
        o.Touch(); Fit(22, 3, 0, Houses.Door); Window(23, 3, 1);
        o.TryPlace(13, 7, new WorldObject(WorldObjectType.Workbench));
        o.Touch();
        player.WarpTo(new Vector2(11 * 16, 8 * 16));
        player.Held = new Stack(WorldObjectType.Bricks, 8);
    }

    // NP_DEMO=heights: the street of houses, with two flights of stairs to lay and empty hands
    // (tools/heights_demo.txt walks into a house, up a tower and along a wall).
    public static void Heights(SceneState scene, Player player)
    {
        var o = scene.Objects;
        foreach (var (x, y) in new[] { (11, 9), (12, 9) })
        {
            foreach (var w in o.GetAll(x, y).ToList()) o.Remove(x, y, w);
            o.SetFloor(x, y, null);
            o.TryPlace(x, y, new WorldObject(WorldObjectType.Stairs));
        }
        o.Touch();
        player.Held = null;
    }

    // NP_DEMO=build: the village, with the open north-west cleared into a building site and the makings
    // of a four-wide house beside it: wattle and thatch in stacks, a door and a window.
    // tools/house_demo.txt builds it there a tile at a time: footprint x 6..9, rows 5..6, two storeys.
    public static void BuildSite(SceneState scene, Player player)
    {
        var o = scene.Objects;
        for (int y = 1; y <= 9; y++)
            for (int x = 3; x <= 14; x++) { foreach (var w in o.GetAll(x, y).ToList()) o.Remove(x, y, w); o.SetFloor(x, y, null); }
        o.TryPlace(3, 3, new WorldObject(WorldObjectType.Thatch, 8));
        o.TryPlace(3, 6, new WorldObject(WorldObjectType.Wattle, 8));
        o.TryPlace(12, 3, new WorldObject(WorldObjectType.Door));
        o.TryPlace(12, 5, new WorldObject(WorldObjectType.Window));
        o.Touch();
        player.WarpTo(new Vector2(5 * 16, 7 * 16));
        player.Held = new Stack(WorldObjectType.Wattle, 8);
    }

    // NP_DEMO=walls: a test yard of walls and houses at every stage of building and in odd shapes,
    // on the bare overworld, for checking how columns draw. Four screens: NP_WARP=12,6 12,13 12,20 24,20.
    // Rows back to front: a digit is a bare column that many storeys high, a letter a/b/c a roofed
    // one 1/2/3 high, '.' open ground.
    public static void WallTest(SceneState scene, Player player)
    {
        var o = scene.Objects;
        void Clear(int x, int y) { foreach (var w in o.GetAll(x, y).ToList()) o.Remove(x, y, w); o.SetFloor(x, y, null); }
        for (int y = 2; y <= 24; y++)
            for (int x = 2; x <= 30; x++) if (y != 15) Clear(x, y);
        void Build(int x0, int y0, WorldObjectType wall, WorldObjectType roof, params string[] rows)
        {
            for (int j = 0; j < rows.Length; j++)
                for (int i = 0; i < rows[j].Length; i++)
                {
                    char ch = rows[j][i];
                    if (ch == '.') continue;
                    bool roofed = ch is >= 'a' and <= 'c';
                    o.TryPlace(x0 + i, y0 + j, Houses.Column(wall, roofed ? ch - 'a' + 1 : ch - '0', roofed ? roof : null));
                }
            o.Touch();
        }
        void Fit(int x, int y, int storey, byte fit) { Houses.PieceAt(o, x, y).Storeys[storey].Fit = fit; o.Touch(); }
        void Window(int x, int y, int storey) { Fit(x, y, storey, Houses.WinL); Fit(x + 1, y, storey, Houses.WinR); }
        var (wa, th) = (WorldObjectType.WattleWall, WorldObjectType.ThatchRoof);
        var (pl, sh) = (WorldObjectType.PlankWall, WorldObjectType.ShingleRoof);
        var (st, sl) = (WorldObjectType.StoneWall, WorldObjectType.SlateRoof);
        var br = WorldObjectType.BrickWall;

        // One 4x2 house, stage by stage, left to right and down.
        Build(3, 3, wa, th, "1111", "11..");
        Build(8, 3, wa, th, "1111", "1111");
        Build(13, 3, wa, th, "1111", "2211");
        Build(18, 3, wa, th, "2222", "1122");
        Build(3, 7, wa, th, "2222", "2222");
        Build(8, 7, wa, th, "bb22", "bb22");
        Build(13, 7, wa, th, "bbbb", "22bb");
        Build(18, 7, wa, th, "bbbb", "bbbb");
        Fit(19, 8, 0, Houses.Door); Window(20, 8, 1);
        // Odd shapes: an L, a courtyard, a tower through a roof, rising to the back, falling to the back.
        Build(3, 11, pl, sh, "b..", "b..", "bbb");
        Build(7, 11, pl, sh, "aaaa", "a..a", "aaaa");
        Build(12, 11, st, sl, "a3a", "aaa");
        Build(16, 11, st, sl, "ccc", "bbb", "aaa");
        Build(20, 11, st, sl, "aa", "cc");

        // Walls: a brick yard, heights in a checkerboard, roofs on every other column, single columns.
        Build(3, 16, br, th, "11111", "1...1", "1...1", "11.11");
        Build(9, 16, br, th, "121", "212", "121");
        Build(13, 16, pl, sh, "a1a1", "1a1a");
        Build(13, 19, pl, sh, "1.2.3", ".....", "a.b.c");
        // A house with a garden wall joined to its side, and a wall one tile wide running back.
        Build(19, 16, pl, sh, "bbb", "bbb");
        Build(22, 17, br, sh, "1111");
        Fit(20, 17, 0, Houses.Door);
        Build(27, 16, st, sl, "2", "2", "2", "2");
        Build(29, 16, st, sl, "1", "2", "3", "2");
        // Storeys of mixed stuff: brick on stone, planks on brick, stone on wattle.
        void Stack(int x, int y, params WorldObjectType[] walls)
        {
            var c = Houses.Column(walls[0], 1);
            foreach (var w in walls.Skip(1)) c.Storeys.Add(new Storey(w));
            o.TryPlace(x, y, c);
            o.Touch();
        }
        Stack(19, 21, st, br); Stack(20, 21, st, br); Stack(21, 21, br, pl, pl); Stack(22, 21, wa, st);
        Stack(19, 22, st); Stack(20, 22, st); Stack(21, 22, br); Stack(22, 22, wa);
        // A tower one tile wide, roofed, with a door and narrow windows: a house of one tile. A house
        // two tiles wide, its door on the corner. One roof half thatch, half shingle: two roofs, one house.
        Build(3, 21, st, sl, "c");
        Fit(3, 21, 0, Houses.Door); Fit(3, 21, 1, Houses.WinS); Fit(3, 21, 2, Houses.WinS);
        Build(5, 21, pl, sh, "aa", "aa");
        Fit(5, 22, 0, Houses.Door); Fit(6, 22, 0, Houses.WinS);
        Build(8, 21, wa, th, "bb", "bb");
        Build(10, 21, wa, sh, "bb", "bb");
        Fit(9, 22, 0, Houses.Door); Window(9, 22, 1);
        o.Touch();
        player.WarpTo(new Vector2(13 * 16, 14 * 16));
    }

    private static void Recruit(Villager v, Point hut, Stack item, bool give)
    {
        v.Join(hut);
        var p = new Player(Vector2.Zero, null, null) { Held = item };
        v.OptionsFor(p).First(o => o.Label.StartsWith(give ? "GIVE" : "ASSIGN")).Do();
    }
}
