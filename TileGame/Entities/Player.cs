using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using TileGame.Core;
using TileGame.World;

namespace TileGame.Entities;

public class Player : Creature
{
    private const float Speed          = 90f;
    private const float AnimInterval   = 16f / 60f;
    private const float AttackDuration = 0.25f;
    private const float AttackRange    = 26f;
    private const int   AttackDamage   = 1;
    private const int   HeldIconSize = 10;

    // Hold a direction this long, already facing it, before the first step actually commits.
    // A quick tap turns without moving (a "point turn"); holding past this window walks.
    private const float TurnHoldDelay = 0.06f;

    // Large objects (log, board stack) are carried overhead per the design doc's "large object"
    // language; everything else held is small enough to render in-hand, sword-overlay style.
    private static readonly HashSet<WorldObjectType> OverheadHeldTypes = new()
    {
        WorldObjectType.Log, WorldObjectType.BoardStack,
    };

    private readonly Texture2D _sheet;
    private readonly Texture2D _liftingSheet;
    private Direction _facing = Direction.South;
    private int _animFrame;
    private float _animTimer;
    private float _turnTimer;
    private bool _committedToDirection;

    private readonly Vector2 _spawnPosition;

    public WorldObjectType? Held { get; private set; }

    public Player(Vector2 startPosition, Texture2D sheet, Texture2D liftingSheet) : base(maxHealth: 5)
    {
        _spawnPosition = startPosition;
        Position = startPosition;
        _sheet        = sheet;
        _liftingSheet = liftingSheet;
    }

    public void Respawn() => Respawn(_spawnPosition);

    public void WarpTo(Vector2 position) => SnapPosition(position);

    // Returns the verb the HUD should display for the currently-faced tile, or null if
    // interacting right now would do nothing. Matched recipes supply their own verb (see
    // World/CraftingRules.cs); generic pickup/drop aren't recipes, so they're named here.
    public string PreviewInteraction(WorldObjectMap objects)
    {
        if (objects == null) return null;

        var (tx, ty) = GetFacedTile();
        var targetObj = objects.Get(tx, ty);
        WorldObjectType? targetType = targetObj?.Type;

        if (CraftingRules.TryResolve(Held, targetType, out _, out _, out _, out var verb)) return verb;
        if (Held == null && targetObj != null && WorldObjectMap.CanPickUpBareHanded(targetObj.Type)) return "PICK UP";
        if (Held != null && targetObj == null) return "DROP";
        return null;
    }

    public void Update(InputState input, TileMap map, IReadOnlyList<Seeker> enemies, GameTime gameTime, WorldObjectMap objects = null)
    {
        float dt = (float)gameTime.ElapsedGameTime.TotalSeconds;
        TickTimers(dt);

        if (!IsFrozen)
        {
            HandleMovement(input, map, dt, objects);

            if (input.JustPressed(Keys.Space) || input.JustPressed(Keys.Z))
            {
                FreezeTimer = AttackDuration;
                Attack(enemies, map, objects);
            }

            if (input.JustPressed(Keys.E))
                Interact(objects);
        }
        else
        {
            _animFrame = 0;
            _animTimer = 0f;
        }
    }

    private void HandleMovement(InputState input, TileMap map, float dt, WorldObjectMap objects)
    {
        if (IsMoving)
        {
            AdvanceStep(dt, Speed);
            Animate(dt);
            return;
        }

        Direction? dir = null;
        if (input.IsDown(Keys.W) || input.IsDown(Keys.Up))    dir = Direction.North;
        if (input.IsDown(Keys.S) || input.IsDown(Keys.Down))  dir = Direction.South;
        if (input.IsDown(Keys.A) || input.IsDown(Keys.Left))  dir = Direction.West;
        if (input.IsDown(Keys.D) || input.IsDown(Keys.Right)) dir = Direction.East;

        if (dir == null)
        {
            _animFrame = 0;
            _animTimer = 0f;
            _turnTimer = 0f;
            _committedToDirection = false;
            return;
        }

        // Turning to face a new direction is a separate beat from moving into it, so a tap
        // on a direction you're not already facing just turns (a "point turn") — movement
        // only starts once a step is requested while already facing that way.
        if (dir.Value != _facing)
        {
            _facing = dir.Value;
            _turnTimer = 0f;
            _committedToDirection = false;
            _animFrame = 0;
            _animTimer = 0f;
            return;
        }

        // Already facing the held direction: require a brief hold before the first step commits,
        // so a quick tap-to-turn doesn't accidentally also take a step. Once moving, subsequent
        // steps in the same direction chain immediately (no repeated delay) for fluid walking.
        if (!_committedToDirection)
        {
            _turnTimer += dt;
            if (_turnTimer < TurnHoldDelay)
            {
                _animFrame = 0;
                _animTimer = 0f;
                return;
            }
        }

        if (TryStartStep(DirectionVectorFor(_facing), map, objects))
        {
            _committedToDirection = true;
            AdvanceStep(dt, Speed); // consume this frame's motion immediately, no dead first frame
            Animate(dt);
        }
        else
        {
            _animFrame = 0;
            _animTimer = 0f;
        }
    }

    private void Animate(float dt)
    {
        _animTimer += dt;
        if (_animTimer >= AnimInterval)
        {
            _animTimer -= AnimInterval;
            _animFrame = (_animFrame + 1) % 2;
        }
    }

    private void Attack(IReadOnlyList<Seeker> enemies, TileMap map, WorldObjectMap objects)
    {
        var dir = DirectionVectorFor(_facing);
        var hitCenter = Position + new Vector2(TileMap.TileSize * 0.5f) + dir * TileMap.TileSize;

        foreach (var enemy in enemies)
        {
            if (enemy.IsDead) continue;
            var enemyCenter = enemy.Position + new Vector2(TileMap.TileSize * 0.5f);
            if (Vector2.Distance(hitCenter, enemyCenter) <= AttackRange)
                enemy.TakeDamage(AttackDamage, dir, map, objects);
        }
    }

    // Resolves the faced-tile interaction via the data-driven CraftingRules table, falling
    // back to generic pickup/drop when no recipe matches (see World/CraftingRules.cs).
    private void Interact(WorldObjectMap objects)
    {
        if (objects == null) return;

        var (tx, ty) = GetFacedTile();
        var targetObj = objects.Get(tx, ty);
        WorldObjectType? targetType = targetObj?.Type;

        if (CraftingRules.TryResolve(Held, targetType, out var newHeld, out var newTarget, out var newTargetCount, out _))
        {
            Held = newHeld;
            if (newTarget.HasValue) objects.Set(tx, ty, new WorldObject(newTarget.Value, newTargetCount));
            else objects.Remove(tx, ty);
            return;
        }

        if (Held == null && targetObj != null && WorldObjectMap.CanPickUpBareHanded(targetObj.Type))
        {
            Held = targetObj.Type;
            objects.Remove(tx, ty);
        }
        else if (Held != null && targetObj == null)
        {
            objects.Set(tx, ty, new WorldObject(Held.Value));
            Held = null;
        }
    }

    public (int X, int Y) GetFacedTile()
    {
        var facedCenter = Position + new Vector2(TileMap.TileSize * 0.5f) + DirectionVectorFor(_facing) * TileMap.TileSize;
        return ((int)facedCenter.X / TileMap.TileSize, (int)facedCenter.Y / TileMap.TileSize);
    }

    // Small items (no dedicated directional sheet, e.g. Flint) ride beside the player toward
    // whatever they're facing, sword-overlay style, at a reduced icon size.
    private Rectangle HandHeldIconDestRect()
    {
        int half = TileMap.TileSize / 2;
        var center = Position + new Vector2(half, half) + DirectionVectorFor(_facing) * (half + HeldIconSize * 0.5f);
        return new Rectangle((int)center.X - HeldIconSize / 2, (int)center.Y - HeldIconSize / 2, HeldIconSize, HeldIconSize);
    }

    // Large objects (log, board stack) render at full tile scale overhead, dipping down into
    // the player's own top rows so it reads as resting on/against the head, not floating above it.
    private Rectangle OverheadItemDestRect()
    {
        const int overlapRows = 2;
        return new Rectangle(
            (int)Position.X, (int)Position.Y - TileMap.TileSize + overlapRows,
            TileMap.TileSize, TileMap.TileSize);
    }

    // Same cell layout ARCRPG's Direction_Action_Effect uses (effects.py) for sword/axe overlays:
    // South/North get their own tall (16x32) cell, East/West share one wide (32x16) cell with
    // West drawn flipped. Offsets keep the sprite anchored to the player regardless of which
    // side its "extra" reach grows toward.
    private static readonly Dictionary<Direction, Rectangle> DirectionalCellRects = new()
    {
        [Direction.South] = new Rectangle(32, 0, 16, 32),
        [Direction.North] = new Rectangle(48, 0, 16, 32),
        [Direction.East]  = new Rectangle(0, 16, 32, 16),
        [Direction.West]  = new Rectangle(0, 16, 32, 16),
    };

    private static readonly Dictionary<Direction, Vector2> DirectionalOffsets = new()
    {
        [Direction.South] = Vector2.Zero,
        [Direction.East]  = Vector2.Zero,
        [Direction.North] = new Vector2(0, -TileMap.TileSize),
        [Direction.West]  = new Vector2(-TileMap.TileSize, 0),
    };

    private void DrawDirectionalHeldItem(SpriteBatch sb, Texture2D sheet)
    {
        var flip = _facing == Direction.West ? SpriteEffects.FlipHorizontally : SpriteEffects.None;
        sb.Draw(sheet, Position + DirectionalOffsets[_facing], DirectionalCellRects[_facing], Color.White, 0f, Vector2.Zero, 1f, flip, 0f);
    }

    public void Draw(SpriteBatch sb, Texture2D itemsSheet = null, IReadOnlyDictionary<WorldObjectType, Texture2D> directionalSheets = null)
    {
        var (row, flip) = _facing switch
        {
            Direction.South => (0, SpriteEffects.None),
            Direction.East  => (1, SpriteEffects.None),
            Direction.North => (2, SpriteEffects.None),
            Direction.West  => (1, SpriteEffects.FlipHorizontally),
            _ => (0, SpriteEffects.None)
        };

        // Carrying a large object overhead (log, board stack) poses the whole body differently
        // than wielding a tool, so the body itself switches sprite sheets — not just the item icon.
        bool lifting = Held.HasValue && OverheadHeldTypes.Contains(Held.Value);
        var bodySheet = lifting && _liftingSheet != null ? _liftingSheet : _sheet;

        var src = new Rectangle(_animFrame * TileMap.TileSize, row * TileMap.TileSize, TileMap.TileSize, TileMap.TileSize);
        sb.Draw(bodySheet, Position, src, DrawColor, 0f, Vector2.Zero, 1f, flip, 0f);

        if (!Held.HasValue) return;

        if (lifting)
        {
            if (itemsSheet != null)
                sb.Draw(itemsSheet, OverheadItemDestRect(), WorldObjectMap.SourceRectFor(Held.Value), Color.White);
        }
        else if (directionalSheets != null && directionalSheets.TryGetValue(Held.Value, out var dirSheet))
        {
            DrawDirectionalHeldItem(sb, dirSheet);
        }
        else if (itemsSheet != null)
        {
            sb.Draw(itemsSheet, HandHeldIconDestRect(), WorldObjectMap.SourceRectFor(Held.Value), Color.White);
        }
    }
}
