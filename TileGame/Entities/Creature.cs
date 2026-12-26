using System;
using Microsoft.Xna.Framework;
using TileGame.World;

namespace TileGame.Entities;

public abstract class Creature : Entity
{
    public int Health { get; private set; }
    public int MaxHealth { get; }
    public bool IsDead => Health <= 0;

    protected float FreezeTimer;
    public bool IsFrozen => FreezeTimer > 0;

    private float _hurtFlash;
    private float _invulnTimer;

    // Seconds after a hit during which further hits are ignored (0 = none). Without it, several
    // enemies touching the player at once stack their hits and kill in a moment.
    protected float InvulnerableAfterHit;

    // Red while just hit; then a blink for the rest of the invulnerable time.
    protected Color DrawColor =>
        _hurtFlash > 0 ? Color.Red :
        _invulnTimer > 0 && (int)(_invulnTimer * 12) % 2 == 0 ? Color.White * 0.35f : Color.White;

    protected Creature(int maxHealth)
    {
        MaxHealth = maxHealth;
        Health = maxHealth;
    }

    protected void HealBy(int amount) => Health = Math.Min(MaxHealth, Health + amount);

    protected void Respawn(Vector2 position)
    {
        SnapPosition(position);
        Health = MaxHealth;
        FreezeTimer = 0f;
        _hurtFlash = 0f;
        _invulnTimer = 0f;
    }

    public void TakeDamage(int damage, Vector2 knockbackDir, TileMap map, WorldObjectMap objects = null)
    {
        if (IsDead || _invulnTimer > 0) return;
        Health = Math.Max(0, Health - damage);
        _invulnTimer = InvulnerableAfterHit;
        _hurtFlash = 0.25f;
        FreezeTimer = Math.Max(FreezeTimer, 0.2f);

        // Abandon any in-progress tile glide before the free knockback nudge, otherwise the next
        // AdvanceStep would re-lerp from the stale pre-hit path and erase the knockback visually.
        SnapPosition(Position, Level, Lift);
        for (int i = 0; i < 10; i++)
            TryMove(knockbackDir, map, objects);
        SnapPosition(RoundToNearestTile(Position), Level, Lift);
    }

    protected void TickTimers(float dt)
    {
        FreezeTimer = Math.Max(0f, FreezeTimer - dt);
        _hurtFlash  = Math.Max(0f, _hurtFlash  - dt);
        _invulnTimer = Math.Max(0f, _invulnTimer - dt);
    }
}
