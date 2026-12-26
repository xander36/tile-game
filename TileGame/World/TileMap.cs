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
        _rockHeight = RockHeights();
    }

    // Natural rock stands up in storeys (World/Heights.cs), rising toward the middle of a mass: a
    // storey within two tiles of open ground, two a little further in, three in the heart of it, so
    // a big mass of rock is a terraced mountain. Off the map counts as tall rock, so no face shows
    // at the map's edge.
    private readonly int[,] _rockHeight;
    public int RockHeight(int x, int y) =>
        x < 0 || y < 0 || x >= Width || y >= Height ? Heights.MaxStoreys : _rockHeight[y, x];

    private int[,] RockHeights()
    {
        var d = new int[Height, Width];
        var q = new Queue<(int X, int Y)>();
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
                if (!IsRock(x, y)) q.Enqueue((x, y));
                else d[y, x] = int.MaxValue;
        while (q.Count > 0)                                     // distance to open ground, 8 ways
        {
            var (x, y) = q.Dequeue();
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int nx = x + dx, ny = y + dy;
                    if (nx < 0 || ny < 0 || nx >= Width || ny >= Height || d[ny, nx] <= d[y, x] + 1) continue;
                    d[ny, nx] = d[y, x] + 1;
                    q.Enqueue((nx, ny));
                }
        }
        var h = new int[Height, Width];
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
                h[y, x] = d[y, x] == 0 ? 0 : d[y, x] == int.MaxValue ? Heights.MaxStoreys
                    : Math.Min(Heights.MaxStoreys, 1 + (d[y, x] - 1) / 2);
        return h;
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
        DrawLayer(_layer1, sb, sheet, startX, startY, endX, endY);   // rock draws as columns (Game1.AddRock)
    }

    public bool IsRock(int x, int y) => x < 0 || y < 0 || x >= Width || y >= Height || _layer1[y, x] is 'm' or 'M';

    private void DrawLayer(char[,] layer, SpriteBatch sb, Texture2D sheet, int x0, int y0, int x1, int y1)
    {
        for (int y = y0; y < y1; y++)
        {
            for (int x = x0; x < x1; x++)
            {
                if (layer[y, x] is 'm' or 'M' || !_defs.TryGetValue(layer[y, x], out var def)) continue;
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
