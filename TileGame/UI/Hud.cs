using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using TileGame.Entities;
using TileGame.World;

namespace TileGame.UI;

public class Hud
{
    private const int HeartSize = 14;
    private const int HeartGap  = 4;
    private const int Margin    = 10;
    private const int TextScale = 2;

    private readonly Texture2D _pixel;
    private readonly Texture2D _heartFull;
    private readonly Texture2D _heartEmpty;
    private readonly PixelFont _font;

    public Hud(GraphicsDevice gd, Texture2D heartFull, Texture2D heartEmpty, Texture2D font)
    {
        _pixel = new Texture2D(gd, 1, 1);
        _pixel.SetData(new[] { Color.White });
        _heartFull = heartFull;
        _heartEmpty = heartEmpty;
        _font = new PixelFont(font);
    }

    // labelAnchor: the screen point just above the player (and whatever it carries overhead);
    // the interaction label sits centred on top of it.
    public void Draw(SpriteBatch sb, Player player, int screenW, int screenH, WorldObjectMap objects, Vector2 labelAnchor)
    {
        for (int i = 0; i < player.MaxHealth; i++)
        {
            var rect = new Rectangle(
                Margin + i * (HeartSize + HeartGap),
                Margin,
                HeartSize, HeartSize);

            sb.Draw(i < player.Health ? _heartFull : _heartEmpty, rect, Color.White);
        }

        var label = player.PreviewInteraction(objects);
        if (label != null)
        {
            int width = _font.MeasureWidth(label, TextScale);
            var pos = new Vector2(MathF.Round(labelAnchor.X - width / 2f), MathF.Round(labelAnchor.Y - 5 * TextScale - 4));
            pos.X = Math.Clamp(pos.X, 2, screenW - width - 2);
            pos.Y = Math.Max(pos.Y, 2);
            sb.Draw(_pixel, new Rectangle((int)pos.X - 3, (int)pos.Y - 3, width + 6, 5 * TextScale + 6), new Color(0, 0, 0, 120));
            _font.DrawString(sb, label, pos, Color.White, TextScale);
        }
    }

    // One line of small text along the bottom edge (dev status: art style, paint material).
    public void DrawStatus(SpriteBatch sb, string text, int screenH)
    {
        var pos = new Vector2(Margin, screenH - Margin - 5 * TextScale);
        sb.Draw(_pixel, new Rectangle(0, (int)pos.Y - 4, _font.MeasureWidth(text, TextScale) + Margin * 2, 5 * TextScale + 8), new Color(0, 0, 0, 140));
        _font.DrawString(sb, text, pos, Color.White, TextScale);
    }

    // A caption centred near the top of the screen (used by scripted demo runs).
    public void DrawCaption(SpriteBatch sb, string text, int screenW)
    {
        const int scale = 3;
        int w = _font.MeasureWidth(text, scale);
        var pos = new Vector2((screenW - w) / 2, 34);
        sb.Draw(_pixel, new Rectangle((int)pos.X - 10, (int)pos.Y - 8, w + 20, 5 * scale + 16), new Color(0, 0, 0, 170));
        _font.DrawString(sb, text, pos, Color.White, scale);
    }

    public void DrawDeathOverlay(SpriteBatch sb, float alpha, int screenW, int screenH)
    {
        var overlay = new Color(180, 0, 0, (int)(alpha * 200));
        sb.Draw(_pixel, new Rectangle(0, 0, screenW, screenH), overlay);
    }
}
