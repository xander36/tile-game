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

    public void Draw(SpriteBatch sb, Player player, int screenW, int screenH, WorldObjectMap objects = null)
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
            var pos = new Vector2(screenW / 2f - width / 2f, screenH / 2f + 14);
            _font.DrawString(sb, label, pos, Color.White, TextScale);
        }
    }

    public void DrawDeathOverlay(SpriteBatch sb, float alpha, int screenW, int screenH)
    {
        var overlay = new Color(180, 0, 0, (int)(alpha * 200));
        sb.Draw(_pixel, new Rectangle(0, 0, screenW, screenH), overlay);
    }
}
