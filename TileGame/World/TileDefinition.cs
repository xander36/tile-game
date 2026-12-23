using Microsoft.Xna.Framework;

namespace TileGame.World;

// Variants: alternative source cells picked per map cell by a position hash (rock tops), or null.
public readonly record struct TileDefinition(Rectangle SourceRect, bool IsSolid, Rectangle[] Variants = null);
