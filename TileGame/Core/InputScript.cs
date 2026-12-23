using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace TileGame.Core;

// Dev tool: plays a text file of inputs (NP_SCRIPT=path) in place of the keyboard, so a run can
// be replayed exactly and recorded (NP_RECORD). One command per line; # starts a comment.
//
//   walk E 3        hold a direction until the player has moved 3 tiles that way
//   face N          tap a direction for one frame: turns without stepping
//   press E         tap a key for one frame (E, Space, Tab, F2, D1..D4, ...)
//   hold Space 0.5  hold a key for some seconds
//   wait 1.5        do nothing for some seconds
//   fight 4         for some seconds: turn toward the nearest enemy and swing, every 0.3 s
//   caption TEXT    show a caption at the top of the screen; "caption" alone clears it
//   end             stop the game
//
// A walk that can't finish (something in the way) gives up after a few seconds and says so on
// stderr, so a broken route shows up instead of hanging.
public class InputScript
{
    private record Step(string Cmd, string[] Args, int Line);

    private readonly List<Step> _steps = new();
    private int _index;
    private float _elapsed;
    private int _frame;
    private Point _walkTarget;

    public string Caption { get; private set; }
    public bool Finished => _index >= _steps.Count;

    public InputScript(string path)
    {
        var lines = File.ReadAllLines(path);
        for (int i = 0; i < lines.Length; i++)
        {
            var text = lines[i];
            int hash = text.IndexOf('#');
            if (hash >= 0) text = text[..hash];
            text = text.Trim();
            if (text.Length == 0) continue;
            int sp = text.IndexOf(' ');
            var cmd = (sp < 0 ? text : text[..sp]).ToLowerInvariant();
            var rest = sp < 0 ? "" : text[(sp + 1)..].Trim();
            var args = cmd == "caption" ? new[] { rest } : rest.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            _steps.Add(new Step(cmd, args, i + 1));
        }
    }

    private static Keys DirKey(string d) => d.ToUpperInvariant() switch
    {
        "N" => Keys.W, "S" => Keys.S, "W" => Keys.A, "E" => Keys.D,
        _ => throw new FormatException($"bad direction '{d}'"),
    };

    private static Point DirVector(string d) => d.ToUpperInvariant() switch
    {
        "N" => new Point(0, -1), "S" => new Point(0, 1), "W" => new Point(-1, 0), _ => new Point(1, 0),
    };

    private static Keys ParseKey(string k) => Enum.Parse<Keys>(k, ignoreCase: true);

    private void Advance()
    {
        _index++;
        _elapsed = 0f;
        _frame = 0;
    }

    // Called once per update, before the game reads input. Returns the keys held this frame.
    // nearestEnemy: offset in pixels from the player to the nearest live enemy, if any.
    public KeyboardState Next(float dt, Point playerTile, bool playerMoving, Vector2? nearestEnemy = null)
    {
        while (!Finished)
        {
            var s = _steps[_index];
            switch (s.Cmd)
            {
                case "caption":
                    Caption = s.Args[0].Length == 0 ? null : s.Args[0].ToUpperInvariant();
                    Advance();
                    continue;

                case "wait":
                    _elapsed += dt;
                    if (_elapsed >= float.Parse(s.Args[0], System.Globalization.CultureInfo.InvariantCulture)) { Advance(); continue; }
                    return default;

                case "face":
                case "press":
                {
                    var key = s.Cmd == "face" ? DirKey(s.Args[0]) : ParseKey(s.Args[0]);
                    _frame++;
                    if (_frame == 1) return new KeyboardState(key);
                    Advance();                      // frame 2: release, so the next press is a new press
                    return default;
                }

                case "hold":
                    _elapsed += dt;
                    if (_elapsed >= float.Parse(s.Args[1], System.Globalization.CultureInfo.InvariantCulture)) { Advance(); return default; }
                    return new KeyboardState(ParseKey(s.Args[0]));

                case "walk":
                {
                    int n = int.Parse(s.Args[1]);
                    if (_frame++ == 0)
                    {
                        var v = DirVector(s.Args[0]);
                        _walkTarget = new Point(playerTile.X + v.X * n, playerTile.Y + v.Y * n);
                    }
                    _elapsed += dt;
                    if (!playerMoving && playerTile == _walkTarget) { Advance(); return default; }
                    if (_elapsed > 1.5f + 0.4f * n)
                    {
                        Console.Error.WriteLine($"script line {s.Line}: walk {s.Args[0]} {n} stalled at {playerTile}, wanted {_walkTarget}");
                        Advance();
                        return default;
                    }
                    return new KeyboardState(DirKey(s.Args[0]));
                }

                case "fight":
                {
                    _elapsed += dt;
                    if (_elapsed >= float.Parse(s.Args[0], System.Globalization.CultureInfo.InvariantCulture)) { Advance(); return default; }
                    int beat = _frame++ % 18;                 // 18 frames = 0.3 s at 60 fps
                    if (beat == 0 && nearestEnemy is { } d)
                        return new KeyboardState(Math.Abs(d.X) > Math.Abs(d.Y) ? (d.X > 0 ? Keys.D : Keys.A) : (d.Y > 0 ? Keys.S : Keys.W));
                    if (beat == 2) return new KeyboardState(Keys.Space);
                    return default;
                }

                case "end":
                    _index = _steps.Count;
                    return default;

                default:
                    throw new FormatException($"script line {s.Line}: unknown command '{s.Cmd}'");
            }
        }
        return default;
    }
}
