using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using TileGame.World;

namespace TileGame.Entities;

public class Seeker : Creature
{
    private const float AnimInterval  = 16f / 60f;
    private const float WanderInterval = 16f / 60f;
    private const float ScanInterval  = 0.8f;
    private const float AggroRange    = 96f;
    private const float AttackRange   = 20f;
    private const float AttackCooldown = 1.0f;

    private readonly Texture2D _sheet;
    private readonly Random _rng;
    private readonly float _speed;

    private Direction _facing = Direction.South;
    private int _animFrame;
    private float _animTimer;

    private bool _hasTarget;
    private float _scanTimer;
    private float _attackTimer;
    private float _wanderTimer;
    private Direction _wanderDir;

    public int Damage { get; }

    public Seeker(Vector2 position, Texture2D sheet, int health, int damage, float speed, Random rng)
        : base(health)
    {
        Position  = position;
        _sheet    = sheet;
        Damage    = damage;
        _speed    = speed;
        _rng      = rng;
        _wanderDir = (Direction)rng.Next(4);
        _facing   = _wanderDir;
    }

    public void Update(Player player, TileMap map, GameTime gameTime, WorldObjectMap objects = null)
    {
        float dt = (float)gameTime.ElapsedGameTime.TotalSeconds;
        TickTimers(dt);
        _attackTimer = Math.Max(0f, _attackTimer - dt);

        if (IsDead || IsFrozen) return;

        _scanTimer -= dt;
        if (_scanTimer <= 0f)
        {
            _scanTimer = ScanInterval;
            _hasTarget = !player.IsDead && !player.Raised &&
                         Vector2.Distance(Position, player.Position) <= AggroRange;
        }

        if (_hasTarget)
        {
            var toPlayer = player.Position - Position;
            var dist = toPlayer.Length();

            if (player.Raised) _hasTarget = false;             // up out of reach: lose interest
            else if (dist <= AttackRange)
            {
                if (_attackTimer <= 0f)
                {
                    _attackTimer = AttackCooldown;
                    player.TakeDamage(Damage, Vector2.Normalize(toPlayer), map, objects);
                }
            }
            else
            {
                Chase(toPlayer, dt, map, objects);
            }
        }
        else
        {
            Wander(dt, map, objects);
        }

        _animTimer += dt;
        if (_animTimer >= AnimInterval)
        {
            _animTimer -= AnimInterval;
            _animFrame = (_animFrame + 1) % 2;
        }
    }

    private void Chase(Vector2 toPlayer, float dt, TileMap map, WorldObjectMap objects)
    {
        if (IsMoving) { AdvanceStep(dt, _speed); return; }

        Direction? xDir = toPlayer.X > 0 ? Direction.East : toPlayer.X < 0 ? Direction.West : null;
        Direction? yDir = toPlayer.Y > 0 ? Direction.South : toPlayer.Y < 0 ? Direction.North : null;
        var order = _rng.Next(2) == 0 ? new[] { xDir, yDir } : new[] { yDir, xDir };

        foreach (var dir in order)
        {
            if (dir.HasValue && TryStartStep(DirectionVectorFor(dir.Value), map, objects))
            {
                _facing = dir.Value;
                AdvanceStep(dt, _speed);
                return;
            }
        }
    }

    private void Wander(float dt, TileMap map, WorldObjectMap objects)
    {
        if (IsMoving) { AdvanceStep(dt, _speed * 0.4f); return; }

        _wanderTimer -= dt;
        if (_wanderTimer <= 0f)
        {
            _wanderTimer = WanderInterval + (float)_rng.NextDouble() * 0.8f;
            _wanderDir = (Direction)_rng.Next(4);
            _facing = _wanderDir;
        }

        if (TryStartStep(DirectionVectorFor(_wanderDir), map, objects))
            AdvanceStep(dt, _speed * 0.4f);
        else
            _wanderTimer = 0f; // blocked — roll a fresh direction next tick instead of idling against it
    }

    public void Draw(SpriteBatch sb)
    {
        if (IsDead) return;

        var (row, flip) = _facing switch
        {
            Direction.South => (0, SpriteEffects.None),
            Direction.East  => (1, SpriteEffects.None),
            Direction.North => (2, SpriteEffects.None),
            Direction.West  => (1, SpriteEffects.FlipHorizontally),
            _ => (0, SpriteEffects.None)
        };

        var src = new Rectangle(_animFrame * TileMap.TileSize, row * TileMap.TileSize, TileMap.TileSize, TileMap.TileSize);
        sb.Draw(_sheet, Position, src, DrawColor, 0f, Vector2.Zero, 1f, flip, 0f);
    }
}
