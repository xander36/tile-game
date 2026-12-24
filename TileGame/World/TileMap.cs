using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace TileGame.World;

public class TileMap
{
    public const int TileSize = 16;

    private readonly char[,] _layer0;
    private readonly char[,] _layer1;
    private readonly IReadOnlyDictionary<char, TileDefinition> _defs;

    public int Width { get; }
    public int Height { get; }

    // Ground materials drawn with quarter tiles, between layer 0 (grass) and layer 1 (walls).
    public QuarterTerrain Terrain { get; }

    public TileMap(char[,] layer0, char[,] layer1, IReadOnlyDictionary<char, TileDefinition> defs, QuarterTerrain terrain = null)
    {
        _layer0 = layer0;
        _layer1 = layer1;
        _defs = defs;
        Height = layer0.GetLength(0);
        Width = layer0.GetLength(1);
        Terrain = terrain ?? new QuarterTerrain(Width, Height);
    }

    // A cliff face: rock seen from the front, with open ground below it (where stone is quarried).
    public bool IsCliffFace(int tileX, int tileY) =>
        tileX >= 0 && tileY >= 0 && tileX < Width && tileY < Height && _layer1[tileY, tileX] == 'M';

    // Walls (layer 1) are where terrain can't be painted.
    public bool IsWall(int tileX, int tileY) =>
        tileX < 0 || tileY < 0 || tileX >= Width || tileY >= Height ||
        (_defs.TryGetValue(_layer1[tileY, tileX], out var d1) && d1.IsSolid) ||
        (_defs.TryGetValue(_layer0[tileY, tileX], out var d0) && d0.IsSolid);

    public bool IsSolid(int tileX, int tileY)
    {
        if (tileX < 0 || tileY < 0 || tileX >= Width || tileY >= Height)
            return true;

        return (_defs.TryGetValue(_layer1[tileY, tileX], out var d1) && d1.IsSolid) ||
               (_defs.TryGetValue(_layer0[tileY, tileX], out var d0) && d0.IsSolid) ||
               Terrain.IsSolid(tileX, tileY);
    }

    public void Draw(SpriteBatch sb, Texture2D sheet, Vector2 cameraPos, int viewPixelW, int viewPixelH,
        Texture2D[] terrainSheets = null, double timeSeconds = 0, Texture2D pixel = null)
    {
        int startX = Math.Max(0, (int)(cameraPos.X / TileSize) - 1);
        int startY = Math.Max(0, (int)(cameraPos.Y / TileSize) - 1);
        int endX = Math.Min(Width,  startX + viewPixelW / TileSize + 3);
        int endY = Math.Min(Height, startY + viewPixelH / TileSize + 3);

        DrawLayer(_layer0, sb, sheet, startX, startY, endX, endY);
        if (terrainSheets != null) Terrain.Draw(sb, terrainSheets, cameraPos, viewPixelW, viewPixelH, timeSeconds);
        if (pixel != null) DrawCastShadows(sb, pixel, startX, startY, endX, endY);
        DrawLayer(_layer1, sb, sheet, startX, startY, endX, endY);
        if (pixel != null) DrawRockRims(sb, pixel, startX, startY, endX, endY);
    }

    // Natural rock gets a dark rim where it meets open ground at its sides and top, so a mass of
    // rock reads as standing up out of the grass and not as paving (its foot already has a face).
    private bool IsRock(int x, int y) => x < 0 || y < 0 || x >= Width || y >= Height || _layer1[y, x] is 'm' or 'M';

    private void DrawRockRims(SpriteBatch sb, Texture2D pixel, int x0, int y0, int x1, int y1)
    {
        var rim = Color.Black * 0.45f;
        for (int y = y0; y < y1; y++)
            for (int x = x0; x < x1; x++)
            {
                if (!IsRock(x, y) || x < 0) continue;
                int px = x * TileSize, py = y * TileSize;
                if (!IsRock(x - 1, y)) sb.Draw(pixel, new Rectangle(px, py, 1, TileSize), rim);
                if (!IsRock(x + 1, y)) sb.Draw(pixel, new Rectangle(px + TileSize - 1, py, 1, TileSize), rim);
                if (!IsRock(x, y - 1)) sb.Draw(pixel, new Rectangle(px, py, TileSize, 1), rim);
            }
    }

    // A rock face casts a shadow on the ground at its foot: the top of the tile below is darkened,
    // most at the face and fading out (the ARC cast-shadow convention).
    private void DrawCastShadows(SpriteBatch sb, Texture2D pixel, int x0, int y0, int x1, int y1)
    {
        for (int y = Math.Max(1, y0); y < y1; y++)
            for (int x = x0; x < x1; x++)
            {
                if (_layer1[y - 1, x] != 'M' || IsWall(x, y)) continue;
                for (int r = 0; r < 5; r++)
                    sb.Draw(pixel, new Rectangle(x * TileSize, y * TileSize + r, TileSize, 1), Color.Black * (0.34f - r * 0.06f));
            }
    }

    private void DrawLayer(char[,] layer, SpriteBatch sb, Texture2D sheet, int x0, int y0, int x1, int y1)
    {
        for (int y = y0; y < y1; y++)
        {
            for (int x = x0; x < x1; x++)
            {
                if (!_defs.TryGetValue(layer[y, x], out var def)) continue;
                var src = def.SourceRect;
                if (def.Variants is { Length: > 0 } v)
                {
                    uint h = (uint)(x * 73856093 ^ y * 19349663);
                    src = v[(h ^ (h >> 13)) % (uint)v.Length];
                }
                sb.Draw(sheet, new Vector2(x * TileSize, y * TileSize), src, Color.White);
            }
        }
    }
}
