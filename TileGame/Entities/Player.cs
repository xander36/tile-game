using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using TileGame.Core;
using TileGame.World;

namespace TileGame.Entities;

// IActor: the same interface villagers use, so both act through World/Interactions.
public class Player : Creature, IActor
{
    private const float Speed          = 90f;
    // Pulling a loaded cart is slower than walking, and slower still the more it carries.
    private float CurrentSpeed => Hitched == null ? Speed : Speed * (0.8f - 0.05f * Hitched.Contents.Count);
    private const float AnimInterval   = 16f / 60f;
    private const float AttackDuration = 0.25f;
    private const float AttackRange    = 26f;
    private const int   AttackDamage   = 1;
    private const int   HeldIconSize = 8; // matches ItemSpriteLayout.SingleCellGround -- never scaled

    // Hold a direction this long, already facing it, before the first step actually commits.
    // A quick tap turns without moving (a "point turn"); holding past this window walks.
    private const float TurnHoldDelay = 0.06f;

    // Large objects (log, board stack, boulder) are carried overhead per the design doc's
    // "large object" language; everything else held is small enough to render in-hand,
    // sword-overlay style.
    private static bool IsOverhead(WorldObjectType t) => GameData.Info(t).Overhead;

    // These items' Content/objects/*.png file packs held poses below the ground icon (see
    // World/ItemSpriteLayout.cs); everything else only has a ground icon, so it falls back to
    // the generic hand-held icon rendering instead.
    private static bool IsDirectional(WorldObjectType t) => GameData.Info(t).Art == "tool";

    private readonly Texture2D _sheet;
    private readonly Texture2D _liftingSheet;
    private Direction _facing = Direction.South;
    private int _animFrame;
    private float _animTimer;
    private float _turnTimer;
    private bool _committedToDirection;

    private readonly Vector2 _spawnPosition;

    // The one hand slot: a single thing, or one stack of a stackable thing.
    public Stack? Held { get; set; }
    public WorldObjectType? HeldType => Held?.Type;

    // A cart being pulled: it trails one tile behind and the hands are busy with its shafts.
    public WorldObject Hitched { get; set; }
    public Direction Facing => _facing;
    public (int X, int Y) FacedTile => GetFacedTile();
    public (int X, int Y) BehindTile
    {
        get
        {
            var c = Position + new Vector2(TileMap.TileSize * 0.5f) - DirectionVectorFor(_facing) * TileMap.TileSize;
            return ((int)Math.Floor(c.X / TileMap.TileSize), (int)Math.Floor(c.Y / TileMap.TileSize));
        }
    }
    // Where the hitched cart is drawn: the tile the player last left.
    public Vector2 TrailPosition { get; private set; }

    // What E would do right now (the HUD shows Options[Choice]); Q cycles when there are several.
    public List<Option> Options { get; private set; } = new();
    public int Choice { get; private set; }
    // 0..1 while E is held on a hold-to-act option.
    public float HoldProgress { get; private set; }
    private const float HoldTime = 0.6f;
    private string _lastLabel;
    private (int, int) _lastFaced;

    private const float HitInvulnerability = 0.8f;

    public Player(Vector2 startPosition, Texture2D sheet, Texture2D liftingSheet)  : base(maxHealth: 5)
    {
        InvulnerableAfterHit = HitInvulnerability;
        _spawnPosition = startPosition;
        SnapPosition(startPosition);
        _sheet        = sheet;
        _liftingSheet = liftingSheet;
    }

    public void Respawn() => Respawn(_spawnPosition);

    public void WarpTo(Vector2 position) => SnapPosition(position);

    // Which art to draw with; Game1 sets it from the current art style. Null = the ARC sheets.
    public CharacterLook Look { get; set; }

    // How many pixels above the player's own cell anything drawn reaches (a tall body, an overhead
    // load, a tool held up while facing north), so UI placed above the player can clear it.
    public int HeadroomAbove(IReadOnlyDictionary<WorldObjectType, Texture2D> sprites)
    {
        int top = (int)Position.Y;
        foreach (var p in Layout(sprites))
        {
            var b = SpriteBounds.Of(p.Tex, p.Src);
            if (b.Height > 0) top = Math.Min(top, p.Dest.Y + (b.Y - p.Src.Y));
        }
        return (int)Position.Y - top;
    }

    // Dev: put the player in a pose for the pose sheet (NP_POSES).
    public void SetPreviewPose(Direction facing, int animStep, WorldObjectType? held)
    {
        _facing = facing;
        _animFrame = animStep;
        Held = held is { } h ? new Stack(h) : null;
    }

    public override bool IsBody => true;

    public Option Current => Options.Count == 0 ? null : Options[Choice % Options.Count];

    // Extra options that come from creatures rather than the world (talking to a villager).
    // Game1 supplies them; they are offered after the world's own.
    public Func<Player, IEnumerable<Option>> CreatureOptions { get; set; }

    // Recomputes what can be done at the faced tile, keeping the same choice selected while it
    // stays available.
    private string _lastFirst;

    private void RefreshOptions(TileMap map, WorldObjectMap objects)
    {
        // Facing somewhere new starts the choice over at the first (most relevant) option.
        var faced = GetFacedTile();
        if (faced != _lastFaced) { _lastFaced = faced; _lastLabel = null; }
        Options = Interactions.For(this, map, objects);
        if (CreatureOptions != null && Hitched == null) Options.InsertRange(0, CreatureOptions(this));
        // Something new took the top spot (a villager stepped in front, a station became ready):
        // show it, rather than keeping an older choice selected.
        var first = Options.Count > 0 ? Options[0].Label : null;
        if (first != _lastFirst) { _lastFirst = first; _lastLabel = null; }
        int keep = _lastLabel == null ? -1 : Options.FindIndex(o => o.Label == _lastLabel);
        Choice = keep >= 0 ? keep : 0;
        _lastLabel = Current?.Label;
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

            RefreshOptions(map, objects);
            if (input.JustPressed(Keys.Q) && Options.Count > 1)
            {
                Choice = (Choice + 1) % Options.Count;
                _lastLabel = Current.Label;
                HoldProgress = 0f;
            }
            var opt = Current;
            if (opt != null && !opt.Hold && input.JustPressed(Keys.E)) { opt.Do(); HoldProgress = 0f; RefreshOptions(map, objects); }
            else if (opt != null && opt.Hold && input.IsDown(Keys.E))
            {
                HoldProgress += dt / HoldTime;
                if (HoldProgress >= 1f) { opt.Do(); HoldProgress = 0f; RefreshOptions(map, objects); }
            }
            else HoldProgress = 0f;
        }
        else
        {
            _animFrame = 0;
            _animTimer = 0f;
        }
    }

    private void HandleMovement(InputState input, TileMap map, float dt, WorldObjectMap objects)
    {
        Direction? dir = null;
        if (input.IsDown(Keys.W) || input.IsDown(Keys.Up))    dir = Direction.North;
        if (input.IsDown(Keys.S) || input.IsDown(Keys.Down))  dir = Direction.South;
        if (input.IsDown(Keys.A) || input.IsDown(Keys.Left))  dir = Direction.West;
        if (input.IsDown(Keys.D) || input.IsDown(Keys.Right)) dir = Direction.East;
        Walk(dir, map, dt, objects);
    }

    // One frame of walking toward `dir` (null = stand). Shared by keyboard and villager brains.
    protected void Walk(Direction? dir, TileMap map, float dt, WorldObjectMap objects)
    {
        if (IsMoving)
        {
            AdvanceStep(dt, CurrentSpeed);
            Animate(dt);
            return;
        }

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

        var from = RoundToNearestTile(Position);
        if (TryStartStep(DirectionVectorFor(_facing), map, objects))
        {
            TrailPosition = from;
            _committedToDirection = true;
            AdvanceStep(dt, CurrentSpeed); // consume this frame's motion immediately, no dead first frame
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
            _animFrame++;                     // a step count: ARC shows it mod 2, a rig through its cycle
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
                enemy.TakeDamage(Held is { } h ? GameData.Info(h.Type).Weapon : AttackDamage, dir, map, objects);
        }
    }

    public void Heal(int amount) => HealBy(amount);

    // Dev/sim: face `d` and try to start one step that way (no input, no turn delay).
    public bool TryStepForTest(Direction d, TileMap map, WorldObjectMap objects)
    {
        _facing = d;
        return TryStartStep(DirectionVectorFor(d), map, objects);
    }

    public (int X, int Y) GetFacedTile()
    {
        var facedCenter = Position + new Vector2(TileMap.TileSize * 0.5f) + DirectionVectorFor(_facing) * TileMap.TileSize;
        return ((int)facedCenter.X / TileMap.TileSize, (int)facedCenter.Y / TileMap.TileSize);
    }

    // Small items with no held art of their own (e.g. Flint, in ARC) ride at the player's side
    // toward whatever they're facing, touching the body.
    private Rectangle HandHeldIconDestRect()
    {
        int half = TileMap.TileSize / 2;
        var center = Position + new Vector2(half, half) + DirectionVectorFor(_facing) * half;
        return new Rectangle((int)center.X - HeldIconSize / 2, (int)center.Y - HeldIconSize / 2, HeldIconSize, HeldIconSize);
    }

    // Position offsets per facing, same convention ARCRPG's Direction_Action_Effect uses
    // (effects.py): South/East need none, North/West are offset back by a tile so their pose's
    // "extra" reach (a 16x32 or 32x16 image, taller/wider than one tile) still anchors to the
    // player instead of drifting off to the side the sprite grows toward.
    private static readonly Dictionary<Direction, Vector2> DirectionalOffsets = new()
    {
        [Direction.South] = Vector2.Zero,
        [Direction.East]  = Vector2.Zero,
        [Direction.North] = new Vector2(0, -TileMap.TileSize),
        [Direction.West]  = new Vector2(-TileMap.TileSize, 0),
    };

    private readonly record struct Piece(Texture2D Tex, Rectangle Src, Rectangle Dest, SpriteEffects Fx, Color Tint);

    // One pixel step from something held out in front back toward the body.
    private static Point TowardBody(Direction d) => d switch
    {
        Direction.East => new Point(-1, 0),
        Direction.West => new Point(1, 0),
        Direction.North => new Point(0, 1),
        _ => new Point(0, -1),
    };

    private static int ViewRow(Direction d) => d switch
    {
        Direction.East or Direction.West => 1,
        Direction.North => 2,
        _ => 0,
    };

    // Everything the player draws, back to front. Draw and HeadroomAbove both use it, so what's
    // measured is exactly what's drawn.
    private List<Piece> Layout(IReadOnlyDictionary<WorldObjectType, Texture2D> sprites)
    {
        var pieces = new List<Piece>(4);
        var look = Look ?? new CharacterLook { Body = _sheet, Lifting = _liftingSheet };
        var heldType = HeldType;
        bool lifting = heldType is { } lt && IsOverhead(lt);
        Texture2D item = null;
        if (heldType is { } h && !(lifting && look.Carried.TryGetValue(h, out item)))
            sprites?.TryGetValue(h, out item);

        int view = ViewRow(_facing);
        bool flip = _facing == Direction.West;
        var fx = flip ? SpriteEffects.FlipHorizontally : SpriteEffects.None;

        if (look.Rig is { } rig)
        {
            int frame = rig.Cycle[_animFrame % rig.Cycle.Length];
            Texture2D heldTool = null;
            if (heldType is { } ht) look.HeldTools.TryGetValue(ht, out heldTool);
            int pose = lifting ? 2 : Held.HasValue ? 1 : 0;

            // The rig frame is taller than a cell: feet on the cell's bottom edge, head above it.
            var bodySrc = rig.Frame(pose, view, frame);
            var bodyDest = new Rectangle((int)Position.X, (int)Position.Y + TileMap.TileSize - rig.FrameH, rig.FrameW, rig.FrameH);
            var body = new Piece(rig.Sheet, bodySrc, bodyDest, fx, DrawColor);
            var hands = new Piece(rig.Sheet, rig.Frame(3, view, frame), bodyDest, fx, DrawColor);
            var hand = rig.Hold[view];
            if (flip) hand.X = rig.FrameW - 1 - hand.X;

            if (pose == 2 && item != null)
            {
                pieces.Add(body);
                pieces.Add(Snap(body, Overhead(item, rig.Sheet, bodySrc, bodyDest, flip), new Point(0, 1)));
            }
            else if (pose == 1 && (heldTool != null || item != null))
            {
                Piece held;
                if (heldTool != null)
                {
                    // The tool cell's grip pixel goes on the hands' anchor pixel.
                    int cell = heldTool.Height;
                    var grip = rig.ToolGrip;
                    if (flip) grip.X = cell - 1 - grip.X;
                    held = new Piece(heldTool, new Rectangle(view * cell, 0, cell, cell),
                        new Rectangle(bodyDest.X + hand.X - grip.X, bodyDest.Y + hand.Y - grip.Y, cell, cell), fx, Color.White);
                }
                else
                {
                    // A small item sits in the hands; from the front it hangs just below them so it
                    // isn't hidden behind the fingers.
                    int below = view == 0 ? 4 : 0;
                    held = new Piece(item, ItemSpriteLayout.IconFor(heldType.Value),
                        new Rectangle(bodyDest.X + hand.X - HeldIconSize / 2 + 1, bodyDest.Y + hand.Y - HeldIconSize / 2 + 1 + below,
                            HeldIconSize, HeldIconSize), fx, Color.White);
                }
                if (rig.ToolBehind[view]) { pieces.Add(held); pieces.Add(body); }
                else { pieces.Add(body); pieces.Add(held); pieces.Add(hands); }
            }
            else pieces.Add(body);
            return pieces;
        }

        // ARC: carrying a large object overhead poses the whole body differently than wielding a
        // tool, so the body itself switches sprite sheets, not just the item icon.
        var sheet = lifting && look.Lifting != null ? look.Lifting : look.Body;
        var src = new Rectangle((_animFrame % 2) * TileMap.TileSize, view * TileMap.TileSize, TileMap.TileSize, TileMap.TileSize);
        var dest = new Rectangle((int)Position.X, (int)Position.Y, TileMap.TileSize, TileMap.TileSize);
        var arcBody = new Piece(sheet, src, dest, fx, DrawColor);
        if (item == null)
            pieces.Add(arcBody);
        else if (lifting)
        {
            pieces.Add(arcBody);
            pieces.Add(Snap(arcBody, Overhead(item, sheet, src, dest, flip), new Point(0, 1)));
        }
        else if (IsDirectional(heldType.Value))
        {
            var rect = view switch { 0 => ItemSpriteLayout.South, 2 => ItemSpriteLayout.North, _ => ItemSpriteLayout.East };
            var at = Position + DirectionalOffsets[_facing];
            var tool = new Piece(item, rect, new Rectangle((int)at.X, (int)at.Y, rect.Width, rect.Height), fx, Color.White);
            tool = Snap(arcBody, tool, TowardBody(_facing));
            // Held out ahead while facing north = farther from the viewer than the body.
            if (_facing == Direction.North) { pieces.Add(tool); pieces.Add(arcBody); }
            else { pieces.Add(arcBody); pieces.Add(tool); }
        }
        else
        {
            var icon = Snap(arcBody, new Piece(item, ItemSpriteLayout.IconFor(heldType.Value), HandHeldIconDestRect(), SpriteEffects.None, Color.White),
                TowardBody(_facing));
            if (_facing == Direction.North) { pieces.Add(icon); pieces.Add(arcBody); }
            else { pieces.Add(arcBody); pieces.Add(icon); }
        }
        return pieces;
    }

    // A load carried overhead rests on the highest point of the body frame (the raised hands):
    // its lowest opaque row sits directly on top of it, centred over the body, with no gap. Uses
    // opaque bounds, so empty rows in either image can't open a gap.
    private static Piece Overhead(Texture2D item, Texture2D bodyTex, Rectangle bodySrc, Rectangle bodyDest, bool flip)
    {
        var bb = SpriteBounds.Of(bodyTex, bodySrc);
        var ib = SpriteBounds.Of(item, item.Bounds);
        int bodyTop = bodyDest.Y + (bb.Y - bodySrc.Y);
        int bodyLeft = flip ? bodyDest.X + (bodySrc.Right - bb.Right) : bodyDest.X + (bb.X - bodySrc.X);
        int x = (2 * bodyLeft + bb.Width - 2 * ib.X - ib.Width) / 2;
        int y = bodyTop - ib.Bottom;
        return new Piece(item, item.Bounds, new Rectangle(x, y, item.Width, item.Height), SpriteEffects.None, Color.White);
    }

    // Slides `item` toward `body` (step = which way, one axis) until the two touch, 8-connected,
    // measured on real pixels. Only closes a gap; an item already touching or overlapping stays.
    private static Piece Snap(Piece body, Piece item, Point step)
    {
        var bodyPx = new HashSet<Point>(SpriteMask.World(body.Tex, body.Src, body.Dest, body.Fx != SpriteEffects.None));
        var itemPx = new List<Point>(SpriteMask.World(item.Tex, item.Src, item.Dest, item.Fx != SpriteEffects.None));
        if (bodyPx.Count == 0 || itemPx.Count == 0) return item;
        for (int moved = 0; moved <= 24; moved++)
        {
            foreach (var p in itemPx)
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                        if (bodyPx.Contains(new Point(p.X + step.X * moved + dx, p.Y + step.Y * moved + dy)))
                        {
                            var d = item.Dest;
                            d.Offset(step.X * moved, step.Y * moved);
                            return item with { Dest = d };
                        }
        }
        return item;                                   // too far apart to be the same carry: leave it
    }

    public void Draw(SpriteBatch sb, IReadOnlyDictionary<WorldObjectType, Texture2D> worldObjectSprites = null)
    {
        foreach (var p in Layout(worldObjectSprites))
            sb.Draw(p.Tex, p.Dest, p.Src, p.Tint, 0f, Vector2.Zero, p.Fx, 0f);
    }
}
