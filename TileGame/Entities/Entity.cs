using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using TileGame.World;

namespace TileGame.Entities;

public abstract class Entity
{
    public Vector2 Position { get; protected set; }

    private Vector2 _stepFrom;
    private Vector2 _stepTo;
    private float _stepProgress = 1f; // 1f == at rest, exactly grid-aligned

    public bool IsMoving => _stepProgress < 1f;

    // Bodies (the player, villagers) never share a tile: a step into a tile another body stands on,
    // or is stepping into, doesn't start. Game1 supplies the current scene's bodies.
    public virtual bool IsBody => false;
    public static Func<IEnumerable<Entity>> Bodies;

    private static Point TileOf(Vector2 p) => new((int)MathF.Round(p.X / TileMap.TileSize), (int)MathF.Round(p.Y / TileMap.TileSize));

    // The tiles this entity holds: where it stands, plus where it's headed while mid-step.
    // Mid-step a body holds both the tile it's leaving and the one it's entering; standing, only its own.
    public bool Holds(Point t) => IsMoving ? TileOf(_stepFrom) == t || TileOf(_stepTo) == t : TileOf(Position) == t;

    public static Entity BodyOn(int x, int y, Entity except = null)
    {
        if (Bodies == null) return null;
        var t = new Point(x, y);
        foreach (var b in Bodies())
            if (b != except && b.Holds(t)) return b;
        return null;
    }

    public static bool BodyAt(int x, int y, Entity except = null)
    {
        if (Bodies == null) return false;
        var t = new Point(x, y);
        foreach (var b in Bodies())
            if (b != except && b.Holds(t)) return true;
        return false;
    }

    // Cardinal, single-tile glide: starts a move to the adjacent tile in `direction` if it's
    // clear, then AdvanceStep interpolates Position there over time. Always lands exactly on
    // the tile grid when it completes, so entities never rest at a sub-tile offset.
    protected bool TryStartStep(Vector2 direction, TileMap map, WorldObjectMap objects = null, bool squeeze = false)
    {
        if (IsMoving) return false;

        var to = Position + direction * TileMap.TileSize;
        if (Overlaps(to, map, objects)) return false;
        if (IsBody && !squeeze && BodyAt(TileOf(to).X, TileOf(to).Y, this)) return false;

        _stepFrom = Position;
        _stepTo = to;
        _stepProgress = 0f;
        return true;
    }

    protected void AdvanceStep(float dt, float speed)
    {
        if (!IsMoving) return;
        _stepProgress = Math.Min(1f, _stepProgress + speed * dt / TileMap.TileSize);
        Position = Vector2.Lerp(_stepFrom, _stepTo, _stepProgress);
    }

    protected static Vector2 DirectionVectorFor(Direction dir) => dir switch
    {
        Direction.North => new Vector2( 0, -1),
        Direction.South => new Vector2( 0,  1),
        Direction.East  => new Vector2( 1,  0),
        Direction.West  => new Vector2(-1,  0),
        _ => Vector2.Zero,
    };

    // For placing Position directly outside the stepping system (respawn/warp/knockback) so a
    // stale in-flight glide can't overwrite the new position on the next AdvanceStep call.
    protected void SnapPosition(Vector2 pos)
    {
        Position = pos;
        _stepFrom = _stepTo = RoundToNearestTile(pos);
        _stepProgress = 1f;
    }

    protected static Vector2 RoundToNearestTile(Vector2 pos) => new(
        MathF.Round(pos.X / TileMap.TileSize) * TileMap.TileSize,
        MathF.Round(pos.Y / TileMap.TileSize) * TileMap.TileSize);

    // 1px inset on each side so the player doesn't snag on corners of adjacent tiles
    private Rectangle BoundsAt(Vector2 pos) => new(
        (int)pos.X + 1, (int)pos.Y + 1,
        TileMap.TileSize - 2, TileMap.TileSize - 2);

    protected bool TryMove(Vector2 delta, TileMap map, WorldObjectMap objects = null)
    {
        var full = Position + delta;
        if (!Overlaps(full, map, objects)) { Position = full; return true; }

        var xOnly = new Vector2(Position.X + delta.X, Position.Y);
        if (!Overlaps(xOnly, map, objects)) { Position = xOnly; return true; }

        var yOnly = new Vector2(Position.X, Position.Y + delta.Y);
        if (!Overlaps(yOnly, map, objects)) { Position = yOnly; return true; }

        return false;
    }

    private bool Overlaps(Vector2 pos, TileMap map, WorldObjectMap objects)
    {
        var b = BoundsAt(pos);
        int left   = b.Left   / TileMap.TileSize;
        int right  = (b.Right  - 1) / TileMap.TileSize;
        int top    = b.Top    / TileMap.TileSize;
        int bottom = (b.Bottom - 1) / TileMap.TileSize;

        return IsBlocked(left, top, map, objects)  || IsBlocked(right, top, map, objects) ||
               IsBlocked(left, bottom, map, objects) || IsBlocked(right, bottom, map, objects);
    }

    private static bool IsBlocked(int x, int y, TileMap map, WorldObjectMap objects) =>
        map.IsSolid(x, y) || (objects != null && objects.IsSolid(x, y));
}
