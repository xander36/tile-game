using Microsoft.Xna.Framework;

namespace TileGame.World;

// Shared region layout for a per-object sprite file (see Content/objects/). No sprite is ever
// scaled: an item with a SingleCell footprint has an 8x8 ground sprite, a VerticalPair footprint
// has an 8x16 sprite, drawn at native size. Full-tile objects (Tree, Log, BoardStack, Table)
// have no fixed rect at all -- their whole file IS the sprite, at whatever size it actually is
// (see Game1.DrawYSorted, which reads texture.Bounds directly instead of assuming 16x16).
// Held poses (for items with a directional carry) are stacked below the ground sprite with a
// 4px gap; every file that has them uses these exact same rects.
public static class ItemSpriteLayout
{
    public static readonly Rectangle SingleCellGround   = new(0, 0, 8, 8);
    // Laid things (rail, belts) keep their loose-stack icon in an extra 8px row under the frames.
    public static readonly Rectangle LaidIcon           = new(0, 64, 8, 8);

    // The 8x8 icon a small thing shows lying loose, in a holder, or in the hand.
    public static Rectangle IconFor(WorldObjectType t) => GameData.Info(t) switch
    {
        { Lays: true } => LaidIcon,
        { Footprint: "pair" } => new(0, 4, 8, 8),
        _ => SingleCellGround,
    };
    public static readonly Rectangle VerticalPairGround = new(0, 0, 8, 16);

    public static readonly Rectangle South = new(0, 20, 16, 32);
    public static readonly Rectangle North = new(0, 56, 16, 32);
    public static readonly Rectangle East  = new(0, 92, 32, 16);
}
