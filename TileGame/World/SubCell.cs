using System;

namespace TileGame.World;

// A 16x16 movement-tile's four 8x8 quadrants. Entities still only ever move/collide on the
// 16x16 grid -- this is purely about how many small objects can share one movement-tile and
// where each one renders within it.
[Flags]
public enum SubCell { None = 0, TopLeft = 1, TopRight = 2, BottomLeft = 4, BottomRight = 8 }

public enum FootprintShape { SingleCell, VerticalPair, FullTile }
