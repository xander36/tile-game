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

    // NP_DEMO=houses: the village plus a street of houses built a tile at a time (World/Houses.cs)
    // in the open north-west, a workbench, and the player holding thatch to build another.
    public static void Street(SceneState scene, Player player)
    {
        var o = scene.Objects;
        for (int y = 1; y <= 8; y++)
            for (int x = 3; x <= 14; x++) { foreach (var w in o.GetAll(x, y).ToList()) o.Remove(x, y, w); o.SetFloor(x, y, null); }
        // rows top to bottom: R roof, W wall, D wall with a door, L/r a window's two halves
        void House(int x0, int y0, WorldObjectType roof, WorldObjectType wall, params string[] rows)
        {
            for (int j = 0; j < rows.Length; j++)
                for (int i = 0; i < rows[j].Length; i++)
                {
                    char c = rows[j][i];
                    if (c == '.') continue;
                    int x = x0 + i, y = y0 + j;
                    foreach (var w in o.GetAll(x, y).ToList()) o.Remove(x, y, w);
                    o.SetFloor(x, y, null);
                    o.TryPlace(x, y, new WorldObject(c == 'R' ? roof : wall)
                    {
                        Fit = c switch { 'D' => Houses.Door, 'L' => Houses.WinL, 'r' => Houses.WinR, _ => Houses.None },
                    });
                }
            // Footing under each column, all but the top rows of roof that lean back over the ground
            // (as many as the column's wall is tall).
            for (int i = 0; i < rows.Max(r => r.Length); i++)
            {
                var col = Enumerable.Range(0, rows.Length).Where(j => i < rows[j].Length && rows[j][i] != '.').ToList();
                int roofs = col.Count(j => rows[j][i] == 'R'), walls = col.Count - roofs, over = Math.Min(roofs, walls);
                foreach (int j in col.Skip(over)) o.SetFloor(x0 + i, y0 + j, new WorldObject(WorldObjectType.Footing));
            }
            o.Touch();
        }
        House(3, 4, WorldObjectType.ThatchRoof, WorldObjectType.WattleWall, "RRR", "RRR", "WDW");
        House(7, 1, WorldObjectType.ShingleRoof, WorldObjectType.PlankWall, "RRRRR", "RRRRR", "RRRRR", "WLrWW", "WLrDW");
        House(21, 1, WorldObjectType.SlateRoof, WorldObjectType.StoneWall, "RRRRRR..", "RRRRRR..", "RRRRRRRR", "WDLrWRRR", ".....WDW");
        o.TryPlace(13, 7, new WorldObject(WorldObjectType.Workbench));
        player.WarpTo(new Vector2(6 * 16, 8 * 16));
        player.Held = new Stack(WorldObjectType.Thatch, 8);
    }

    // NP_DEMO=build: the village, with the open north-west cleared into a building site and the makings
    // of a five-wide house laid out beside it: footing, wattle and thatch in stacks, a door and two
    // windows. tools/house_demo.txt builds it there a tile at a time: footing x 6..10, rows 4..6.
    public static void BuildSite(SceneState scene, Player player)
    {
        var o = scene.Objects;
        for (int y = 1; y <= 9; y++)
            for (int x = 3; x <= 14; x++) { foreach (var w in o.GetAll(x, y).ToList()) o.Remove(x, y, w); o.SetFloor(x, y, null); }
        o.TryPlace(3, 2, new WorldObject(WorldObjectType.Thatch, 8));
        o.TryPlace(3, 4, new WorldObject(WorldObjectType.Thatch, 7));
        o.TryPlace(3, 6, new WorldObject(WorldObjectType.Wattle, 8));
        o.TryPlace(3, 8, new WorldObject(WorldObjectType.Wattle, 2));
        o.TryPlace(13, 3, new WorldObject(WorldObjectType.Footing, 7));
        o.TryPlace(13, 5, new WorldObject(WorldObjectType.Door));
        o.TryPlace(13, 7, new WorldObject(WorldObjectType.Window));
        o.TryPlace(13, 8, new WorldObject(WorldObjectType.Window));
        o.Touch();
        player.WarpTo(new Vector2(5 * 16, 7 * 16));
        player.Held = new Stack(WorldObjectType.Footing, 8);
    }

    private static void Recruit(Villager v, Point hut, Stack item, bool give)
    {
        v.Join(hut);
        var p = new Player(Vector2.Zero, null, null) { Held = item };
        v.OptionsFor(p).First(o => o.Label.StartsWith(give ? "GIVE" : "ASSIGN")).Do();
    }
}
