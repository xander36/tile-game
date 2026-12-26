using System;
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
public static class Heights
{
    public const int MaxStoreys = 3;
    public const int ShadowPerStorey = 5;
    private const float ShadowAlpha = 0.3f;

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
