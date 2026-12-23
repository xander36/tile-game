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
}
