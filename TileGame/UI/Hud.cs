using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using TileGame.Entities;
using TileGame.World;

namespace TileGame.UI;

// Everything the HUD needs for one frame, gathered by Game1.
public sealed class HudFrame
{
    public Player Player;
    public WorldObjectMap Objects;
    public TileMap Map;
    public IReadOnlyDictionary<WorldObjectType, Texture2D> Sprites;
    public int ScreenW, ScreenH;
    public Vector2 HeadAnchor;            // screen point just above the player's head (and load)
    public Vector2 FeetAnchor;            // screen point just below the player's feet
    public Goals.Goal Goal;
    public int GoalIndex, GoalCount;
    public string Toast;                  // a short banner (goal done), or null
    public float ToastAlpha;
    public string Caption;                // scripted demo caption, or null
    public List<(Vector2 Anchor, string Text)> Tags = new();
    public List<(Vector2 At, string Text, float Alpha)> Floats = new();
    public string DevLine;                // F1 developer info, or null
    public string Hint;                   // why nothing can be done here, when nothing can
    public bool Dead;
    public float DeathAlpha;
}

// Screen-space UI. Each element has a fixed home so nothing collides:
//   top left     hearts, then the current goal
//   top centre   toast banner; scripted captions just below it (goals hide while a caption shows)
//   bottom left  the hand slot (the game's only slot)
//   bottom right the panel for whatever station or holder you face
//   over head    the prompt: [E] action, [Q] next choice (moves below the feet if it would hit a panel);
//                with two things side by side, [E] picks up the right one and [Q] the left
// Rects records every box drawn this frame, so the graphics check can prove none overlap.
public class Hud
{
    private const int Margin = 10;
    private const int S = 2;                      // text scale: 3x5 glyphs drawn 6x10
    private const int LineH = 5 * S + 6;

    private static readonly Color PanelBg = new(16, 20, 14, 215);
    private static readonly Color PanelEdge = new(96, 88, 64);
    private static readonly Color TextCol = new(228, 222, 200);
    private static readonly Color Dim = new(150, 148, 128);
    private static readonly Color Good = new(150, 206, 116);
    private static readonly Color Warm = new(236, 196, 104);
    private static readonly Color KeyFace = new(236, 228, 196);
    private static readonly Color KeyInk = new(30, 28, 22);

    private readonly Texture2D _pixel;
    private readonly Texture2D _heartFull;
    private readonly Texture2D _heartEmpty;
    private readonly PixelFont _font;

    public List<(string Name, Rectangle Rect)> Rects { get; } = new();

    public Hud(GraphicsDevice gd, Texture2D heartFull, Texture2D heartEmpty, Texture2D font)
    {
        _pixel = new Texture2D(gd, 1, 1);
        _pixel.SetData(new[] { Color.White });
        _heartFull = heartFull;
        _heartEmpty = heartEmpty;
        _font = new PixelFont(font);
    }

    public Texture2D Pixel => _pixel;

    // ------------------------------------------------------------------ frame

    public void Draw(SpriteBatch sb, HudFrame f)
    {
        Rects.Clear();
        DrawHearts(sb, f);
        if (f.Caption == null) DrawGoal(sb, f);
        DrawHand(sb, f);
        DrawPanel(sb, f);
        if (f.Toast != null) DrawToast(sb, f);
        if (f.Caption != null) DrawCaption(sb, f.Caption, f.ScreenW);
        if (f.DevLine != null) DrawDev(sb, f);
        DrawPrompt(sb, f);
        DrawTags(sb, f);
        DrawFloats(sb, f);
        if (f.Dead) sb.Draw(_pixel, new Rectangle(0, 0, f.ScreenW, f.ScreenH), new Color(180, 0, 0, (int)(f.DeathAlpha * 200)));
    }

    // ------------------------------------------------------------------ pieces

    private void DrawHearts(SpriteBatch sb, HudFrame f)
    {
        var p = f.Player;
        for (int i = 0; i < p.MaxHealth; i++)
            sb.Draw(i < p.Health ? _heartFull : _heartEmpty, new Rectangle(Margin + i * 18, Margin, 14, 14), Color.White);
        Rects.Add(("hearts", new Rectangle(Margin, Margin, p.MaxHealth * 18 - 4, 14)));
    }

    private void DrawGoal(SpriteBatch sb, HudFrame f)
    {
        if (f.Goal == null) return;
        string head = $"{f.Goal.Tier}  {f.GoalIndex + 1}/{f.GoalCount}";
        int w = Math.Max(_font.MeasureWidth(f.Goal.Title, S), _font.MeasureWidth(f.Goal.Hint, S)) + 16;
        w = Math.Max(w, _font.MeasureWidth(head, S) + 16);
        var r = new Rectangle(Margin, Margin + 22, w, LineH * 3 + 6);
        Box(sb, r, "goal");
        _font.DrawString(sb, head, new Vector2(r.X + 8, r.Y + 6), Warm, S);
        _font.DrawString(sb, f.Goal.Title, new Vector2(r.X + 8, r.Y + 6 + LineH), TextCol, S);
        _font.DrawString(sb, f.Goal.Hint, new Vector2(r.X + 8, r.Y + 6 + 2 * LineH), Dim, S);
    }

    // The one slot: what's in hand, drawn big, with its name and a stack's count.
    private void DrawHand(SpriteBatch sb, HudFrame f)
    {
        var p = f.Player;
        var slot = new Rectangle(Margin, f.ScreenH - Margin - 56, 56, 56);
        Box(sb, slot, "hand");
        sb.Draw(_pixel, new Rectangle(slot.X + 4, slot.Y + 4, slot.Width - 8, slot.Height - 8), new Color(34, 40, 28, 220));
        string name, sub = null;
        if (p.Hitched is { } cart)
        {
            Icon(sb, f, cart.Type, slot.Center, 44);
            name = (cart.Info.Light ? "LEADING " : "PULLING ") + GameData.Display(cart.Type);
            sub = cart.Contents.Count == 0 ? "EMPTY" : string.Join(" ", cart.Contents.Select(c => $"{GameData.Display(c.Type)} {c.Count}"));
        }
        else if (p.Held is { } h)
        {
            Icon(sb, f, h.Type, slot.Center, 44);
            name = GameData.Display(h.Type);
            if (h.Count > 1 || GameData.Info(h.Type).Gives != null)
            {
                sub = GameData.Info(h.Type).Gives != null ? $"{h.Count} USE{(h.Count == 1 ? "" : "S")} LEFT" : $"STACK OF {h.Count}";
                string c = h.Count.ToString();
                _font.DrawString(sb, c, new Vector2(slot.Right - 6 - _font.MeasureWidth(c, S), slot.Bottom - 6 - 5 * S), KeyFace, S);
            }
            if (GameData.Info(h.Type).Builds is { } b)
            {
                var bi = GameData.Info(b);
                sub = $"BUILDS A {bi.W}x{bi.H} {GameData.Display(b)}";
            }
        }
        else
        {
            name = "EMPTY HANDS";
            sub = "ONE THING AT A TIME";
        }
        int tw = Math.Max(_font.MeasureWidth(name, S), sub == null ? 0 : _font.MeasureWidth(sub, S)) + 16;
        int th = sub == null ? LineH + 8 : 2 * LineH + 8;
        var label = new Rectangle(slot.Right + 4, slot.Bottom - th, tw, th);
        Box(sb, label, "hand label");
        _font.DrawString(sb, name, new Vector2(label.X + 8, label.Y + 6), p.Held == null && p.Hitched == null ? Dim : TextCol, S);
        if (sub != null) _font.DrawString(sb, sub, new Vector2(label.X + 8, label.Y + 6 + LineH), Dim, S);
    }

    // Facing a station or holder: what it's set to make, what it still needs, what it holds.
    private void DrawPanel(SpriteBatch sb, HudFrame f)
    {
        if (f.Objects == null) return;
        var (tx, ty) = f.Player.FacedTile;
        var target = f.Objects.GetAll(tx, ty).FirstOrDefault(o => Interactions.CurrentRecipe(o) != null || o.Info.Holder > 0);
        if (target == null) return;
        var (ax, ay) = f.Objects.AnchorOf(target) ?? (tx, ty);

        var rows = new List<(WorldObjectType? Icon, string Text, Color Col)>();
        string title = GameData.Display(target.Type);
        string corner;
        if (Interactions.CurrentRecipe(target) is { } rec)
        {
            var list = GameData.Stations[target.Info.Station];
            corner = $"PLAN {target.RecipeIndex % list.Count + 1}/{list.Count}";
            rows.Add((rec.Out, "MAKES " + rec.Name + (rec.Count > 1 ? $" X{rec.Count}" : ""), Warm));
            int batches = rec.Powered > 0 ? rec.Queue : 1;
            foreach (var i in rec.In)
            {
                int need = i.Count * batches;
                int have = Math.Min(target.CountOf(i.Type), need);
                rows.Add((i.Type, $"{GameData.Display(i.Type)}  {have}/{need}", have >= i.Count ? Good : TextCol));
            }
            if (rec.Strike != null) rows.Add((null, $"THEN STRIKE WITH A {rec.Strike.ToUpperInvariant()}", Dim));
            if (rec.Powered > 0) rows.Add((null, Interactions.Powered(f.Objects, ax, ay, target.Type) ? "POWERED: WORKS BY ITSELF" : "NEEDS POWER: A WHEEL OR SHAFT BESIDE IT", Dim));
            if (target.Contents.Count == 0 && list.Count > 1) rows.Add((null, "EMPTY HANDS: CHANGE PLAN", Dim));
        }
        else
        {
            corner = $"{target.Contents.Count}/{target.Info.Holder} BAYS";
            if (target.Info.Fuel is { } fuel)
            {
                corner = target.On ? "RUNNING" : "STOPPED";
                int have = target.CountOf(fuel);
                rows.Add((fuel, $"{GameData.Display(fuel)}  {have}/{target.Info.Bay}", have > 0 ? Good : TextCol));
                bool water = Networks.WaterBeside(f.Map, ax, ay, target.Type);
                rows.Add((WorldObjectType.Water, water ? "WATER: YES" : "NEEDS WATER BESIDE IT", water ? Good : TextCol));
                rows.Add((null, target.On ? "POWERS SHAFTS AND MACHINES BESIDE IT" : have == 0 ? "LOAD COAL TO START" : "WAITING FOR WATER", Dim));
            }
            else
            {
                if (target.Contents.Count == 0) rows.Add((null, "EMPTY", Dim));
                foreach (var c in target.Contents) rows.Add((c.Type, $"{GameData.Display(c.Type)}  {c.Count}", TextCol));
            }
        }

        int w = Math.Max(_font.MeasureWidth(title, S) + _font.MeasureWidth(corner, S) + 24,
            rows.Max(r => _font.MeasureWidth(r.Text, S) + (r.Icon != null ? 26 : 0)) + 16);
        int h = 8 + LineH + rows.Count * (LineH + 4) + 4;
        var box = new Rectangle(f.ScreenW - Margin - w, f.ScreenH - Margin - h, w, h);
        Box(sb, box, "panel");
        _font.DrawString(sb, title, new Vector2(box.X + 8, box.Y + 6), KeyFace, S);
        _font.DrawString(sb, corner, new Vector2(box.Right - 8 - _font.MeasureWidth(corner, S), box.Y + 6), Dim, S);
        int y = box.Y + 8 + LineH;
        foreach (var (icon, text, col) in rows)
        {
            int x = box.X + 8;
            if (icon is { } t) { Icon(sb, f, t, new Point(x + 9, y + 7), 18); x += 26; }
            _font.DrawString(sb, text, new Vector2(x, y + 2), col, S);
            y += LineH + 4;
        }
    }

    // [E] verb (with swing pips or a hold bar), and [Q] the next choice when there are several.
    private void DrawPrompt(SpriteBatch sb, HudFrame f)
    {
        var p = f.Player;
        var opt = p.Current;
        if (f.Dead) return;
        if (opt == null)
        {
            if (f.Hint == null) return;
            int hw = _font.MeasureWidth(f.Hint, S) + 12;
            var hr = new Rectangle((int)MathF.Round(f.HeadAnchor.X - hw / 2f), (int)f.HeadAnchor.Y - LineH - 8, hw, LineH + 6);
            hr.X = Math.Clamp(hr.X, 2, f.ScreenW - hw - 2);
            if (hr.Y < 2 || Rects.Any(q => q.Rect.Intersects(hr))) hr.Y = (int)f.FeetAnchor.Y + 4;
            sb.Draw(_pixel, hr, new Color(16, 20, 14, 150));
            _font.DrawString(sb, f.Hint, new Vector2(hr.X + 6, hr.Y + 4), Dim, S);
            Rects.Add(("hint", hr));
            return;
        }
        string verb = opt.Off ? $"{opt.Label}: {opt.Tag}" : opt.Label;
        int pipsW = opt.Need > 1 ? opt.Need * 6 + 4 : 0;
        var qDoes = p.QOption;                 // two side by side: Q picks up the left one outright
        string next = qDoes != null ? qDoes.Label : p.Options.Count > 1 ? "NEXT: " + p.Options[(p.Choice + 1) % p.Options.Count].Label : null;
        string count = qDoes != null ? "" : $"  {p.Choice + 1}/{p.Options.Count}";
        int line1 = 24 + _font.MeasureWidth(verb, S) + pipsW + (opt.Hold ? _font.MeasureWidth(" HOLD", S) + 6 : 0);
        int line2 = next == null ? 0 : 24 + _font.MeasureWidth(next + count, S);
        int w = Math.Max(line1, line2) + 8;
        int h = next == null ? LineH + 8 : 2 * LineH + 10;

        var r = new Rectangle((int)MathF.Round(f.HeadAnchor.X - w / 2f), (int)f.HeadAnchor.Y - h - 2, w, h);
        r.X = Math.Clamp(r.X, 2, f.ScreenW - w - 2);
        if (r.Y < 2 || Rects.Any(q => q.Rect.Intersects(r)))
        {
            r.Y = (int)f.FeetAnchor.Y + 4;                     // no room above: hang it below the feet
            if (Rects.Any(q => q.Rect.Intersects(r)))           // still crowded: beside the player
                r.X = Math.Clamp((int)f.HeadAnchor.X + 28, 2, f.ScreenW - w - 2);
        }
        Box(sb, r, "prompt");

        int y = r.Y + 5;
        Key(sb, "E", r.X + 5, y - 1, opt.Off);
        _font.DrawString(sb, verb, new Vector2(r.X + 24, y + 1), opt.Off ? Dim : TextCol, S);
        int x = r.X + 24 + _font.MeasureWidth(verb, S) + 6;
        if (opt.Need > 1)
            for (int i = 0; i < opt.Need; i++)
                sb.Draw(_pixel, new Rectangle(x + i * 6, y + 4, 4, 4), i < opt.Done ? Warm : new Color(80, 78, 64));
        if (opt.Hold)
        {
            _font.DrawString(sb, "HOLD", new Vector2(x, y + 1), Warm, S);
            sb.Draw(_pixel, new Rectangle(r.X + 3, r.Y + LineH + 4, (int)((w - 6) * p.HoldProgress), 2), Warm);
        }
        if (next != null)
        {
            y += LineH + 2;
            Key(sb, "Q", r.X + 5, y - 1);
            _font.DrawString(sb, next, new Vector2(r.X + 24, y + 1), qDoes != null ? TextCol : Dim, S);
            _font.DrawString(sb, count, new Vector2(r.X + 24 + _font.MeasureWidth(next, S), y + 1), new Color(110, 108, 92), S);
        }
    }

    // Villager name tags: placed so they never cover each other or a panel; dropped if no room.
    private void DrawTags(SpriteBatch sb, HudFrame f)
    {
        foreach (var (anchor, text) in f.Tags.OrderByDescending(t => t.Anchor.Y))
        {
            if (string.IsNullOrEmpty(text)) continue;
            int w = _font.MeasureWidth(text, S) + 8;
            var r = new Rectangle((int)MathF.Round(anchor.X - w / 2f), (int)anchor.Y - LineH - 2, w, LineH);
            bool placed = false;
            for (int tries = 0; tries < 4 && !placed; tries++)
            {
                if (r.X >= 0 && r.Right <= f.ScreenW && r.Y >= 0 && !Rects.Any(q => q.Rect.Intersects(r))) placed = true;
                else r.Y -= LineH + 2;
            }
            if (!placed) continue;
            sb.Draw(_pixel, r, new Color(14, 26, 14, 170));
            _font.DrawString(sb, text, new Vector2(r.X + 4, r.Y + 3), new Color(200, 224, 180), S);
            Rects.Add(("tag", r));
        }
    }

    private void DrawFloats(SpriteBatch sb, HudFrame f)
    {
        foreach (var (at, text, alpha) in f.Floats)
        {
            int w = _font.MeasureWidth(text, S);
            var pos = new Vector2(MathF.Round(at.X - w / 2f), MathF.Round(at.Y));
            _font.DrawString(sb, text, pos + new Vector2(1, 1), new Color(0, 0, 0) * (alpha * 0.7f), S);
            _font.DrawString(sb, text, pos, Warm * alpha, S);
        }
    }

    private void DrawToast(SpriteBatch sb, HudFrame f)
    {
        int w = _font.MeasureWidth(f.Toast, S) + 24;
        var r = new Rectangle((f.ScreenW - w) / 2, Margin, w, LineH + 8);
        sb.Draw(_pixel, r, new Color(44, 60, 28) * (0.9f * f.ToastAlpha));
        sb.Draw(_pixel, new Rectangle(r.X, r.Bottom - 2, r.Width, 2), Good * f.ToastAlpha);
        _font.DrawString(sb, f.Toast, new Vector2(r.X + 12, r.Y + 5), TextCol * f.ToastAlpha, S);
        Rects.Add(("toast", r));
    }

    // A caption centred near the top (scripted demo runs).
    public void DrawCaption(SpriteBatch sb, string text, int screenW)
    {
        const int scale = 3;
        int w = _font.MeasureWidth(text, scale);
        var r = new Rectangle((screenW - w) / 2 - 10, 36, w + 20, 5 * scale + 16);
        sb.Draw(_pixel, r, new Color(0, 0, 0, 170));
        _font.DrawString(sb, text, new Vector2(r.X + 10, r.Y + 8), Color.White, scale);
        Rects.Add(("caption", r));
    }

    private void DrawDev(SpriteBatch sb, HudFrame f)
    {
        int w = _font.MeasureWidth(f.DevLine, S) + 12;
        var r = new Rectangle(f.ScreenW - Margin - w, Margin, w, LineH + 4);
        sb.Draw(_pixel, r, new Color(0, 0, 0, 150));
        _font.DrawString(sb, f.DevLine, new Vector2(r.X + 6, r.Y + 4), Dim, S);
        Rects.Add(("dev", r));
    }

    // ------------------------------------------------------------------ helpers

    private void Box(SpriteBatch sb, Rectangle r, string name)
    {
        sb.Draw(_pixel, r, PanelBg);
        sb.Draw(_pixel, new Rectangle(r.X, r.Y, r.Width, 1), PanelEdge);
        sb.Draw(_pixel, new Rectangle(r.X, r.Bottom - 1, r.Width, 1), PanelEdge * 0.6f);
        sb.Draw(_pixel, new Rectangle(r.X, r.Y, 1, r.Height), PanelEdge * 0.8f);
        sb.Draw(_pixel, new Rectangle(r.Right - 1, r.Y, 1, r.Height), PanelEdge * 0.6f);
        Rects.Add((name, r));
    }

    private void Key(SpriteBatch sb, string k, int x, int y, bool off = false)
    {
        sb.Draw(_pixel, new Rectangle(x, y, 14, 13), off ? new Color(110, 106, 92) : KeyFace);
        sb.Draw(_pixel, new Rectangle(x, y + 12, 14, 2), new Color(150, 140, 110));
        _font.DrawString(sb, k, new Vector2(x + 4, y + 2), KeyInk, S);
    }

    // An item's icon, scaled by a whole number to fit `fit` pixels, centred on `c`.
    private static void Icon(SpriteBatch sb, HudFrame f, WorldObjectType t, Point c, int fit)
    {
        if (f.Sprites == null || !f.Sprites.TryGetValue(t, out var tex)) return;
        var info = GameData.Info(t);
        Rectangle src = info.Footprint == "full" ? new Rectangle(0, 0, tex.Width, Math.Min(tex.Height, 20))
            : info.Footprint == "pair" ? ItemSpriteLayout.VerticalPairGround : ItemSpriteLayout.IconFor(t);
        int scale = Math.Max(1, fit / Math.Max(src.Width, src.Height));
        var d = new Rectangle(c.X - src.Width * scale / 2, c.Y - src.Height * scale / 2, src.Width * scale, src.Height * scale);
        sb.Draw(tex, d, src, Color.White);
    }
}
