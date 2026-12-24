using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace TileGame.Entities;

// How a tool looks carried and swung, made at runtime from art that already exists, never
// rotated by resampling:
//   - on the back while walking: the upright art slung at 45 degrees by a row shear. Each shaft
//     row moves over one pixel, so the 2px shaft becomes a clean pixel staircase; the head rows
//     all move together, so the head stays exactly as drawn (a shear through the head would bend
//     an axe into a sword blade, and rotating it smears it);
//   - in the hands for a swing: its hand-drawn upright pose (ItemSpriteLayout.North) and the same
//     45-degree shear of it, which the swing turns by exact quarter turns (Entities/ToolSwing.cs).
public static class ToolCarry
{
    public sealed class Carry
    {
        public Texture2D Upright;                     // head up, blade right, lengthened for the swing
        public int ShaftX, GripY;                     // in Upright: left shaft column; the row in the fist
        public Texture2D Back;                        // slung at 45 degrees: head top-right, butt bottom-left
        public Texture2D Diagonal;                    // the swing length sheared to 45 degrees the same way
        public int DiagGripX;                         // in Diagonal: the grip corner's column (row is GripY + 1)
    }

    private static readonly Dictionary<Texture2D, Carry> Tools = new();

    // Shaft rows added for a swing (a long reach into the tile) and taken away on the back (slung
    // tight, not sticking out). Plain shaft rows are identical, so this changes no drawn pixel.
    public const int SwingLonger = 4, BackShorter = 4;

    public static Carry Tool(Texture2D sheet)
    {
        if (Tools.TryGetValue(sheet, out var c)) return c;
        var (up, w, h) = Trimmed(sheet, World.ItemSpriteLayout.North, mirror: true);
        int shaftX = Enumerable.Range(0, w).First(x => up[(h - 1) * w + x].A > 0);
        // The head: the rows above the first plain shaft row (exactly the butt row's pixels).
        bool Plain(int y) => Enumerable.Range(0, w).All(x => up[y * w + x] == ((x == shaftX || x == shaftX + 1) ? up[(h - 1) * w + x] : Color.Transparent));
        int head = 0;
        while (head < h && !Plain(head)) head++;
        if (head == h) head = 0;                      // all plain (a stick)

        // Rows of the tool with `delta` plain rows added (copies of the one above the grip) or
        // taken out (from above the grip up), never the head, the grip or the butt.
        List<int> Rows(int delta)
        {
            var rows = Enumerable.Range(0, h).ToList();
            int grip = h - 3;
            if (delta > 0 && grip - 1 >= head && Plain(grip - 1))
                rows.InsertRange(grip - 1, Enumerable.Repeat(grip - 1, delta));
            for (int y = grip - 1; delta < 0 && y > head; y--)
                if (Plain(y) && Plain(y - 1)) { rows.Remove(y); delta++; }
            return rows;
        }
        Texture2D Build(List<int> rows, bool sling)
        {
            int rh = rows.Count, headRows = rows.TakeWhile(y => y < head).Count();
            int Shift(int i) => sling ? rh - 1 - Math.Max(i, headRows) : 0;   // 45 degrees, head rows together
            int bw = w + Shift(0);
            var px = new Color[bw * rh];
            for (int i = 0; i < rh; i++)
                for (int x = 0; x < w; x++)
                    if (up[rows[i] * w + x].A > 0) px[i * bw + x + Shift(i)] = up[rows[i] * w + x];
            var tex = new Texture2D(sheet.GraphicsDevice, bw, rh);
            tex.SetData(px);
            return tex;
        }
        var swing = Build(Rows(SwingLonger), false);
        return Tools[sheet] = new Carry
        {
            Upright = swing, ShaftX = shaftX, GripY = swing.Height - 3,
            Back = Build(Rows(-BackShorter), true),
            // the grip row is 2 above the butt, so the shear moved it 2 right
            Diagonal = Build(Rows(SwingLonger), true), DiagGripX = shaftX + 1 + 2,
        };
    }

    public sealed class Hand
    {
        public int X, Y;                               // the hand's middle column and top row, in the frame
        public Texture2D Overlay;                      // just the hand's pixels, frame-sized
    }

    private static readonly Dictionary<(Texture2D, Rectangle, bool), Hand> Hands = new();

    // The hand on one side of a body frame (right = x >= 8 in the unmirrored frame): its skin
    // pixels low in the frame. Null if that hand is hidden in this frame.
    public static Hand FindHand(Texture2D body, Rectangle src, bool right)
    {
        if (Hands.TryGetValue((body, src, right), out var h)) return h;
        var px = new Color[src.Width * src.Height];
        body.GetData(0, src, px, 0, px.Length);
        var hand = new List<Point>();
        for (int y = 9; y <= 13 && y < src.Height; y++)
            for (int x = right ? src.Width / 2 : 0; x < (right ? src.Width : src.Width / 2); x++)
            {
                var c = px[y * src.Width + x];
                if (c.A > 0 && c.R > 140 && c.G > 95 && c.B > 60 && c.R - c.B > 35 && c.G > c.B) hand.Add(new Point(x, y));
            }
        if (hand.Count == 0) return Hands[(body, src, right)] = null;
        var overlay = new Color[px.Length];
        foreach (var p in hand) overlay[p.Y * src.Width + p.X] = px[p.Y * src.Width + p.X];
        var tex = new Texture2D(body.GraphicsDevice, src.Width, src.Height);
        tex.SetData(overlay);
        return Hands[(body, src, right)] = new Hand
        {
            X = (hand.Min(p => p.X) + hand.Max(p => p.X)) / 2, Y = hand.Min(p => p.Y), Overlay = tex,
        };
    }

    // The solid pixels of a rect (soft ground shadows, alpha under 200, dropped), cropped to them.
    private static (Color[] Px, int W, int H) Trimmed(Texture2D sheet, Rectangle r, bool mirror)
    {
        var px = new Color[r.Width * r.Height];
        sheet.GetData(0, r, px, 0, px.Length);
        for (int i = 0; i < px.Length; i++) if (px[i].A < 200) px[i] = Color.Transparent;
        int x0 = r.Width, x1 = -1, y0 = r.Height, y1 = -1;
        for (int y = 0; y < r.Height; y++)
            for (int x = 0; x < r.Width; x++)
                if (px[y * r.Width + x].A > 0) { x0 = Math.Min(x0, x); x1 = Math.Max(x1, x); y0 = Math.Min(y0, y); y1 = Math.Max(y1, y); }
        if (x1 < 0) return (new Color[1], 1, 1);
        int w = x1 - x0 + 1, h = y1 - y0 + 1;
        var o = new Color[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                o[y * w + (mirror ? w - 1 - x : x)] = px[(y0 + y) * r.Width + x0 + x];
        return (o, w, h);
    }
}
