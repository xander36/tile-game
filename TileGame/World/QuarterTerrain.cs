using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace TileGame.World;

// A ground material drawn with quarter tiles (path, sand, stone paving, water). Listed in
// priority order: a later material sits on top of earlier ones where they meet.
public sealed record TerrainMaterial(string Name, char Code, bool IsSolid, int Frames, float FrameSeconds);

// Quarter-tile terrain: each 16x16 cell holding a material is drawn as four 8x8 corners, and each
// corner picks its piece from the two side neighbours toward it and the diagonal between them.
// So ANY painted shape draws correctly: one-cell-wide strips, diagonal touches, single cells.
//
// Sheet format (written by tools/quarter_art.py): 80 x 16*frames, five 16x16 state tiles per row:
//   0 Outer  isolated cell (convex corners)       1 HEdge  middle of a 1-tall horizontal strip
//   2 VEdge  middle of a 1-wide vertical strip     3 Inner  all 4 sides, no diagonals (notches)
//   4 Fill   fully surrounded
// Corner q (0 NW, 1 NE, 2 SW, 3 SE) of state s is the 8x8 at (s*16 + (q&1)*8, frame*16 + (q>>1)*8).
//
// Where materials meet, the lower one counts the higher one as its own (no edge against it) and
// is also drawn underneath the higher cell's corners that touch it, so a beach runs right up
// under the water's edge instead of leaving a strip of grass between them.
public class QuarterTerrain
{
    public static readonly TerrainMaterial[] Materials =
    {
        new("PATH",  'p', IsSolid: false, Frames: 1, FrameSeconds: 0f),
        new("SAND",  's', IsSolid: false, Frames: 1, FrameSeconds: 0f),
        new("STONE", 'c', IsSolid: false, Frames: 1, FrameSeconds: 0f),
        new("WATER", 'w', IsSolid: true,  Frames: 4, FrameSeconds: 0.25f),
    };

    private const int Outer = 0, HEdge = 1, VEdge = 2, Inner = 3, Fill = 4;

    // 0 = no material; otherwise index into Materials + 1 (which is also its priority).
    private readonly byte[] _cells;

    public int Width { get; }
    public int Height { get; }

    public QuarterTerrain(int width, int height)
    {
        Width = width;
        Height = height;
        _cells = new byte[width * height];
    }

    public static int MaterialForCode(char code)
    {
        for (int k = 0; k < Materials.Length; k++)
            if (Materials[k].Code == code) return k + 1;
        return 0;
    }

    public int Get(int x, int y) => x < 0 || y < 0 || x >= Width || y >= Height ? 0 : _cells[y * Width + x];

    public void Set(int x, int y, int material)
    {
        if (x < 0 || y < 0 || x >= Width || y >= Height) return;
        _cells[y * Width + x] = (byte)material;
    }

    public bool IsSolid(int x, int y)
    {
        int m = Get(x, y);
        return m > 0 && Materials[m - 1].IsSolid;
    }

    // Does (x, y) count as material m for m's edges? Outside the map always does (no edge drawn
    // against the map border); so does any higher-priority material.
    private bool Member(int m, int x, int y)
    {
        if (x < 0 || y < 0 || x >= Width || y >= Height) return true;
        int c = _cells[y * Width + x];
        return c == m || c > m;
    }

    private static int CornerState(bool h, bool v, bool d) =>
        h && v ? (d ? Fill : Inner) : h ? HEdge : v ? VEdge : Outer;

    public void Draw(SpriteBatch sb, Texture2D[] sheets, Vector2 cameraPos, int viewPixelW, int viewPixelH, double timeSeconds)
    {
        const int T = TileMap.TileSize, Q = T / 2;
        int startX = Math.Max(0, (int)(cameraPos.X / T) - 1);
        int startY = Math.Max(0, (int)(cameraPos.Y / T) - 1);
        int endX = Math.Min(Width,  startX + viewPixelW / T + 3);
        int endY = Math.Min(Height, startY + viewPixelH / T + 3);

        for (int y = startY; y < endY; y++)
        {
            for (int x = startX; x < endX; x++)
            {
                int c = _cells[y * Width + x];
                if (c == 0) continue;

                for (int q = 0; q < 4; q++)
                {
                    int dx = (q & 1) != 0 ? 1 : -1, dy = (q & 2) != 0 ? 1 : -1;
                    int ah = Get(x + dx, y), av = Get(x, y + dy), ad = Get(x + dx, y + dy);

                    // lower materials touching this corner first, then the cell's own material
                    for (int m = 1; m <= c; m++)
                    {
                        if (m != c && ah != m && av != m && ad != m) continue;

                        var sheet = sheets[m - 1];
                        var mat = Materials[m - 1];
                        int frame = mat.Frames > 1 ? (int)(timeSeconds / mat.FrameSeconds) % mat.Frames : 0;
                        int s = CornerState(Member(m, x + dx, y), Member(m, x, y + dy), Member(m, x + dx, y + dy));

                        var src = new Rectangle(s * T + (q & 1) * Q, frame * T + (q >> 1) * Q, Q, Q);
                        var dest = new Vector2(x * T + (q & 1) * Q, y * T + (q >> 1) * Q);
                        sb.Draw(sheet, dest, src, Color.White);
                    }
                }
            }
        }
    }
}
