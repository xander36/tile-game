using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using TileGame.World;

namespace TileGame.Core;

// Small feedback, all in world pixels: chips that fly off a swing, and "+1 LOG" pops that rise
// from where something new appeared. Drawn by Game1 (chips in the world pass, pops in the HUD).
public sealed class Effects
{
    private struct Chip { public Vector2 P, V; public float Life; public Color C; }
    private struct Pop { public Vector2 P; public string Text; public float Age; }

    private readonly List<Chip> _chips = new();
    private readonly List<Pop> _pops = new();
    private readonly Random _rng = new(7);
    private const float PopLife = 1.1f;

    public void Swing(WorldObjectType target, int tx, int ty)
    {
        var info = GameData.Info(target);
        Color[] cols = target is WorldObjectType.Tree or WorldObjectType.Log or WorldObjectType.Stump
            ? new[] { new Color(0x9a, 0x7a, 0x54), new Color(0xc8, 0xad, 0x86), new Color(0x55, 0x40, 0x2f) }
            : new[] { new Color(0x80, 0x83, 0x8a), new Color(0xb0, 0xb2, 0xb4), new Color(0x4c, 0x4f, 0x56) };
        var at = new Vector2(tx * TileMap.TileSize + 8, ty * TileMap.TileSize + (target == WorldObjectType.Tree ? 4 : 9));
        for (int i = 0; i < 6; i++)
            _chips.Add(new Chip
            {
                P = at + new Vector2(_rng.Next(-3, 4), _rng.Next(-2, 3)),
                V = new Vector2((float)(_rng.NextDouble() * 2 - 1) * 40, -30 - (float)_rng.NextDouble() * 40),
                Life = 0.35f + (float)_rng.NextDouble() * 0.2f,
                C = cols[i % cols.Length],
            });
    }

    public void Gained(WorldObjectType t, int count, int tx, int ty)
    {
        // Several things landing together share one rising column, stacked, not on top of each other.
        var at = new Vector2(tx * TileMap.TileSize + 8, ty * TileMap.TileSize - 2);
        foreach (var p in _pops) if (Vector2.Distance(p.P, at) < 12 && p.Age < 0.3f) at.Y -= 9;
        _pops.Add(new Pop { P = at, Text = $"+{count} {GameData.Display(t)}" });
    }

    public void Update(float dt)
    {
        for (int i = _chips.Count - 1; i >= 0; i--)
        {
            var c = _chips[i];
            c.Life -= dt; c.V.Y += 220 * dt; c.P += c.V * dt;
            if (c.Life <= 0) _chips.RemoveAt(i); else _chips[i] = c;
        }
        for (int i = _pops.Count - 1; i >= 0; i--)
        {
            var p = _pops[i];
            p.Age += dt;
            if (p.Age >= PopLife) _pops.RemoveAt(i); else _pops[i] = p;
        }
    }

    public void DrawChips(SpriteBatch sb, Texture2D pixel)
    {
        foreach (var c in _chips)
            sb.Draw(pixel, new Rectangle((int)c.P.X, (int)c.P.Y, 1, 1), c.C);
    }

    // World-space pop positions (rising) with their fade, for the HUD to draw as text.
    public IEnumerable<(Vector2 World, string Text, float Alpha)> Pops()
    {
        foreach (var p in _pops)
            yield return (p.P - new Vector2(0, p.Age * 10), p.Text, Math.Clamp((PopLife - p.Age) / 0.4f, 0, 1));
    }
}
