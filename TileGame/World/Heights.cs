using System;
using System.Linq;
using TileGame.Entities;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace TileGame.World;

// Height in the world. Anything standing up from the ground has a height in storeys, and a storey is
// one tile tall on screen: the world is seen from the front and above, so something h storeys high
// draws h rows further up than its foot. Everything drawn from height follows the same few rules,
// whatever it is (a wall, a house, a cliff):
//   shadow  it casts a shadow down and to the right onto the open ground at its foot (light from the
//           top left, as the art is drawn), ShadowPerStorey px for each storey, with the slanted
//           leading edge of a real one. Shadows from neighbours merge rather than stack.
//   faces   storey k of a tile's front face shows where the tile in front of it stands lower than k;
//           its top shows, h rows up, unless the tile in front is taller. Columns (World/Houses.cs)
//           and rock (TileMap.RockHeight) are both drawn this way, and both draw over whoever walks
//           behind them, turning see-through.
//   ground  the top of anything h storeys high is ground too, h storeys up: the player walks along
//           the top of a bare wall or a rock terrace. Off an edge you drop to whatever is lower (any
//           height, no harm done); up is only by Stairs, a flight laid at the foot of a face that
//           climbs north onto its top, however high. Roofs aren't walked on. Villagers, animals and
//           anyone pulling a cart keep to the ground.
//   inside  a house is a room you walk into through its door, from the front. Inside, its roof and
//           the walls nearest you come away (the walls are cut down to their tops at floor level,
//           with a gap where the door is) and the back wall stands its full height.
public static class Heights
{
    public const int MaxStoreys = 3;
    public const int ShadowPerStorey = 5;
    private const float ShadowAlpha = 0.3f;

    // The height you'd stand at on a tile: 0 for the ground, the top of a bare column or rock, or null
    // where nobody stands (a roof). Whether the ground there is clear is the ground's own rule.
    public static int? Surface(TileMap map, WorldObjectMap objects, int x, int y)
    {
        if (Houses.PieceAt(objects, x, y) != null) return Houses.IsBare(objects, x, y) ? Houses.Height(objects, x, y) : null;
        if (x < 0 || y < 0 || x >= map.Width || y >= map.Height) return null;
        if (map.IsRock(x, y)) return map.RockHeight(x, y);
        return 0;
    }

    public static bool IsStairs(WorldObjectMap objects, int x, int y) =>
        objects != null && objects.GetAll(x, y).Any(o => o.Type == WorldObjectType.Stairs);

    // Where a flight of stairs on (x, y) climbs to: the top of what stands north of it (0 = nowhere).
    public static int StairsTop(TileMap map, WorldObjectMap objects, int x, int y) =>
        Math.Max(0, Surface(map, objects, x, y - 1) ?? 0);

    // Inside a house: the house whose tiles the player stands among on the ground.
    public static Houses.House Inside(WorldObjectMap objects, Point at, float lift) =>
        objects == null || lift > 0 ? null : Houses.At(objects, at.X, at.Y);

    // A step from one tile to the next for someone standing at `level` (Entities/Entity.StepRule).
    public static (Entity.StepKind Kind, int Level, float Lift) Step(TileMap map, WorldObjectMap objects, Point from, int level, Point to)
    {
        var block = (Entity.StepKind.Block, level, (float)level);
        var ground = (Entity.StepKind.Ground, 0, 0f);
        int dy = to.Y - from.Y;
        // In and out of a house: through the door, from the front; about inside as you like.
        var inHouse = level == 0 && !IsStairs(objects, from.X, from.Y) ? Houses.At(objects, from.X, from.Y) : null;
        var toHouse = Houses.At(objects, to.X, to.Y);
        if (inHouse != null)
            return toHouse == inHouse ? (Entity.StepKind.Pass, 0, 0f)
                : dy == 1 && Houses.IsDoor(objects, from.X, from.Y) ? ground : block;
        if (toHouse != null)
            return level == 0 && dy == -1 && Houses.IsDoor(objects, to.X, to.Y) && !IsStairs(objects, from.X, from.Y)
                ? (Entity.StepKind.Pass, 0, 0f) : block;
        // Stairs: on from the foot (south) or the top (north), off the same ways; the sides are walled.
        if (IsStairs(objects, from.X, from.Y))
        {
            int top = StairsTop(map, objects, from.X, from.Y);
            if (dy == 1) return ground;
            return dy == -1 && top > 0 && Surface(map, objects, to.X, to.Y) == top ? (Entity.StepKind.Pass, top, top) : block;
        }
        if (IsStairs(objects, to.X, to.Y))
        {
            int top = StairsTop(map, objects, to.X, to.Y);
            if (top == 0) return level == 0 ? ground : block;   // a flight going nowhere is in the way
            return (dy == -1 && level == 0) || (dy == 1 && level == top) ? (Entity.StepKind.Pass, 0, top / 2f) : block;
        }
        // Up on top of things: along at the same height, or down off the edge to anything lower.
        var s = Surface(map, objects, to.X, to.Y);
        if (s == null || s > level) return block;
        if (s == 0) return ground;
        return (Entity.StepKind.Pass, s.Value, s.Value);
    }

    private static int Reach(int storeys) => Math.Min(TileMap.TileSize - 1, storeys * ShadowPerStorey);

    // height(x, y): storeys standing on the tile (0 for none). open(x, y): open ground that takes a shadow.
    public static void DrawShadows(SpriteBatch sb, Texture2D pixel, Func<int, int, int> height, Func<int, int, bool> open,
        int x0, int y0, int x1, int y1)
    {
        const int T = TileMap.TileSize;
        var color = Color.Black * ShadowAlpha;
        Span<bool> row = stackalloc bool[T];
        for (int y = y0; y < y1; y++)
            for (int x = x0; x < x1; x++)
            {
                // Only the tiles to the left, above and above-left reach this one (a shadow is under a tile long).
                int w = Reach(height(x - 1, y)), n = Reach(height(x, y - 1)), nw = Reach(height(x - 1, y - 1));
                if ((w | n | nw) == 0 || height(x, y) > 0 || !open(x, y)) continue;
                for (int r = 0; r < T && (r < Math.Max(n, nw) || w > 0); r++)
                {
                    // The tile to the left swept down-right: rows reach in r px; the one above: from x = r
                    // on, for its reach; the one above-left: its reach's corner.
                    for (int i = 0; i < T; i++)
                        row[i] = i < Math.Min(w, r) || (r < n && i >= r) || (r < nw && i < nw);
                    for (int i = 0; i < T;)
                    {
                        if (!row[i]) { i++; continue; }
                        int j = i;
                        while (j < T && row[j]) j++;
                        sb.Draw(pixel, new Rectangle(x * T + i, y * T + r, j - i, 1), color);
                        i = j;
                    }
                }
            }
    }
}
