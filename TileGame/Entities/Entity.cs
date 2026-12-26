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

    // Height (World/Heights.cs): the storey this entity stands at, and how high it's drawn (storeys,
    // easing between levels mid-step; half a storey up on a flight of stairs). Only the player
    // leaves the ground: everyone else keeps Level 0.
    public int Level { get; protected set; }
    public float Lift { get; private set; }
    private float _liftFrom, _liftTo;
    public Vector2 DrawAt => Position - new Vector2(0, Lift * TileMap.TileSize);

    // How a step from one tile to the next goes: by the ground's rule (the tile must be clear),
    // let through whatever stands there (the inside of a house, the top of a wall), or blocked;
    // and the level and lift it lands at.
    public enum StepKind { Ground, Pass, Block }
    protected virtual (StepKind Kind, int Level, float Lift) StepRule(TileMap map, WorldObjectMap objects, Point from, Point to) =>
        (StepKind.Ground, 0, 0f);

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
        var rule = StepRule(map, objects, TileOf(Position), TileOf(to));
        if (rule.Kind == StepKind.Block) return false;
        if (rule.Kind == StepKind.Ground && Overlaps(to, map, objects)) return false;
        if (IsBody && !squeeze && BodyAt(TileOf(to).X, TileOf(to).Y, this)) return false;

        _stepFrom = Position;
        _stepTo = to;
        _stepProgress = 0f;
        _liftFrom = Lift;
        _liftTo = rule.Lift;
        Level = rule.Level;
        return true;
    }

    protected void AdvanceStep(float dt, float speed)
    {
        if (!IsMoving) return;
        _stepProgress = Math.Min(1f, _stepProgress + speed * dt / TileMap.TileSize);
        Position = Vector2.Lerp(_stepFrom, _stepTo, _stepProgress);
        // dropping off an edge you fall, slow then fast; on a level or up stairs it's even
        float t = _liftTo < _liftFrom - 0.5f ? _stepProgress * _stepProgress : _stepProgress;
        Lift = MathHelper.Lerp(_liftFrom, _liftTo, t);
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
    protected void SnapPosition(Vector2 pos, int level = 0, float lift = 0f)
    {
        Position = pos;
        Level = level;
        Lift = _liftFrom = _liftTo = lift;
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
