using Microsoft.Xna.Framework;

namespace TileGame.World;

// Shared region layout for a per-object sprite file (see Content/objects/): the ground icon,
// then (for items that have them) held poses stacked vertically below it with a 4px gap.
// Every file that has held poses uses these exact same rects, so they're defined once here
// rather than re-specified per item.
public static class ItemSpriteLayout
{
    public static readonly Rectangle Ground = new(0, 0, 16, 16);
    public static readonly Rectangle South   = new(0, 20, 16, 32);
    public static readonly Rectangle North   = new(0, 56, 16, 32);
    public static readonly Rectangle East    = new(0, 92, 32, 16);
}
