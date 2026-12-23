using System;
using System.Collections.Generic;
using System.Linq;
using TileGame.Entities;

namespace TileGame.World;

// Anything that interacts with the world under the one-slot rule: the player now, villagers
// later. Both get their options from the same place, so an NPC can do exactly what you can.
public interface IActor
{
    Stack? Held { get; set; }
    (int X, int Y) FacedTile { get; }
    (int X, int Y) BehindTile { get; }
    Direction Facing { get; }
    WorldObject Hitched { get; set; }        // a cart being pulled (the hands are busy), or null
    void Heal(int amount);
}

// One thing the actor could do right now. Hold = needs E held down rather than tapped.
public sealed record Option(string Label, bool Hold, Action Do);

public static class Interactions
{
    public static List<Option> For(IActor a, TileMap map, WorldObjectMap objects)
    {
        var opts = new List<Option>();
        if (objects == null) return opts;
        var (tx, ty) = a.FacedTile;
        var items = objects.GetAll(tx, ty);
        var floor = objects.Floor(tx, ty);

        if (a.Hitched is { } cart)
        {
            var (bx, by) = a.BehindTile;
            if (!map.IsSolid(bx, by) && objects.HasRoomFor(bx, by, cart.Type))
                opts.Add(new Option("UNHITCH", false, () => { objects.TryPlace(bx, by, cart); a.Hitched = null; }));
            return opts;
        }

        foreach (var o in items)
        {
            StationOptions(a, o, map, objects, tx, ty, opts);
            HolderOptions(a, o, map, objects, tx, ty, opts);
        }
        foreach (var rule in GameData.Rules) RuleOption(a, rule, map, objects, tx, ty, items, floor, opts);

        // Plain pickup and drop are not recipes, so they come last.
        var held = a.Held;
        // Laid rail and belts come back up into the hand, onto a stack of the same.
        if (floor != null && floor.Info.Lays && items.Count == 0 && (held == null || (held.Value.Type == floor.Type && held.Value.Count < floor.Info.Stack)))
        {
            var f = floor;
            opts.Add(new Option("TAKE UP", false, () =>
            {
                objects.SetFloor(tx, ty, null);
                a.Held = new Stack(f.Type, (a.Held?.Count ?? 0) + 1);
            }));
        }
        if (held == null && items.Count > 0 && WorldObjectMap.CanPickUpBareHanded(items[0].Type) && items[0].Contents.Count == 0)
        {
            var top = items[0];
            opts.Add(new Option("PICK UP", false, () => { objects.Remove(tx, ty, top); a.Held = new Stack(top.Type, Math.Max(1, top.Count)); }));
        }
        if (held is { } h && !GameData.Info(h.Type).Lays && !map.IsSolid(tx, ty) && objects.HasRoomFor(tx, ty, h.Type))
        {
            var info = GameData.Info(h.Type);
            bool ok = info.Needs != "water" || NextToWater(map, tx, ty);
            if (ok)
                opts.Add(new Option(info.Needs == "water" ? "PLACE" : "DROP", false, () =>
                {
                    objects.TryPlace(tx, ty, new WorldObject(h.Type, info.Stack > 1 ? h.Count : 0) { Dir = a.Facing });
                    a.Held = null;
                }));
        }
        return opts;
    }

    // ------------------------------------------------------------------ stations

    public static Recipe CurrentRecipe(WorldObject o) =>
        o.Info.Station != null && GameData.Stations.TryGetValue(o.Info.Station, out var list) && list.Count > 0
            ? list[o.RecipeIndex % list.Count] : null;

    private static int Batches(Recipe r) => r.Powered > 0 ? r.Queue : 1;

    private static int Need(WorldObject o, Recipe r, WorldObjectType t) =>
        r.In.Where(s => s.Type == t).Sum(s => s.Count) * Batches(r) - o.CountOf(t);

    private static bool Complete(WorldObject o, Recipe r) => r.In.All(s => o.CountOf(s.Type) >= s.Count);

    private static void StationOptions(IActor a, WorldObject o, TileMap map, WorldObjectMap objects, int tx, int ty, List<Option> opts)
    {
        var rec = CurrentRecipe(o);
        if (rec == null) return;
        var list = GameData.Stations[o.Info.Station];
        if (a.Held is { } h)
        {
            if (Need(o, rec, h.Type) > 0)
                opts.Add(new Option($"DEPOSIT {GameData.Display(h.Type)}", false, () =>
                {
                    int n = Math.Min(Need(o, rec, h.Type), h.Count);
                    a.Held = h.Count - n > 0 ? new Stack(h.Type, h.Count - n) : null;
                    Receive(o, h.Type, n, map, objects, tx, ty);
                }));
            if (rec.Strike != null && Complete(o, rec) && GameData.Info(h.Type).Has(rec.Strike))
                opts.Add(new Option("STRIKE", false, () => Finish(o, rec, map, objects, tx, ty)));
            // Walking up with something the plan doesn't use: offer the next plan that does.
            if (o.Contents.Count == 0 && Need(o, rec, h.Type) <= 0)
                for (int k = 1; k < list.Count; k++)
                {
                    int idx = (o.RecipeIndex + k) % list.Count;
                    if (!list[idx].In.Any(i => i.Type == h.Type)) continue;
                    opts.Add(new Option($"PLAN {list[idx].Name}", false, () => o.RecipeIndex = idx));
                    break;
                }
            return;
        }
        if (o.Contents.Count == 0)
        {
            if (list.Count > 1)
                opts.Add(new Option($"PLAN {list[(o.RecipeIndex + 1) % list.Count].Name}", false,
                    () => o.RecipeIndex = (o.RecipeIndex + 1) % list.Count));
            if (o.Info.Pickup == "hold_when_empty")
                opts.Add(new Option("LIFT", true, () => { objects.Remove(tx, ty, o); a.Held = new Stack(o.Type, 1); }));
        }
        else
        {
            var last = o.Contents[^1];
            int take = Math.Min(last.Count, GameData.Info(last.Type).Stack);
            opts.Add(new Option($"TAKE {GameData.Display(last.Type)}", false, () =>
            {
                o.RemoveCount(last.Type, take);
                a.Held = new Stack(last.Type, take);
            }));
        }
    }

    // Uses up one batch of inputs and puts the output next to the station.
    public static void Finish(WorldObject o, Recipe rec, TileMap map, WorldObjectMap objects, int tx, int ty)
    {
        foreach (var s in rec.In) o.RemoveCount(s.Type, s.Count);
        Spawn(map, objects, tx, ty, rec.Out, rec.Count);
    }

    // Stations with a powered recipe (sawmill) work on their own while a water wheel stands next to
    // them: one batch every rec.Powered seconds, for as long as inputs last.
    public static void TickMachines(TileMap map, WorldObjectMap objects, float dt)
    {
        foreach (var (x, y, o) in objects.AllObjects().ToList())
        {
            var rec = CurrentRecipe(o);
            if (rec == null || rec.Powered <= 0) continue;
            if (!Complete(o, rec) || !Powered(objects, x, y)) { o.Timer = 0; continue; }
            o.Timer += dt;
            if (o.Timer < rec.Powered) continue;
            o.Timer = 0;
            Finish(o, rec, map, objects, x, y);
        }
    }

    public static bool Powered(WorldObjectMap objects, int x, int y)
    {
        foreach (var (dx, dy) in Neighbours)
            foreach (var n in objects.GetAll(x + dx, y + dy))
                if (n.Info.Power > 0) return true;
        return false;
    }

    // ------------------------------------------------------------------ receiving (shared by hands, belts, minecarts, villagers)

    // How many of `s` this object would take right now: a station what its plan still needs, a
    // holder what fits in its bays. 0 = it won't take any.
    public static int Accepts(WorldObject o, Stack s)
    {
        if (CurrentRecipe(o) is { } rec) return Math.Max(0, Math.Min(s.Count, Need(o, rec, s.Type)));
        if (o.Info.Holder > 0 && CanLoad(o, s)) return s.Count;
        return 0;
    }

    // Hands `n` of a type to a station or holder, finishing a station's plan if that completes it
    // (unless it waits for a strike or for power) and setting a loaded minecart off.
    public static void Receive(WorldObject o, WorldObjectType t, int n, TileMap map, WorldObjectMap objects, int x, int y)
    {
        o.Add(t, n);
        if (CurrentRecipe(o) is { } rec && rec.Strike == null && rec.Powered == 0 && Complete(o, rec)) Finish(o, rec, map, objects, x, y);
        if (o.Info.Rides != null) o.Moving = true;
    }

    // ------------------------------------------------------------------ holders (cart, shed, minecart)

    private static bool CanLoad(WorldObject o, Stack h)
    {
        var info = o.Info;
        int cap = info.Bay > 0 ? info.Bay : GameData.Info(h.Type).Stack;
        // One bay per material (the shed keeps its stock sorted), each up to its cap.
        foreach (var s in o.Contents)
            if (s.Type == h.Type) return s.Count + h.Count <= Math.Max(cap, h.Count);
        return o.Contents.Count < info.Holder;
    }

    private static void HolderOptions(IActor a, WorldObject o, TileMap map, WorldObjectMap objects, int tx, int ty, List<Option> opts)
    {
        var info = o.Info;
        if (info.Holder <= 0) return;
        if (a.Held is { } h)
        {
            if (CanLoad(o, h)) opts.Add(new Option("LOAD", false, () => { a.Held = null; Receive(o, h.Type, h.Count, map, objects, tx, ty); }));
            return;
        }
        if (o.Contents.Count > 0)
        {
            var last = o.Contents[^1];
            int take = Math.Min(last.Count, GameData.Info(last.Type).Stack);
            opts.Add(new Option($"UNLOAD {GameData.Display(last.Type)}", false, () =>
            {
                o.RemoveCount(last.Type, take);
                a.Held = new Stack(last.Type, take);
            }));
        }
        if (info.Hitch)
            opts.Add(new Option("HITCH", true, () => { objects.Remove(tx, ty, o); a.Hitched = o; }));
    }

    // ------------------------------------------------------------------ rules table

    private static bool Matches(string want, Stack? h)
    {
        if (want == null) return h == null;
        if (h == null) return false;
        return want[0] == '#' ? GameData.Info(h.Value.Type).Has(want[1..]) : h.Value.Type == GameData.Parse(want);
    }

    private static void RuleOption(IActor a, Rule rule, TileMap map, WorldObjectMap objects, int tx, int ty,
        IReadOnlyList<WorldObject> items, WorldObject floor, List<Option> opts)
    {
        var held = a.Held;
        WorldObject target = null;
        bool targetIsFloor = false;

        bool direct = Matches(rule.Held, held);
        if (direct)
        {
            switch (rule.Target)
            {
                case "@any": break;
                case "@empty":
                    if (items.Count > 0 || map.IsSolid(tx, ty)) return;
                    if (rule.TargetAfter != null && rule.TargetAfter != "keep" && GameData.Info(GameData.Parse(rule.TargetAfter)).IsFloor && floor != null) return;
                    break;
                case "@water":
                    if (items.Count > 0 || !IsWater(map, tx, ty)) return;
                    break;
                case "@grass":
                    if (items.Count > 0 || floor != null || map.IsSolid(tx, ty) || map.Terrain.Get(tx, ty) != 0) return;
                    break;
                default:
                    var want = GameData.Parse(rule.Target);
                    target = items.FirstOrDefault(o => o.Type == want);
                    if (target == null && floor?.Type == want) { target = floor; targetIsFloor = true; }
                    if (target == null) return;
                    break;
            }
        }
        else if (rule.OrderFree && held is { } hh && rule.Held != null && rule.Held[0] != '#' && rule.Target[0] != '@'
                 && hh.Type == GameData.Parse(rule.Target))
        {
            var want = GameData.Parse(rule.Held);
            target = items.FirstOrDefault(o => o.Type == want);
            if (target == null) return;
        }
        else return;

        if (rule.Cost > 0 && (held == null || held.Value.Count < rule.Cost)) return;

        var tgt = target;
        bool tgtFloor = targetIsFloor;
        opts.Add(new Option(rule.Label, rule.Hold, () => Apply(a, rule, map, objects, tx, ty, tgt, tgtFloor)));
    }

    private static void Apply(IActor a, Rule rule, TileMap map, WorldObjectMap objects, int tx, int ty, WorldObject target, bool targetIsFloor)
    {
        var heldBefore = a.Held;

        if (rule.Cost > 0)
            a.Held = heldBefore.Value.Count - rule.Cost > 0 ? new Stack(heldBefore.Value.Type, heldBefore.Value.Count - rule.Cost) : null;
        else if (rule.HeldChanges)
            a.Held = rule.HeldAfter == null ? null : new Stack(GameData.Parse(rule.HeldAfter));

        if (rule.TargetChanges)
        {
            switch (rule.TargetAfter)
            {
                case "keep": break;
                case null:
                    if (target != null) Remove(objects, tx, ty, target, targetIsFloor);
                    break;
                case "use":
                    if (target.Count <= 0) target.Count = target.Info.Uses;
                    if (--target.Count <= 0 && target.Info.Spent is { } spent) { target.Type = spent; target.Count = 0; }
                    break;
                case "water":
                    target.Watered = true;
                    break;
                case "turn":
                    target.Dir = (Direction)(((int)target.Dir + 1) % 4);
                    break;
                default:
                    var type = GameData.Parse(rule.TargetAfter);
                    int count = rule.TargetCount == "yield" ? GameData.Info(heldBefore.Value.Type).Yield
                              : int.TryParse(rule.TargetCount, out var c) ? c : 0;
                    if (target != null) Remove(objects, tx, ty, target, targetIsFloor);
                    objects.Place(tx, ty, new WorldObject(type, count) { Dir = a.Facing });
                    break;
            }
        }

        if (rule.Spawn != null)
            for (int i = 0; i < rule.SpawnCount; i++) Spawn(map, objects, tx, ty, GameData.Parse(rule.Spawn), 1);
        if (rule.Spawn2 != null) Spawn(map, objects, tx, ty, GameData.Parse(rule.Spawn2), 1);
        if (rule.Heal > 0) a.Heal(rule.Heal);
    }

    private static void Remove(WorldObjectMap objects, int x, int y, WorldObject o, bool floor)
    {
        if (floor) objects.SetFloor(x, y, null);
        else objects.Remove(x, y, o);
    }

    // ------------------------------------------------------------------ helpers

    private static readonly (int, int)[] Neighbours = { (0, 1), (1, 0), (0, -1), (-1, 0) };

    // A neighbour whose belt runs away from (x, y): outputs go there first, so a station feeds a belt.
    private static bool LeadsAway(WorldObjectMap objects, int x, int y, (int, int) d)
    {
        var f = objects.Floor(x + d.Item1, y + d.Item2);
        return f != null && f.Info.Moves > 0 && Automation.Step(f.Dir) == d;
    }

    public static bool IsWater(TileMap map, int x, int y) =>
        map.Terrain != null && map.Terrain.Get(x, y) is int m && m > 0 && QuarterTerrain.Materials[m - 1].Name.Equals("water", StringComparison.OrdinalIgnoreCase);

    public static bool NextToWater(TileMap map, int x, int y) => Neighbours.Any(d => IsWater(map, x + d.Item1, y + d.Item2));

    // Puts new things down: on the tile itself when there's room (a station's output, a yield on
    // an empty tile), otherwise in the first clear neighbour. A stackable output is one stack.
    public static void Spawn(TileMap map, WorldObjectMap objects, int tx, int ty, WorldObjectType type, int count)
    {
        // Always an item, never floor: crafted rail or belts arrive as a stack to carry and lay.
        var info = GameData.Info(type);
        int pieces = info.Stack > 1 ? 1 : count;
        int each = info.Stack > 1 ? count : 0;
        for (int p = 0; p < pieces; p++)
        {
            foreach (var (dx, dy) in Neighbours.OrderByDescending(d => LeadsAway(objects, tx, ty, d)).Prepend((0, 0)))
            {
                int nx = tx + dx, ny = ty + dy;
                if (map.IsSolid(nx, ny) || (dx == 0 && dy == 0 && info.Blocking)) continue;
                if (objects.TryPlace(nx, ny, new WorldObject(type, each))) break;
            }
        }
    }
}
