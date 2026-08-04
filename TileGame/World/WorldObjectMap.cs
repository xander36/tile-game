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

    // Cells run left-to-right in world_objects.png in enum declaration order, one 16x16 icon
    // per type — edit that file directly to change the art; no code change needed.
    public static Rectangle SourceRectFor(WorldObjectType type) =>
        new((int)type * TileMap.TileSize, 0, TileMap.TileSize, TileMap.TileSize);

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
    // nothing tall enough to need occlusion sorting against the player/enemies.
    public void DrawGroundClutter(SpriteBatch sb, Texture2D sheet, Vector2 cameraPos, int viewPixelW, int viewPixelH)
    {
        foreach (var (x, y, obj) in VisibleObjects(cameraPos, viewPixelW, viewPixelH))
        {
            if (BlockingTypes.Contains(obj.Type)) continue;
            var rect = new Rectangle(x * TileMap.TileSize, y * TileMap.TileSize, TileMap.TileSize, TileMap.TileSize);
            sb.Draw(sheet, rect, SourceRectFor(obj.Type), Color.White);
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
