using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace TileGame.Entities;

// A held tool turned by quarter turns for the swing frames, made from the carried tool upright
// (Entities/ToolCarry.cs), so it is the same tool swung as carried: no extra art. Only exact quarter turns,
// so every pixel moves and none is resampled -- the head stays exactly as drawn (an in-between
// angle smears a 2px shaft and a hand-drawn blade into a blob). Each cell is Cell x Cell with
// the grip (the hand) on the pixel corner at Pivot.
//
// The 45-degree poses are the sheared tool (ToolCarry.Diagonal, head rows rigid), turned the same
// way. octant: 0 points east, 1 down-right, 2 down, 3 down-left, 4 west, 5 up-left, 6 up, 7 up-right
// (screen space, clockwise).
public static class ToolSwing
{
    public const int Cell = 40;
    public static readonly Point Pivot = new(Cell / 2, Cell / 2);

    private static readonly Dictionary<(Texture2D, int), Texture2D> Cache = new();

    public static Texture2D Get(Texture2D sheet, int octant)
    {
        octant &= 7;
        if (Cache.TryGetValue((sheet, octant), out var t)) return t;
        // The carried tool upright (head up, blade right) or slanted (head up-right): the same
        // tool the hand carries. Turns: upright is octant 6, slanted octant 7.
        var carry = ToolCarry.Tool(sheet);
        bool diag = (octant & 1) == 1;
        var art = diag ? carry.Diagonal : carry.Upright;
        int turns = diag ? ((octant + 1) / 2) % 4 : (octant / 2 + 1) % 4;
        var r = art.Bounds;
        var src = new Color[r.Width * r.Height];
        art.GetData(src);
        // The grip: the corner between the shaft's two columns, under the hand's top row.
        int gx = diag ? carry.DiagGripX : carry.ShaftX + 1, gy = carry.GripY + 1;
        var data = new Color[Cell * Cell];
        for (int y = 0; y < r.Height; y++)
            for (int x = 0; x < r.Width; x++)
            {
                var c = src[y * r.Width + x];
                if (c.A == 0) continue;
                // The pixel's square around the grip turned clockwise. The blade, on the right
                // pointing up, leads the overhead swing and comes down into the target.
                int a = x - gx, b = y - gy;
                for (int k = 0; k < turns; k++) (a, b) = (-b - 1, a);
                int ox = Pivot.X + a, oy = Pivot.Y + b;
                if (ox >= 0 && oy >= 0 && ox < Cell && oy < Cell) data[oy * Cell + ox] = c;
            }
        t = new Texture2D(sheet.GraphicsDevice, Cell, Cell);
        t.SetData(data);
        Cache[(sheet, octant)] = t;
        return t;
    }
}
