using System;
using System.Linq;
using Microsoft.Xna.Framework;
using TileGame.Entities;
using TileGame.World;

namespace TileGame.Dev;

// NP_DEMO=village: pre-builds a small tier-3 settlement in the overworld's open south half so the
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
        WorldObject Station(int x, int y, WorldObjectType t, string plan)
        {
            var w = Put(x, y, t);
            var list = GameData.Stations[w.Info.Station];
            w.RecipeIndex = Math.Max(0, list.FindIndex(r => r.Name == plan));
            return w;
        }

        // Keep the south lane (row 24) clear of felled timber: no trees right beside it.
        foreach (var (x, y) in new[] { (21, 23), (27, 22) }) Clear(x, y);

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

        // Stream: a water wheel powering a sawmill; a belt feeds it logs, another carries boards off.
        Put(31, 20, WorldObjectType.WaterWheel);
        Station(30, 20, WorldObjectType.Sawmill, "BOARDS");
        for (int x = 25; x <= 29; x++) { Clear(x, 20); o.SetFloor(x, 20, new WorldObject(WorldObjectType.Belt) { Dir = Direction.East }); }
        foreach (var x in new[] { 25, 26, 27, 28 }) o.TryPlace(x, 20, new WorldObject(WorldObjectType.Log));
        for (int y = 21; y <= 22; y++) { Clear(30, y); o.SetFloor(30, y, new WorldObject(WorldObjectType.Belt) { Dir = Direction.South }); }
        Put(28, 23, WorldObjectType.StorageShed).Add(WorldObjectType.Stone, 5);
        Put(26, 23, WorldObjectType.StorageShed);

        // A small farm by the path: plots at every stage.
        var stages = new[] { WorldObjectType.Soil, WorldObjectType.Sprout, WorldObjectType.Crop, WorldObjectType.CropRipe };
        for (int x = 17; x <= 20; x++)
            for (int y = 13; y <= 14; y++)
                Put(x, y, stages[(x - 17 + (y - 13) * 2) % 4]);
        Put(20, 13, WorldObjectType.CropRipe);

        // Villagers: a woodcutter by the trees, a board hauler by the shed, a wanderer to recruit.
        var wood = makeVillager(new Vector2(23 * 16, 20 * 16));
        Recruit(wood, new Stack(WorldObjectType.StoneAxe), give: true);
        var hauler = makeVillager(new Vector2(27 * 16, 22 * 16));
        Recruit(hauler, new Stack(WorldObjectType.BoardStack), give: false);
        var wanderer = makeVillager(new Vector2(22 * 16, 14 * 16));
        scene.Villagers.AddRange(new[] { wood, hauler, wanderer });

        // The player starts at the quarry end of the rail with a lump of copper ore.
        player.WarpTo(new Vector2(7 * 16, 23 * 16));
        player.Held = new Stack(WorldObjectType.CopperOre);
    }

    private static void Recruit(Villager v, Stack item, bool give)
    {
        var p = new Player(Vector2.Zero, null, null) { Held = new Stack(WorldObjectType.Wheat) };
        v.OptionsFor(p).First().Do();
        p.Held = item;
        v.OptionsFor(p).First(o => o.Label.StartsWith(give ? "GIVE" : "ASSIGN")).Do();
    }
}
