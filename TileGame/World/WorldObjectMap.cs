using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

using TileGame.Entities;

namespace TileGame.World;

public class WorldObjectMap
{
    // Blocking, footprint and pickup rules all come from Content/data/game.json (GameData).
    private static bool Blocks(WorldObjectType t) => GameData.Info(t).Blocking;

    private const SubCell LeftColumn  = SubCell.TopLeft | SubCell.BottomLeft;
    private const SubCell RightColumn = SubCell.TopRight | SubCell.BottomRight;
    private const SubCell AllCells    = LeftColumn | RightColumn;

    private static readonly SubCell[] AllSingleCells =
        { SubCell.TopLeft, SubCell.TopRight, SubCell.BottomLeft, SubCell.BottomRight };

    private static FootprintShape FootprintFor(WorldObjectType type) => GameData.Info(type).Footprint switch
    {
        "full" => FootprintShape.FullTile,
        "pair" => FootprintShape.VerticalPair,
        _ => FootprintShape.SingleCell,
    };

    public static bool CanPickUpBareHanded(WorldObjectType type) => GameData.Info(type).Pickup == "bare";

    // The floor layer: at most one ground cover per cell (tall grass, farm plots, rail, belts).
    // Items sit on top of it; it never blocks.
    private readonly Dictionary<(int X, int Y), WorldObject> _floor = new();

    public WorldObject Floor(int x, int y) => _floor.TryGetValue((x, y), out var f) ? f : null;
    public void SetFloor(int x, int y, WorldObject f) { if (f == null) _floor.Remove((x, y)); else _floor[(x, y)] = f; }
    public IEnumerable<(int X, int Y, WorldObject Obj)> AllFloor() { foreach (var ((x, y), f) in _floor) yield return (x, y, f); }
    public IEnumerable<(int X, int Y, WorldObject Obj)> AllObjects()
    {
        foreach (var ((x, y), list) in _objects) foreach (var o in list) yield return (x, y, o);
    }

    // Puts a thing where it belongs: floor types on the floor layer, everything else as an item.
    public bool Place(int x, int y, WorldObject obj)
    {
        if (obj.Info.IsFloor)
        {
            if (Floor(x, y) != null) return false;
            SetFloor(x, y, obj);
            return true;
        }
        return TryPlace(x, y, obj);
    }

    // Natural regrowth (stumps, stubble, crops): each object with a regrow time turns into its next
    // form when the timer runs out. Watered crops grow twice as fast.
    public void Tick(float dt)
    {
        foreach (var (x, y, o) in AllObjects().Concat(AllFloor()).ToList())
        {
            var info = o.Info;
            if (info.RegrowTo is not { } next) continue;
            o.Timer += dt * (o.Watered ? 2f : 1f);
            if (o.Timer < info.RegrowAfter) continue;
            o.Type = next;
            o.Timer = 0f;
            o.Watered = false;
        }
    }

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
        _objects.TryGetValue((x, y), out var list) && list.Any(o => Blocks(o.Type));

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
    // Floor covers draw first, flat on the ground. A sheet wider than a cell holds frames: four
    // facings (N, E, S, W) for laid things like rail and belts, each facing possibly animated in
    // rows (belts scroll), or growth frames for anything else.
    public void DrawFloor(SpriteBatch sb, IReadOnlyDictionary<WorldObjectType, Texture2D> sprites, Vector2 cameraPos, int viewPixelW, int viewPixelH, float time)
    {
        int startX = Math.Max(0, (int)(cameraPos.X / TileMap.TileSize) - 1);
        int startY = Math.Max(0, (int)(cameraPos.Y / TileMap.TileSize) - 1);
        int endX = startX + viewPixelW / TileMap.TileSize + 3, endY = startY + viewPixelH / TileMap.TileSize + 3;
        foreach (var ((x, y), f) in _floor)
        {
            if (x < startX || x >= endX || y < startY || y >= endY) continue;
            if (!sprites.TryGetValue(f.Type, out var tex)) continue;
            int col = 0, row = 0;
            if (f.Info.Field && sprites.TryGetValue(WorldObjectType.Soil, out var soilTex))
            {
                // Tilled ground joins its neighbours (frame = which sides are also field); the crop
                // growing in it is a transparent overlay on top.
                int m = FieldMask(x, y);
                var cell = new Rectangle(x * TileMap.TileSize, y * TileMap.TileSize, TileMap.TileSize, TileMap.TileSize);
                sb.Draw(soilTex, cell, new Rectangle(m % 4 * TileMap.TileSize, m / 4 * TileMap.TileSize, TileMap.TileSize, TileMap.TileSize), Color.White);
                if (f.Type != WorldObjectType.Soil) sb.Draw(tex, cell, new Rectangle(0, 0, TileMap.TileSize, TileMap.TileSize), Color.White);
                continue;
            }
            if (f.Type == WorldObjectType.Rail)
            {
                int mask = Automation.RailMask(this, x, y);
                if (mask == 0) mask = f.Dir is Direction.North or Direction.South ? 5 : 10;
                col = mask % 4; row = mask / 4;
            }
            else if (tex.Width >= TileMap.TileSize * 4)
            {
                col = f.Dir switch { Direction.North => 0, Direction.East => 1, Direction.South => 2, _ => 3 };
                int rows = tex.Height / TileMap.TileSize;
                if (rows > 1 && f.Info.Moves > 0) row = (int)(time * 8) % rows;
            }
            sb.Draw(tex, new Rectangle(x * TileMap.TileSize, y * TileMap.TileSize, TileMap.TileSize, TileMap.TileSize),
                new Rectangle(col * TileMap.TileSize, row * TileMap.TileSize, TileMap.TileSize, TileMap.TileSize), Color.White);
        }
    }

    private bool IsField(int x, int y) => Floor(x, y) is { } f && f.Info.Field;

    // Neighbour mask N=1 E=2 S=4 W=8 of field tiles around (x, y).
    public int FieldMask(int x, int y) =>
        (IsField(x, y - 1) ? 1 : 0) | (IsField(x + 1, y) ? 2 : 0) | (IsField(x, y + 1) ? 4 : 0) | (IsField(x - 1, y) ? 8 : 0);

    public void DrawGroundClutter(SpriteBatch sb, IReadOnlyDictionary<WorldObjectType, Texture2D> sprites, Vector2 cameraPos, int viewPixelW, int viewPixelH)
    {
        foreach (var (x, y, obj) in VisibleObjects(cameraPos, viewPixelW, viewPixelH))
        {
            if (Blocks(obj.Type)) continue;
            if (!sprites.TryGetValue(obj.Type, out var texture)) continue;

            if (FootprintFor(obj.Type) == FootprintShape.FullTile)      // a non-blocking full-cell thing (minecart)
            {
                var at = new Vector2(x * TileMap.TileSize, y * TileMap.TileSize) + obj.DrawOffset;
                sb.Draw(texture, new Rectangle((int)at.X + (TileMap.TileSize - texture.Width) / 2,
                    (int)at.Y + TileMap.TileSize - texture.Height, texture.Width, texture.Height), Color.White);
                DrawContents(sb, sprites, obj, at);
                continue;
            }
            bool isPair = FootprintFor(obj.Type) == FootprintShape.VerticalPair;
            var source = isPair ? ItemSpriteLayout.VerticalPairGround : ItemSpriteLayout.IconFor(obj.Type);
            var r = ClutterRect(x, y, obj);
            r.Offset((int)obj.DrawOffset.X, (int)obj.DrawOffset.Y);
            sb.Draw(texture, r, source, Color.White);
        }
    }

    // What a holder carries, drawn as its items' ground icons on top of it (a cart's load, a
    // minecart's cargo, a station's deposits), so the world shows where everything is.
    // Only open carriers show their load in the world, sitting in the bed or tub; stations and
    // sheds keep theirs out of sight (the HUD panel lists it when you face them).
    private static readonly Dictionary<WorldObjectType, Point[]> CargoSpots = new()
    {
        [WorldObjectType.Cart] = new[] { new Point(2, 1), new Point(6, 1) },
        [WorldObjectType.Minecart] = new[] { new Point(4, 1) },
    };

    public static void DrawContents(SpriteBatch sb, IReadOnlyDictionary<WorldObjectType, Texture2D> sprites, WorldObject obj, Vector2 cell)
    {
        if (!CargoSpots.TryGetValue(obj.Type, out var spots)) return;
        int i = 0;
        foreach (var st in obj.Contents)
        {
            if (i >= spots.Length) break;
            if (!sprites.TryGetValue(st.Type, out var tex)) continue;
            var src = GameData.Info(st.Type).Footprint == "full" ? new Rectangle(0, 0, 8, 8) : ItemSpriteLayout.IconFor(st.Type);
            sb.Draw(tex, new Rectangle((int)cell.X + spots[i].X, (int)cell.Y + spots[i].Y, 8, 8), src, Color.White);
            i++;
        }
    }

    // Tall/blocking objects (trees, logs, stacks, tables) need to be Y-sorted together with the
    // player and enemies so whichever is further south draws in front -- the caller merges this
    // with its entity list and sorts, rather than this class drawing them in isolation.
    public IEnumerable<(Vector2 Position, WorldObject Obj)> VisibleBlocking(Vector2 cameraPos, int viewPixelW, int viewPixelH)
    {
        foreach (var (x, y, obj) in VisibleObjects(cameraPos, viewPixelW, viewPixelH))
        {
            if (!Blocks(obj.Type)) continue;
            yield return (new Vector2(x * TileMap.TileSize, y * TileMap.TileSize), obj);
        }
    }
}
