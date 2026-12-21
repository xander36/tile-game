using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace TileGame.World;

public class WorldObjectMap
{
    private static readonly HashSet<WorldObjectType> BlockingTypes = new()
    {
        WorldObjectType.Tree, WorldObjectType.Stump, WorldObjectType.Log, WorldObjectType.BoardStack,
        WorldObjectType.Table, WorldObjectType.Boulder,
    };

    // Natural growth and built stations stay put — only their own verbs (chop, deposit, ...)
    // affect them. Everything else (raw materials, chopped yields) is fair game bare-handed.
    private static readonly HashSet<WorldObjectType> BareHandFixed = new()
    {
        WorldObjectType.Tree, WorldObjectType.Stump, WorldObjectType.Table,
    };

    // A dropped axe stands upright, claiming a full-height half of its tile rather than a
    // single quadrant like Stick/Flint. Everything not listed here or in BlockingTypes
    // defaults to SingleCell.
    private static readonly HashSet<WorldObjectType> VerticalPairTypes = new()
    {
        WorldObjectType.CrudeAxe,
    };

    private const SubCell LeftColumn  = SubCell.TopLeft | SubCell.BottomLeft;
    private const SubCell RightColumn = SubCell.TopRight | SubCell.BottomRight;
    private const SubCell AllCells    = LeftColumn | RightColumn;

    private static readonly SubCell[] AllSingleCells =
        { SubCell.TopLeft, SubCell.TopRight, SubCell.BottomLeft, SubCell.BottomRight };

    private static FootprintShape FootprintFor(WorldObjectType type) =>
        BlockingTypes.Contains(type) ? FootprintShape.FullTile :
        VerticalPairTypes.Contains(type) ? FootprintShape.VerticalPair :
        FootprintShape.SingleCell;

    public static bool CanPickUpBareHanded(WorldObjectType type) => !BareHandFixed.Contains(type);

    private readonly Dictionary<(int X, int Y), List<WorldObject>> _objects = new();
    private static readonly IReadOnlyList<WorldObject> EmptyList = Array.Empty<WorldObject>();

    // Canonical quadrant order (TopLeft, TopRight, BottomLeft, BottomRight by flag value), not
    // insertion order — so which item a player interacts with is a pure function of where things
    // sit, not the history of who got dropped when.
    public IReadOnlyList<WorldObject> GetAll(int x, int y) =>
        _objects.TryGetValue((x, y), out var list)
            ? list.OrderBy(o => o.Cells).ToList()
            : EmptyList;

    public bool HasRoomFor(int x, int y, WorldObjectType type) => FindFreeRegion(x, y, type) != null;

    public bool TryPlace(int x, int y, WorldObject obj)
    {
        var region = FindFreeRegion(x, y, obj.Type);
        if (region == null) return false;

        obj.Cells = region.Value;
        if (!_objects.TryGetValue((x, y), out var list))
            _objects[(x, y)] = list = new List<WorldObject>();
        list.Add(obj);
        return true;
    }

    public bool Remove(int x, int y, WorldObject obj)
    {
        if (!_objects.TryGetValue((x, y), out var list) || !list.Remove(obj)) return false;
        if (list.Count == 0) _objects.Remove((x, y));
        return true;
    }

    public bool IsSolid(int x, int y) =>
        _objects.TryGetValue((x, y), out var list) && list.Any(o => BlockingTypes.Contains(o.Type));

    private SubCell OccupiedMask(int x, int y) =>
        _objects.TryGetValue((x, y), out var list)
            ? list.Aggregate(SubCell.None, (mask, o) => mask | o.Cells)
            : SubCell.None;

    private SubCell? FindFreeRegion(int x, int y, WorldObjectType type)
    {
        var occupied = OccupiedMask(x, y);
        switch (FootprintFor(type))
        {
            case FootprintShape.FullTile:
                return occupied == SubCell.None ? AllCells : (SubCell?)null;

            case FootprintShape.VerticalPair:
                if ((occupied & LeftColumn) == SubCell.None) return LeftColumn;
                if ((occupied & RightColumn) == SubCell.None) return RightColumn;
                return null;

            default: // SingleCell
                int start = SpatialHash(x, y) % AllSingleCells.Length;
                for (int i = 0; i < AllSingleCells.Length; i++)
                {
                    var cell = AllSingleCells[(start + i) % AllSingleCells.Length];
                    if ((occupied & cell) == SubCell.None) return cell;
                }
                return null;
        }
    }

    private static int SpatialHash(int x, int y) =>
        Math.Abs(x * 73856093 ^ y * 19349663);

    private IEnumerable<(int X, int Y, WorldObject Obj)> VisibleObjects(Vector2 cameraPos, int viewPixelW, int viewPixelH)
    {
        int startX = Math.Max(0, (int)(cameraPos.X / TileMap.TileSize) - 1);
        int startY = Math.Max(0, (int)(cameraPos.Y / TileMap.TileSize) - 1);
        int endX = startX + viewPixelW / TileMap.TileSize + 3;
        int endY = startY + viewPixelH / TileMap.TileSize + 3;

        foreach (var ((x, y), list) in _objects)
        {
            if (x < startX || x >= endX || y < startY || y >= endY) continue;
            foreach (var obj in list) yield return (x, y, obj);
        }
    }

    // No sprite is ever scaled: a SingleCell item's sprite is exactly 8x8, a VerticalPair
    // item's is exactly 8x16 -- this returns where its top-left goes, sized 1:1 from the
    // source rect itself, no jitter needed since the sprite already exactly fills its cell(s).
    private static Rectangle ClutterRect(int x, int y, WorldObject obj)
    {
        int baseX = x * TileMap.TileSize, baseY = y * TileMap.TileSize;
        bool isPair = FootprintFor(obj.Type) == FootprintShape.VerticalPair;
        var source = isPair ? ItemSpriteLayout.VerticalPairGround : ItemSpriteLayout.SingleCellGround;

        int px = baseX + ((obj.Cells & (SubCell.TopRight | SubCell.BottomRight)) != SubCell.None ? 8 : 0);
        int py = isPair ? baseY : baseY + ((obj.Cells & (SubCell.BottomLeft | SubCell.BottomRight)) != SubCell.None ? 8 : 0);
        return new Rectangle(px, py, source.Width, source.Height);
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

            bool isPair = FootprintFor(obj.Type) == FootprintShape.VerticalPair;
            var source = isPair ? ItemSpriteLayout.VerticalPairGround : ItemSpriteLayout.SingleCellGround;
            sb.Draw(texture, ClutterRect(x, y, obj), source, Color.White);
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
