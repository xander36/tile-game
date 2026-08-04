using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace TileGame.UI;

// Ported from ARCRPG's Text_Image_Maker (sprite_sheet.py): a 3x5px-per-glyph bitmap font
// covering ASCII 0-127, recolored to white so it can be tinted via the draw color (see
// Content/font_3x5.png and the extraction script that built it). Glyphs are laid out in an
// 8-column grid, so ASCII code -> cell is just (code % 8, code / 8).
public class PixelFont
{
    private const int GlyphW = 3;
    private const int GlyphH = 5;
    private const int AdvanceX = GlyphW + 1;
    private const int LineHeight = GlyphH + 1;

    private readonly Texture2D _texture;

    public PixelFont(Texture2D texture) => _texture = texture;

    private static Rectangle GlyphRect(char c)
    {
        int code = c;
        if (code < 0 || code > 127) code = ' ';
        return new Rectangle((code % 8) * GlyphW, (code / 8) * GlyphH, GlyphW, GlyphH);
    }

    public int MeasureWidth(string text, int scale = 1) =>
        text.Length == 0 ? 0 : (text.Length * AdvanceX - 1) * scale;

    public void DrawString(SpriteBatch sb, string text, Vector2 topLeft, Color color, int scale = 1)
    {
        for (int i = 0; i < text.Length; i++)
        {
            var dest = new Rectangle(
                (int)topLeft.X + i * AdvanceX * scale, (int)topLeft.Y,
                GlyphW * scale, GlyphH * scale);
            sb.Draw(_texture, dest, GlyphRect(text[i]), color);
        }
    }
}
