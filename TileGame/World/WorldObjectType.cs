namespace TileGame.World;

// Every kind of thing in the world. Properties and interactions live in Content/data/game.json,
// keyed by the snake_case form of these names (BoardStack = "board_stack").
public enum WorldObjectType
{
    // Tier 0
    Stick, Flint, CrudeAxe, Tree, Stump, Log, BoardStack, Table, Boulder,
    // Tier 1-2 tools
    StoneAxe, BronzeAxe, StoneHammer, Sickle, Hoe,
    // resource nodes
    CopperVein, TinVein, SpentVein,
    // small materials
    Stone, Clay, CopperOre, TinOre, Fiber, Seeds, Rope, CopperIngot, TinIngot, BronzeIngot, ClayJug, WaterJug, Wheat,
    // stations, holders, machines
    Kiln, Forge, Sawmill, Cart, StorageShed, WaterWheel, Minecart,
    // floor layer
    TallGrass, Stubble, Reeds, ReedsCut, Soil, Sprout, Crop, CropRipe, Rail, Belt, WildGrain, GrainStubble,
    // animals and what they give
    Beast, PackBeast, Rockfall, Thicket, Hide, RawMeat, RoastMeat,
    // tier 2 crafts
    Leather, Cloth, Waterskin, WaterskinFull, HutKit, Hut, Tannery, Loom, Water,
    // tier 3-4 metals and machines
    CoalSeam, IronVein, Coal, IronOre, IronIngot, SteelIngot, SteelAxe, BronzePick,
    Pipe, Shaft, SteamEngine, BlastFurnace,
    // kits: big structures folded into one carryable tile
    ShedKit, WheelKit, SawmillKit, TanneryKit, EngineKit, FurnaceKit,
    // late tools (appended: the order above is never changed)
    SteelPick,
    // houses built a tile at a time (World/Houses.cs): the workbench, what it makes, what's laid
    Workbench, Wattle, Thatch, PlankWalling, Shingles, StoneBlocks, Slates, Door, Window,
    WattleWall, ThatchRoof, PlankWall, ShingleRoof, StoneWall, SlateRoof,
    Bricks, BrickWall,           // fired in the kiln from clay
    Stairs,                      // a flight up a storey, laid at the foot of a face (World/Heights.cs)
}
