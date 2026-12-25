using System;
using Microsoft.Xna.Framework;

namespace TileGame.Core;

public class Camera
{
    public Vector2 Position { get; set; }

    // worldSize (pixels), when given, keeps the view inside the map: it stops at the edges, and a
    // map smaller than the view on an axis is centred on that axis instead.
    public void Follow(Vector2 target, Vector2 worldViewSize, float dt, Vector2? worldSize = null)
    {
        var ideal = target - worldViewSize / 2f;
        if (worldSize is { } ws)
            ideal = new Vector2(ClampAxis(ideal.X, worldViewSize.X, ws.X), ClampAxis(ideal.Y, worldViewSize.Y, ws.Y));
        Position += (ideal - Position) * Math.Min(1f, 8f * dt);
    }

    private static float ClampAxis(float p, float view, float world) =>
        world <= view ? (world - view) / 2f : Math.Clamp(p, 0f, world - view);

    // Drawn at whole screen pixels: the camera eases by fractions of a pixel, and a tile edge that
    // falls between pixels can pick up a sliver of its neighbour in the sheet (grey and red lines
    // along tile rows, seen in the browser build).
    public Matrix GetTransform(float scale) =>
        Matrix.CreateTranslation(-MathF.Round(Position.X * scale) / scale, -MathF.Round(Position.Y * scale) / scale, 0f) *
        Matrix.CreateScale(scale, scale, 1f);
}
