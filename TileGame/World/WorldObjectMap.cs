using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace TileGame.World;

public class WorldObjectMap
{
    private static readonly HashSet<WorldObjectType> BlockingTypes = new()
    {
        WorldObjectType.Tree, WorldObjectType.Log, WorldObjectType.BoardStack, WorldObjectType.Table,
    };

    // Natural growth and built stations stay put — only their own verbs (chop, deposit, ...)
    // affect them. Everything else (raw materials, chopped yields) is fair game bare-handed.
    private static readonly HashSet<WorldObjectType> BareHandFixed = new()
    {
        WorldObjectType.Tree, WorldObjectType.Table,
    };

    // Small raw materials render below full tile size, jittered to a stable pseudo-random spot
    // within their tile so a field of sticks/flint doesn't look like a rigid grid — the tile
    // itself is still the entire hitbox/interaction target regardless of where the art sits.
    private static readonly HashSet<WorldObjectType> ScatteredTypes = new()
    {
        WorldObjectType.Stick, WorldObjectType.Flint,
    };
    private const int ScatteredSpriteSize = 10;

    // Deterministic per-tile jitter (same seed every frame) so the offset is stable, not jittery.
    private static Point ScatterOffset(int tileX, int tileY)
    {
        int seed = tileX * 73856093 ^ tileY * 19349663;
        var rng = new Random(seed);
        int max = TileMap.TileSize - ScatteredSpriteSize;
        return new Point(rng.Next(0, max + 1), rng.Next(0, max + 1));
    }

    public static bool CanPickUpBareHanded(WorldObjectType type) => !BareHandFixed.Contains(type);

    private readonly Dictionary<(int X, int Y), WorldObject> _objects = new();

    public WorldObject Get(int x, int y) =>
        _objects.TryGetValue((x, y), out var obj) ? obj : null;

    public void Set(int x, int y, WorldObject obj) => _objects[(x, y)] = obj;

    public void Remove(int x, int y) => _objects.Remove((x, y));

    public bool IsSolid(int x, int y) =>
        _objects.TryGetValue((x, y), out var obj) && BlockingTypes.Contains(obj.Type);

    private IEnumerable<(int X, int Y, WorldObject Obj)> VisibleObjects(Vector2 cameraPos, int viewPixelW, int viewPixelH)
    {
        int startX = Math.Max(0, (int)(cameraPos.X / TileMap.TileSize) - 1);
        int startY = Math.Max(0, (int)(cameraPos.Y / TileMap.TileSize) - 1);
        int endX = startX + viewPixelW / TileMap.TileSize + 3;
        int endY = startY + viewPixelH / TileMap.TileSize + 3;

        foreach (var ((x, y), obj) in _objects)
        {
            if (x < startX || x >= endX || y < startY || y >= endY) continue;
            yield return (x, y, obj);
        }
    }

    // Flat ground clutter (sticks, flint, a dropped axe) always renders beneath entities --
    // nothing tall enough to need occlusion sorting against the player/enemies. Each type is
    // its own standalone texture (see Content/objects/) rather than a shared sheet + source rect.
    public void DrawGroundClutter(SpriteBatch sb, IReadOnlyDictionary<WorldObjectType, Texture2D> sprites, Vector2 cameraPos, int viewPixelW, int viewPixelH)
    {
        foreach (var (x, y, obj) in VisibleObjects(cameraPos, viewPixelW, viewPixelH))
        {
            if (BlockingTypes.Contains(obj.Type)) continue;
            if (!sprites.TryGetValue(obj.Type, out var texture)) continue;

            Rectangle rect;
            if (ScatteredTypes.Contains(obj.Type))
            {
                var offset = ScatterOffset(x, y);
                rect = new Rectangle(
                    x * TileMap.TileSize + offset.X, y * TileMap.TileSize + offset.Y,
                    ScatteredSpriteSize, ScatteredSpriteSize);
            }
            else
            {
                rect = new Rectangle(x * TileMap.TileSize, y * TileMap.TileSize, TileMap.TileSize, TileMap.TileSize);
            }

            sb.Draw(texture, rect, ItemSpriteLayout.Ground, Color.White);
        }
    }

    // Tall/blocking objects (trees, logs, stacks, tables) need to be Y-sorted together with the
    // player and enemies so whichever is further south draws in front -- the caller merges this
    // with its entity list and sorts, rather than this class drawing them in isolation.
    public IEnumerable<(Vector2 Position, WorldObject Obj)> VisibleBlocking(Vector2 cameraPos, int viewPixelW, int viewPixelH)
    {
        foreach (var (x, y, obj) in VisibleObjects(cameraPos, viewPixelW, viewPixelH))
        {
            if (!BlockingTypes.Contains(obj.Type)) continue;
            yield return (new Vector2(x * TileMap.TileSize, y * TileMap.TileSize), obj);
        }
    }
}
