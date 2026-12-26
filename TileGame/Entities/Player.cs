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
    // A cart drags (more when loaded); a led animal walks itself.
    private float CurrentSpeed => Hitched == null || Hitched.Info.Light ? Speed : Speed * (0.8f - 0.05f * Hitched.Contents.Count);
    private const float AnimInterval   = 16f / 60f;
    private const float AttackDuration = 0.25f;
    private const float AttackRange    = 26f;
    private const int   AttackDamage   = 1;

    // Hold a direction this long, already facing it, before the first step actually commits.
    // A quick tap turns without moving (a "point turn"); holding past this window walks.
    private const float TurnHoldDelay = 0.06f;

    // Large objects (log, board stack, boulder) are carried overhead per the design doc's
    // "large object" language; everything else held is small enough to render in-hand,
    // sword-overlay style.
    private static bool IsOverhead(WorldObjectType t) => GameData.Info(t).Overhead;

    // Tools: their Content/objects/*.png packs held poses below the ground icon (see
    // World/ItemSpriteLayout.cs); the east one is turned to any angle by Entities/ToolSwing.cs.
    // Small things (everything else that isn't carried overhead) aren't drawn on the body.
    internal static bool IsDirectional(WorldObjectType t) => GameData.Info(t).Art == "tool";

    private readonly Texture2D _sheet;
    private readonly Texture2D _liftingSheet;
    protected Direction _facing = Direction.South;
    private int _animFrame;
    private float _animTimer;
    private float _turnTimer;
    private bool _committedToDirection;

    private Vector2 _spawnPosition;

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
    public void SetSpawn(Vector2 at) => _spawnPosition = at;

    public void WarpTo(Vector2 position) => SnapPosition(position);

    // Stand at the height of the tile underfoot (after a warp or a new world): on a wall top or rock
    // if that's where you are, else on the ground.
    public void Settle(TileMap map, WorldObjectMap objects)
    {
        var (level, lift) = Underfoot(map, objects);
        SnapPosition(Position, level, lift);
    }

    // The level and lift of standing still on the tile underfoot.
    private (int Level, float Lift) Underfoot(TileMap map, WorldObjectMap objects)
    {
        var t = Tile;
        if (Heights.IsStairs(objects, t.X, t.Y)) return (0, Heights.StairsTop(map, objects, t.X, t.Y) / 2f);
        int level = Heights.Surface(map, objects, t.X, t.Y) ?? 0;
        return (level, level);
    }

    // Up on top of something, or on a flight of stairs: out of reach of the ground (no work to be done
    // from up there, nothing to hit, and nothing on the ground can hit you). Inside a house, likewise
    // nothing's worked on.
    public bool Raised => Lift > 0;
    public bool Indoors(WorldObjectMap objects) => Heights.Inside(objects, Tile, Lift) != null;
    public Point Tile => new((int)MathF.Round(Position.X / TileMap.TileSize), (int)MathF.Round(Position.Y / TileMap.TileSize));

    // The player walks inside houses and on top of things; a villager, or anyone pulling a cart,
    // keeps to the ground (World/Heights.cs).
    protected override (StepKind Kind, int Level, float Lift) StepRule(TileMap map, WorldObjectMap objects, Point from, Point to) =>
        this is Villager || Hitched != null || objects == null ? base.StepRule(map, objects, from, to)
            : Heights.Step(map, objects, from, Level, to);

    // Which art to draw with; Game1 sets it from the current art style. Null = the ARC sheets.
    public CharacterLook Look { get; set; }

    // How many pixels above the player's own cell anything drawn reaches (a tall body, an overhead
    // load, a tool held up while facing north), so UI placed above the player can clear it.
    public int HeadroomAbove(IReadOnlyDictionary<WorldObjectType, Texture2D> sprites)
    {
        int top = (int)DrawAt.Y;
        foreach (var p in Layout(sprites))
        {
            var b = SpriteBounds.Of(p.Tex, p.Src);
            if (b.Height > 0) top = Math.Min(top, p.Dest.Y + (b.Y - p.Src.Y));
        }
        return (int)Position.Y - top;
    }

    private int _previewSwing = -1;

    // Dev: put the player in a pose for the pose sheet (NP_POSES); swingFrame >= 0 = that swing frame.
    public void SetPreviewPose(Direction facing, int animStep, WorldObjectType? held, int swingFrame = -1)
    {
        _previewSwing = swingFrame;
        _facing = facing;
        _animFrame = animStep;
        Held = held is { } h ? new Stack(h) : null;
    }

    public override bool IsBody => true;

    public Option Current => Options.Count == 0 ? null : Options[Choice % Options.Count];
    // Two things lying side by side: E picks up the right one, Q the left one (no cycling).
    public Option QOption => Options.Count == 2 && Options[1].QTakes && !Options[1].Off ? Options[1] : null;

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
        if (this is not Villager && (Raised || Indoors(objects))) { Options = new(); Choice = 0; return; }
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
        TickSwing(dt);

        // Whatever was underfoot changed (a wall taken down from under you): stand where you are now.
        if (!IsMoving && objects != null && this is not Villager && (Raised || Level > 0) && Underfoot(map, objects) != (Level, Lift))
            Settle(map, objects);

        if (!IsFrozen)
        {
            HandleMovement(input, map, dt, objects);

            if (input.JustPressed(Keys.Space) || input.JustPressed(Keys.Z))
            {
                FreezeTimer = AttackDuration;
                Swing();
                if (Swinging) Sfx.Play("swing");
                if (!Raised) Attack(enemies, map, objects);
            }

            RefreshOptions(map, objects);
            if (QOption != null) Choice = 0;
            if (input.JustPressed(Keys.Q) && QOption is { } left)
            {
                left.Do(); HoldProgress = 0f; RefreshOptions(map, objects);
            }
            else if (input.JustPressed(Keys.Q) && Options.Count > 1)
            {
                Choice = (Choice + 1) % Options.Count;
                Sfx.Play("ui");
                _lastLabel = Current.Label;
                HoldProgress = 0f;
            }
            var opt = Current;
            if (opt != null && opt.Off) HoldProgress = 0f;
            else if (opt != null && !opt.Hold && input.JustPressed(Keys.E)) { opt.Do(); HoldProgress = 0f; RefreshOptions(map, objects); }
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

    private float _pushing;

    // One frame of walking toward `dir` (null = stand). Shared by keyboard and villager brains.
    protected void Walk(Direction? dir, TileMap map, float dt, WorldObjectMap objects)
    {
        if (IsMoving)
        {
            _ready = 0f;                      // walking off slings the tool again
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
        bool squeeze = false;
        // Pushing against a villager who stands in the way: after a moment they make way, stepping
        // aside if they can, or squeezing past (the two swap places) in a one-tile pass.
        if (this is not Villager && !IsMoving && !Raised)
        {
            var dv = DirectionVectorFor(_facing);
            var ahead = new Point((int)MathF.Round(Position.X / TileMap.TileSize + dv.X), (int)MathF.Round(Position.Y / TileMap.TileSize + dv.Y));
            if (Entity.BodyOn(ahead.X, ahead.Y, this) is Villager v && !v.IsMoving)
            {
                if ((_pushing += dt) < 0.35f) { _animFrame = 0; return; }
                _pushing = 0;
                var me = new Point((int)MathF.Round(Position.X / TileMap.TileSize), (int)MathF.Round(Position.Y / TileMap.TileSize));
                squeeze = !v.MakeWay(map, objects, me);
            }
            else _pushing = 0;
        }
        if (TryStartStep(DirectionVectorFor(_facing), map, objects, squeeze))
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
            {
                enemy.TakeDamage(Held is { } h ? GameData.Info(h.Type).Weapon : AttackDamage, dir, map, objects);
                Sfx.Play("enemy");
            }
        }
    }

    public void Heal(int amount) => HealBy(amount);

    // ------------------------------------------------------------------ tool poses

    // A swing plays when a tool is put to work (chop, cut, mine, strike...) or used to hit.
    private const float SwingTime = 0.34f;
    private float _swing = -1f;                  // seconds into the current swing, or -1
    public bool Swinging => _swing >= 0f;
    public void Swing() { if (HeldType is { } t && IsDirectional(t)) _swing = 0f; }
    protected void TickSwing(float dt)
    {
        if (_ready > 0f) _ready -= dt;
        if (_swing >= 0f && (_swing += dt) >= SwingTime) { _swing = -1f; _ready = ReadyTime; }
    }

    // Between hits the tool stays in the hands, resting where it struck, instead of going back on
    // your back after every swing; walking off (or a moment's pause) slings it again. Holding E on
    // work that swings (Option.Swings) raises it ready for the blow.
    private const float ReadyTime = 0.8f;
    private float _ready;
    private bool WindingUp => HoldProgress > 0f && Current is { Swings: true };
    private bool ToolInHands => _swing >= 0f || _previewSwing >= 0 || _ready > 0f || WindingUp;

    // Swing frame from time: wind-up, the arc, then the strike held a moment.
    private static readonly float[] SwingFrameEnds = { 0.07f, 0.12f };
    public static int SwingFrameAt(float t) { int i = 0; while (i < SwingFrameEnds.Length && t >= SwingFrameEnds[i]) i++; return i; }

    // Tool poses as octants (Entities/ToolSwing.cs: 0 east, 1 down-right, 2 down ... 6 up,
    // 7 up-right), all exact quarter turns of hand-drawn or sheared art, so the head is never
    // resampled. Per facing (west mirrors east). The swing never passes behind your back (that
    // read as the tool going back on it): side-on it goes raised overhead, forward at 45 degrees,
    // then struck level into the tile.
    private static readonly int[] SwingE = { 6, 7, 0 };   // raised, forward and down, struck into the tile
    private static readonly int[] SwingS = { 6, 0, 2 };   // raised, out to the side, struck down at your feet
    private static readonly int[] SwingN = { 2, 0, 7 };   // down at the side, out, struck up and out ahead (never behind the head)

    private (Point Pivot, int Quarter, bool Behind) ToolPose()
    {
        int f = System.Math.Min(2, _previewSwing >= 0 ? _previewSwing
                                 : _swing >= 0f ? SwingFrameAt(_swing)
                                 : WindingUp ? 0 : 2);
        return _facing switch
        {
            Direction.North => (new Point(12, 9), SwingN[f], false),
            Direction.South => (new Point(12, 9), SwingS[f], SwingS[f] == 6),
            _ => (new Point(10, 9), SwingE[f], SwingE[f] == 6),     // raised: past the back of the head
        };
    }

    // Dev/sim: face `d` and try to start one step that way (no input, no turn delay).
    public bool TryStepForTest(Direction d, TileMap map, WorldObjectMap objects)
    {
        _facing = d;
        return TryStartStep(DirectionVectorFor(d), map, objects);
    }

    // Dev/sim: finish the step under way at once.
    public void FinishStepForTest() => AdvanceStep(1f, 1e6f);

    public (int X, int Y) GetFacedTile()
    {
        var facedCenter = Position + new Vector2(TileMap.TileSize * 0.5f) + DirectionVectorFor(_facing) * TileMap.TileSize;
        return ((int)facedCenter.X / TileMap.TileSize, (int)facedCenter.Y / TileMap.TileSize);
    }

    private readonly record struct Piece(Texture2D Tex, Rectangle Src, Rectangle Dest, SpriteEffects Fx, Color Tint);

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
            int pose = lifting ? 2 : heldTool != null ? 1 : 0;

            // The rig frame is taller than a cell: feet on the cell's bottom edge, head above it.
            var bodySrc = rig.Frame(pose, view, frame);
            var bodyDest = new Rectangle((int)DrawAt.X, (int)DrawAt.Y + TileMap.TileSize - rig.FrameH, rig.FrameW, rig.FrameH);
            var body = new Piece(rig.Sheet, bodySrc, bodyDest, fx, DrawColor);
            var hands = new Piece(rig.Sheet, rig.Frame(3, view, frame), bodyDest, fx, DrawColor);
            var hand = rig.Hold[view];
            if (flip) hand.X = rig.FrameW - 1 - hand.X;

            if (pose == 2 && item != null)
            {
                pieces.Add(body);
                pieces.Add(Snap(body, Overhead(item, rig.Sheet, bodySrc, bodyDest, flip), new Point(0, 1)));
            }
            else if (pose == 1 && heldTool != null)
            {
                // The tool cell's grip pixel goes on the hands' anchor pixel. (Small items aren't
                // drawn on the body: the corner hand slot shows them.)
                int cell = heldTool.Height;
                var grip = rig.ToolGrip;
                if (flip) grip.X = cell - 1 - grip.X;
                var held = new Piece(heldTool, new Rectangle(view * cell, 0, cell, cell),
                    new Rectangle(bodyDest.X + hand.X - grip.X, bodyDest.Y + hand.Y - grip.Y, cell, cell), fx, Color.White);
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
        var dest = new Rectangle((int)DrawAt.X, (int)DrawAt.Y, TileMap.TileSize, TileMap.TileSize);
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
            if (ToolInHands)
            {
                // Swinging: the tool turned by exact quarter turns (Entities/ToolSwing.cs, so the
                // drawn head is never resampled) around the body frame's own hand, which is drawn
                // again over the shaft so it grips. Facing you or side-on, the right (front)
                // hand; from behind, whichever hand the frame shows.
                var (pivot, octant, behind) = ToolPose();
                var hand = ToolCarry.FindHand(sheet, src, true)
                           ?? (_facing == Direction.North ? ToolCarry.FindHand(sheet, src, false) : null);
                if (hand != null) pivot = new Point(hand.X + 1, hand.Y + 1);
                if (hand != null && hand.X < TileMap.TileSize / 2) octant = (12 - octant) % 8;   // left hand: mirror the sweep
                var cell = ToolSwing.Get(item, octant);
                int px = flip ? TileMap.TileSize - pivot.X : pivot.X;
                var swung = new Piece(cell, cell.Bounds,
                    new Rectangle((int)DrawAt.X + px - ToolSwing.Pivot.X, (int)DrawAt.Y + pivot.Y - ToolSwing.Pivot.Y, ToolSwing.Cell, ToolSwing.Cell),
                    fx, Color.White);
                if (behind) { pieces.Add(swung); pieces.Add(arcBody); }
                else
                {
                    pieces.Add(arcBody);
                    pieces.Add(swung);
                    if (hand != null) pieces.Add(new Piece(hand.Overlay, hand.Overlay.Bounds, dest, fx, DrawColor));
                }
            }
            else
            {
                // Slung on the back at 45 degrees (Entities/ToolCarry.cs: sheared, head untouched).
                // Facing away it lies across your back; facing you or side-on it's behind you,
                // head up past one shoulder, handle out past the other hip. It bobs and sways with
                // the step. A swing brings it round into the hands.
                var carry = ToolCarry.Tool(item);
                int w = carry.Back.Width, th = carry.Back.Height;
                bool step = _animFrame % 2 == 1;
                int bob = step ? 1 : 0, sway = step ? 1 : 0;
                // centre of the sprite in the (unmirrored) body cell; mirrored = head top-left
                var (cx, cy, mirrored, front) = _facing switch
                {
                    Direction.North => (9 + sway, 8 + bob, false, true),
                    Direction.South => (7 - sway, 7 + bob, true, false),
                    _ => (5 - sway, 7 + bob, true, false),
                };
                int x = cx - w / 2, y = cy - th / 2;
                if (flip) { x = TileMap.TileSize - (x + w); mirrored = !mirrored; }
                var tool = new Piece(carry.Back, carry.Back.Bounds,
                    new Rectangle((int)DrawAt.X + x, (int)DrawAt.Y + y, w, th),
                    mirrored ? SpriteEffects.FlipHorizontally : SpriteEffects.None, Color.White);
                if (front) { pieces.Add(arcBody); pieces.Add(tool); }
                else { pieces.Add(tool); pieces.Add(arcBody); }
            }
        }
        // Anything else held is small (flint, rope, a sheaf of wheat): it isn't drawn on the body
        // at all; the hand slot in the corner of the screen shows it.
        else pieces.Add(arcBody);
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
