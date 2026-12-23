using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace TileGame.Entities;

// A held tool turned by quarter turns for the swing frames, made from the tool's own east-facing
// carry pose (the 32x16 rect at ItemSpriteLayout.East): no extra art. Only exact quarter turns,
// so every pixel moves and none is resampled -- the head stays exactly as drawn (an in-between
// angle smears a 2px shaft and a hand-drawn blade into a blob). Each cell is Cell x Cell with
// the grip (the hand) on the pixel corner at Pivot.
//
// quarter: 0 points east, 1 down, 2 west, 3 up (screen space, clockwise).
public static class ToolSwing
{
    public const int Cell = 40;
    public static readonly Point Pivot = new(Cell / 2, Cell / 2);

    private static readonly Dictionary<(Texture2D, int), Texture2D> Cache = new();

    public static Texture2D Get(Texture2D sheet, int quarter)
    {
        quarter &= 3;
        if (Cache.TryGetValue((sheet, quarter), out var t)) return t;
        var r = World.ItemSpriteLayout.East;
        var src = new Color[r.Width * r.Height];
        sheet.GetData(0, r, src, 0, src.Length);
        // The grip: the corner two pixels in from the butt of the shaft (its leftmost solid
        // pixel), on the line between the shaft's two rows.
        int bx = -1, by = 0;
        for (int x = 0; x < r.Width && bx < 0; x++)
            for (int y = 0; y < r.Height; y++)
                if (src[y * r.Width + x].A > 0) { bx = x; by = y; break; }
        int gx = bx + 2, gy = by + 1;
        var data = new Color[Cell * Cell];
        for (int y = 0; y < r.Height; y++)
            for (int x = 0; x < r.Width; x++)
            {
                var c = src[y * r.Width + x];
                if (c.A == 0) continue;
                // The pixel's square [a, a+1] x [b, b+1] around the grip, turned clockwise.
                int a = x - gx, b = y - gy;
                for (int k = 0; k < quarter; k++) (a, b) = (-b - 1, a);
                int ox = Pivot.X + a, oy = Pivot.Y + b;
                if (ox >= 0 && oy >= 0 && ox < Cell && oy < Cell) data[oy * Cell + ox] = c;
            }
        t = new Texture2D(sheet.GraphicsDevice, Cell, Cell);
        t.SetData(data);
        Cache[(sheet, quarter)] = t;
        return t;
    }
}
