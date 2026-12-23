using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using TileGame.World;

namespace TileGame.Entities;

// A recruitable villager (tech-tree.md tier 2). It IS a Player -- same body, same one hand, same
// options from World/Interactions -- with a brain in place of the keyboard. A role is only a choice
// of which option to walk to next:
//   Woodcutter (given an axe): chop the nearest tree, then chop its log into boards, repeat.
//   Hauler (shown a kind of thing): carry each loose one to whatever station or holder takes it.
public class Villager : Player
{
    public enum Role { Wanderer, Idle, Woodcutter, Hauler }

    public Role Job { get; private set; } = Role.Wanderer;
    public WorldObjectType? HaulType { get; private set; }
    public string Status { get; private set; } = "";

    private readonly Point _home;
    private int WorkRadius => Job == Role.Woodcutter ? 9 : 14;
    private List<Point> _path;
    private Point? _target;
    private string _want;
    private float _beat;          // a short pause before each action, so you can see it happen
    private float _rethink;
    private float _blocked;

    public Villager(Vector2 start, Texture2D sheet, Texture2D lifting) : base(start, sheet, lifting)
    {
        _home = new Point((int)(start.X / TileMap.TileSize), (int)(start.Y / TileMap.TileSize));
    }

    public Point Tile => new((int)MathF.Round(Position.X / TileMap.TileSize), (int)MathF.Round(Position.Y / TileMap.TileSize));

    // ------------------------------------------------------------------ talking to it

    // What the player can do facing this villager, given what the player holds.
    public IEnumerable<Option> OptionsFor(Player p)
    {
        if (Job == Role.Wanderer)
        {
            if (p.Held?.Type == WorldObjectType.Wheat)
                yield return new Option("OFFER WHEAT: RECRUIT", false, () => { p.Held = null; Job = Role.Idle; Status = "JOINED"; });
            yield break;
        }
        if (Held is { } mine && p.Held == null)
        {
            yield return new Option($"TAKE BACK {GameData.Display(mine.Type)}", false, () => { p.Held = mine; Held = null; SetJob(Role.Idle); });
            yield break;
        }
        if (p.Held is { } h)
        {
            if (Held == null && GameData.Info(h.Type).Has("axe"))
                yield return new Option("GIVE AXE: WOODCUTTER", false, () => { Held = h; p.Held = null; SetJob(Role.Woodcutter); });
            if (Held == null)
                yield return new Option($"ASSIGN: HAUL {GameData.Display(h.Type)}", false, () => { HaulType = h.Type; SetJob(Role.Hauler); });
        }
        else if (Job != Role.Idle)
            yield return new Option("STOP WORK", false, () => SetJob(Role.Idle));
    }

    private void SetJob(Role r)
    {
        Job = r;
        _path = null; _target = null; _want = null;
        Status = r == Role.Hauler ? "HAULER: " + GameData.Display(HaulType.Value) : r.ToString().ToUpperInvariant();
    }

    // ------------------------------------------------------------------ the brain

    public void Think(TileMap map, WorldObjectMap objects, Player player, GameTime gameTime)
    {
        float dt = (float)gameTime.ElapsedGameTime.TotalSeconds;
        TickTimers(dt);
        if (IsMoving) { Walk(null, map, dt, objects); return; }

        if (_target == null || (_rethink -= dt) <= 0)
        {
            _rethink = 1.5f;
            Plan(map, objects);
        }
        if (_target is not { } t) { Walk(null, map, dt, objects); return; }

        // Adjacent to the target: face it, pause a beat, then take the wanted option.
        if (Math.Abs(t.X - Tile.X) + Math.Abs(t.Y - Tile.Y) == 1)
        {
            var dir = t.X > Tile.X ? Direction.East : t.X < Tile.X ? Direction.West : t.Y > Tile.Y ? Direction.South : Direction.North;
            if (Facing != dir) { Walk(dir, map, dt, objects); return; }
            // Work takes time: felling and splitting are slow, picking up and handing over quick.
            if ((_beat += dt) < (_want == "CHOP" ? 1.3f : 0.45f)) return;
            _beat = 0;
            var opt = Interactions.For(this, map, objects).FirstOrDefault(o => o.Label.StartsWith(_want));
            opt?.Do();
            _target = null; _path = null;
            return;
        }

        if (_path == null || _path.Count == 0) { _target = null; return; }
        var next = _path[0];
        if (next == Tile) { _path.RemoveAt(0); if (_path.Count == 0) return; next = _path[0]; }
        var step = next.X > Tile.X ? Direction.East : next.X < Tile.X ? Direction.West : next.Y > Tile.Y ? Direction.South : Direction.North;
        if (map.IsSolid(next.X, next.Y) || objects.IsSolid(next.X, next.Y)) { _path = null; _target = null; return; }
        // Someone in the way: wait a moment, then look for a way round.
        if (BodyAt(next.X, next.Y, this))
        {
            if ((_blocked += dt) > 0.6f) { _blocked = 0; _target = null; _path = null; }
            Walk(null, map, dt, objects);
            return;
        }
        _blocked = 0;
        Walk(step, map, dt, objects);
    }

    private void Plan(TileMap map, WorldObjectMap objects)
    {
        _target = null; _path = null;
        switch (Job)
        {
            case Role.Woodcutter:
                // Logs first (finish what was felled), then the nearest standing tree.
                if (Seek(map, objects, o => o.Type == WorldObjectType.Log && !OnMachine(objects, o), "CHOP", "CHOPPING LOG")) return;
                if (Seek(map, objects, o => o.Type == WorldObjectType.Tree, "CHOP", "FELLING")) return;
                Status = "NO TREES NEAR";
                return;

            case Role.Hauler when Held == null:
                if (Seek(map, objects, o => o.Type == HaulType && o.Contents.Count == 0 && !OnMachine(objects, o), "PICK UP", "FETCHING")) return;
                Status = "NOTHING TO HAUL";
                return;

            case Role.Hauler:
                var h = Held.Value;
                if (Seek(map, objects, o => Interactions.Accepts(o, h) > 0, "", "DELIVERING")) { _want = Interactions.CurrentRecipe(Find(objects, _target.Value)) != null ? "DEPOSIT" : "LOAD"; return; }
                Status = "STORE FULL: WAITING";
                return;
        }
    }

    private static WorldObject Find(WorldObjectMap objects, Point p) => objects.GetAll(p.X, p.Y).FirstOrDefault();

    // Things already on a belt or rail are the machines' business.
    private bool OnMachine(WorldObjectMap objects, WorldObject o)
    {
        foreach (var (x, y, obj) in objects.AllObjects())
            if (obj == o) { var f = objects.Floor(x, y); return f != null && (f.Info.Moves > 0 || f.Info.Lays); }
        return false;
    }

    // Breadth-first search out from the villager (within its work radius of home) for the nearest
    // tile holding a matching object with a walkable tile beside it.
    private bool Seek(TileMap map, WorldObjectMap objects, Func<WorldObject, bool> match, string want, string status)
    {
        var start = Tile;
        var prev = new Dictionary<Point, Point> { [start] = start };
        var q = new Queue<Point>();
        q.Enqueue(start);
        var dirs = new[] { new Point(0, 1), new Point(1, 0), new Point(0, -1), new Point(-1, 0) };
        while (q.Count > 0)
        {
            var c = q.Dequeue();
            foreach (var d in dirs)
            {
                var n = new Point(c.X + d.X, c.Y + d.Y);
                if (prev.ContainsKey(n)) continue;
                if (Math.Abs(n.X - _home.X) + Math.Abs(n.Y - _home.Y) > WorkRadius) continue;
                if (objects.GetAll(n.X, n.Y).Any(match))
                {
                    _target = n;
                    _want = want;
                    Status = status;
                    _path = new List<Point>();
                    for (var p = c; p != start; p = prev[p]) _path.Insert(0, p);
                    return true;
                }
                if (map.IsSolid(n.X, n.Y) || objects.IsSolid(n.X, n.Y) || BodyAt(n.X, n.Y, this)) continue;
                prev[n] = c;
                q.Enqueue(n);
            }
        }
        return false;
    }
}
