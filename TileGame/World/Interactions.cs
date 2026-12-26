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
// Tag names what it is for listeners ("CHOP:tree", "BUILD:table", "PICK UP:stick").
// Progress = swings taken / swings needed for multi-hit work (0/0 when it's a single action).
// Do == null: shown dimmed, can't be done yet (Tag then says why, e.g. "NEEDS A FREE HUT").
public sealed record Option(string Label, bool Hold, Action Do, string Tag = null, int Done = 0, int Need = 0)
{
    public bool Off => Do == null;
    public bool Swings { get; init; }           // work done with a swung tool (see SwingVerbs)
    public bool QTakes { get; init; }           // Q does this one at once instead of cycling (Player)
}

public static class Interactions
{
    // True where a body (player, villager) stands: nothing solid may be put there.
    public static Func<int, int, bool> Occupied = (_, _) => false;
    // Why a structure can't be packed up right now beyond being loaded (set by the game: a hut
    // someone lives in), or null.
    public static Func<WorldObject, (int X, int Y), string> Busy = (_, _) => null;

    // How far right within its tile a thing lies: right-hand quadrants count up, left-hand down.
    private static int Side(SubCell c) =>
        ((c & SubCell.TopRight) != 0 ? 1 : 0) + ((c & SubCell.BottomRight) != 0 ? 1 : 0)
        - ((c & SubCell.TopLeft) != 0 ? 1 : 0) - ((c & SubCell.BottomLeft) != 0 ? 1 : 0);

    private static bool CanPut(TileMap map, WorldObjectMap objects, int x, int y, WorldObjectType t) =>
        !map.IsSolid(x, y) && objects.HasRoomFor(x, y, t) && !Occupied(x, y);

    // Raised after any option runs: who did it, its tag, and the tile it was aimed at.
    public static event Action<IActor, string, (int X, int Y)> Performed;
    // Raised when something new appears in the world (a felled log, a station's output).
    public static event Action<WorldObjectType, int, int, int> Spawned;
    // Raised on each swing of multi-hit work, for chips and shakes.
    public static event Action<WorldObjectType, int, int> Hit;

    // Work done with a tool in hand: the actor swings it (Player.Swing ignores empty hands).
    private static readonly HashSet<string> SwingVerbs = new() { "CHOP", "CUT", "BREAK", "MINE", "HUNT", "TILL", "REAP", "HARVEST", "STRIKE", "GRUB", "CLEAR", "DIG", "QUARRY" };

    public static List<Option> For(IActor a, TileMap map, WorldObjectMap objects)
    {
        var opts = Collect(a, map, objects);
        var at = a.FacedTile;
        for (int i = 0; i < opts.Count; i++)
        {
            var o = opts[i];
            if (o.Off) continue;
            var tag = o.Tag ?? o.Label;
            bool swings = SwingVerbs.Contains(o.Label.Split(' ')[0]);
            opts[i] = o with { Tag = tag, Swings = swings && a is Player p && p.HeldType is { } ht && Player.IsDirectional(ht), Do = () => { o.Do(); if (swings) (a as Player)?.Swing(); Performed?.Invoke(a, tag, at); } };
        }
        return opts;
    }

    // When nothing can be done at the faced tile, a short reason, so the world never just ignores
    // you: "CHOP NEEDS AN AXE", "NO ROOM HERE", "HANDS FULL". Null when there's nothing to say.
    public static string Hint(IActor a, TileMap map, WorldObjectMap objects)
    {
        var (tx, ty) = a.FacedTile;
        var items = objects.GetAll(tx, ty);
        var thing = items.FirstOrDefault() ?? objects.Floor(tx, ty);
        if (thing != null)
        {
            var name = GameData.NameOf(thing.Type);
            var rule = GameData.Rules.FirstOrDefault(r => r.Target == name && r.Held != null && r.Held.StartsWith("#"));
            if (rule != null)
            {
                string tool = rule.Held[1..].ToUpperInvariant();
                return $"{rule.Verb} NEEDS {("AEIOU".Contains(tool[0]) ? "AN" : "A")} {tool}";
            }
            rule = GameData.Rules.FirstOrDefault(r => r.Target == name && r.Held == null);
            if (rule != null && a.Held != null) return $"{rule.Verb}: EMPTY HANDS";
            if (WorldObjectMap.CanPickUpBareHanded(thing.Type) && a.Held != null) return "HANDS FULL";
            return null;
        }
        if (a.Held is { } h && !map.IsSolid(tx, ty) && !GameData.Info(h.Type).Lays) return Occupied(tx, ty) ? "SOMEONE'S THERE" : "NO ROOM HERE";
        return null;
    }

    private static List<Option> Collect(IActor a, TileMap map, WorldObjectMap objects)
    {
        var opts = new List<Option>();
        if (objects == null) return opts;
        var (tx, ty) = a.FacedTile;
        var items = objects.GetAll(tx, ty);
        var floor = objects.Floor(tx, ty);

        if (a.Hitched is { } cart)
        {
            var (bx, by) = a.BehindTile;
            if (CanPut(map, objects, bx, by, cart.Type))
                opts.Add(new Option("UNHITCH", false, () => { objects.TryPlace(bx, by, cart); a.Hitched = null; }));
            return opts;
        }

        // Holding a kit: build its structure here, when the footprint fits.
        var plan = BuildSpot(a, map, objects);
        if (plan is { Why: null } fits) opts.Add(BuildOption(a, map, objects, fits));
        // House pieces: build a wall or roof, take one down, fit a door or window.
        Houses.Options(a, map, objects, tx, ty, opts);

        foreach (var o in items)
        {
            StationOptions(a, o, map, objects, tx, ty, opts);
            HolderOptions(a, o, map, objects, tx, ty, opts);
            PackOption(a, o, objects, tx, ty, opts);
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
        // Holding a stack and facing more of the same lying loose: gather it onto the stack.
        if (held is { } hs && GameData.Info(hs.Type).Stack > 1 && hs.Count < GameData.Info(hs.Type).Stack
            && items.FirstOrDefault(o => o.Type == hs.Type && o.Info.Pickup == "bare") is { } same)
        {
            opts.Add(new Option("STACK", false, () =>
            {
                int cap = GameData.Info(hs.Type).Stack, have = Math.Max(1, same.Count);
                int take = Math.Min(have, cap - a.Held.Value.Count);
                a.Held = new Stack(hs.Type, a.Held.Value.Count + take);
                if (take >= have) objects.Remove(tx, ty, same); else same.Count = have - take;
            }, "STACK:" + GameData.NameOf(hs.Type)));
        }
        // Each loose thing is its own PICK UP, named, the right-hand one first: E takes the right,
        // and with just two lying there Q takes the left (Player.QTakes) rather than cycling.
        if (held == null)
        {
            var free = items.Where(o => WorldObjectMap.CanPickUpBareHanded(o.Type) && o.Contents.Count == 0)
                .OrderByDescending(o => Side(o.Cells)).ToList();
            for (int i = 0; i < free.Count; i++)
            {
                var top = free[i];
                opts.Add(new Option($"PICK UP {GameData.Display(top.Type)}", false, () => { objects.Remove(tx, ty, top); a.Held = new Stack(top.Type, Math.Max(1, top.Count)); },
                    "PICK UP:" + GameData.NameOf(top.Type)) { QTakes = free.Count == 2 && i == 1 });
            }
        }
        // (Rail, pipe and the like can be set down as a stack too, not only laid.)
        if (held is { } h && CanPut(map, objects, tx, ty, h.Type))
        {
            var info = GameData.Info(h.Type);
            bool ok = info.Needs != "water" || NextToWater(map, tx, ty);
            if (ok)
                opts.Add(new Option(info.Needs == "water" ? "PLACE" : h.Type == WorldObjectType.Stairs ? "LAY STAIRS" : "DROP", false, () =>
                {
                    objects.TryPlace(tx, ty, new WorldObject(h.Type, info.Stack > 1 ? h.Count : 0) { Dir = a.Facing });
                    a.Held = null;
                }));
        }
        // Hands full, facing something you could pick up: put yours down in its place and take it
        // (after DROP, which sets yours down beside it when there's room; a second E then picks up).
        if (held is { } sw && items.Count > 0 && items[0] is var loose && loose.Type != sw.Type
            && WorldObjectMap.CanPickUpBareHanded(loose.Type) && loose.Contents.Count == 0
            && !map.IsSolid(tx, ty) && !Occupied(tx, ty) && objects.HasRoomInstead(tx, ty, loose, sw.Type))
        {
            opts.Add(new Option($"SWAP FOR {GameData.Display(loose.Type)}", false, () =>
            {
                var info = GameData.Info(sw.Type);
                objects.Remove(tx, ty, loose);
                objects.TryPlace(tx, ty, new WorldObject(sw.Type, info.Stack > 1 ? sw.Count : 0) { Dir = a.Facing });
                a.Held = new Stack(loose.Type, Math.Max(1, loose.Count));
            }, "PICK UP:" + GameData.NameOf(loose.Type)));
        }
        // A kit that won't go up here still says why (after DROP, so E still puts it down).
        if (plan is { Why: { } why } no)
            opts.Add(new Option(BuildLabel(no.Type), false, null, why));
        return opts;
    }

    // ------------------------------------------------------------------ big structures and kits

    // Where holding a kit would put up its structure: Type, the anchor (bottom-left) tile, and
    // Why it can't go there (null = it fits). The footprint always takes in the faced tile and
    // reaches away from the actor, centred across the facing when it can be, else shifted to fit.
    public sealed record BuildPlan(WorldObjectType Type, int X, int Y, string Why);

    public static BuildPlan BuildSpot(IActor a, TileMap map, WorldObjectMap objects)
    {
        if (objects == null || a.Held is not { } h || GameData.Info(h.Type).Builds is not { } type) return null;
        var info = GameData.Info(type);
        var (tx, ty) = a.FacedTile;
        var (sx, sy) = Automation.Step(a.Facing);
        var me = (tx - sx, ty - sy);
        bool across = sx == 0;                     // facing N/S: the footprint slides left-right
        // Ties (an even width) go to the footprint reaching right, or up: it grows from where you face.
        var tries = new List<(int X, int Y, float Off, int Shift)>();
        for (int ox = 0; ox < info.W; ox++)
            for (int oy = 0; oy < info.H; oy++)
            {
                int ax = tx - ox, ay = ty + oy;
                if (WorldObjectMap.Tiles(ax, ay, type).Contains(me)) continue;
                tries.Add((ax, ay, across ? Math.Abs(ox - (info.W - 1) / 2f) : Math.Abs(oy - (info.H - 1) / 2f), ox + oy));
            }
        BuildPlan first = null;
        foreach (var (ax, ay, _, _) in tries.OrderBy(t => t.Off).ThenBy(t => t.Shift))
        {
            var plan = new BuildPlan(type, ax, ay, WhyNot(map, objects, ax, ay, type));
            if (plan.Why == null) return plan;
            first ??= plan;
        }
        return first;
    }

    private static string WhyNot(TileMap map, WorldObjectMap objects, int ax, int ay, WorldObjectType type)
    {
        var info = GameData.Info(type);
        foreach (var (x, y) in WorldObjectMap.Tiles(ax, ay, type))
        {
            if (Occupied(x, y)) return "SOMEONE'S THERE";
            if (map.IsSolid(x, y) || objects.GetAll(x, y).Count > 0 || objects.Floor(x, y) is { } f && (f.Info.Lays || f.Info.Field))
                return $"NEEDS {info.W}x{info.H} CLEAR";
        }
        if (info.Needs == "water" && !WorldObjectMap.Around(ax, ay, type).Any(p => IsWater(map, p.X, p.Y)))
            return "NEEDS WATER BESIDE IT";
        return null;
    }

    private static string BuildLabel(WorldObjectType t) => (GameData.Info(t).Kit is { } k ? GameData.Info(k).BuildVerb : "BUILD") + " " + GameData.Display(t);

    private static Option BuildOption(IActor a, TileMap map, WorldObjectMap objects, BuildPlan p) =>
        new(BuildLabel(p.Type), true, () =>
        {
            // Grass and stubble under it are flattened; it goes up facing the way you faced.
            foreach (var (x, y) in WorldObjectMap.Tiles(p.X, p.Y, p.Type))
                if (objects.Floor(x, y) is { } f && f.Info.Natural) objects.SetFloor(x, y, null);
            objects.TryPlace(p.X, p.Y, new WorldObject(p.Type) { Dir = a.Facing, Hop = WorldObject.HopTime });
            a.Held = null;
            Spawned?.Invoke(p.Type, 1, p.X, p.Y);
        }, $"{GameData.Info(GameData.Info(p.Type).Kit ?? p.Type).BuildVerb}:{GameData.NameOf(p.Type)}");

    // A big structure folds back into its kit, held E with empty hands, once nothing's left in it
    // (water poured into a vat just spills).
    private static void PackOption(IActor a, WorldObject o, WorldObjectMap objects, int tx, int ty, List<Option> opts)
    {
        if (o.Info.Kit is not { } kit || a.Held != null) return;
        var at = objects.AnchorOf(o) ?? (tx, ty);
        string why = Busy(o, at) ?? (o.Contents.Any(c => c.Type != WorldObjectType.Water) ? "EMPTY IT FIRST" : null);
        if (why != null) { opts.Add(new Option("PACK UP", false, null, why)); return; }
        opts.Add(new Option("PACK UP", true, () => { objects.Remove(tx, ty, o); a.Held = new Stack(kit); }, "PACK UP:" + GameData.NameOf(o.Type)));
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
            // A full jug or skin pours its water in and stays in your hand, emptier.
            if (GameData.Info(h.Type).Gives is { } gives && Need(o, rec, gives) > 0)
                opts.Add(new Option($"POUR {GameData.Display(gives)}", false, () =>
                {
                    a.Held = Emptier(h);
                    Receive(o, gives, 1, map, objects, tx, ty);
                }, "POUR:" + GameData.NameOf(gives)));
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
                    opts.Add(new Option($"SWITCH TO {list[idx].Name}", false, () => o.RecipeIndex = idx));
                    break;
                }
            return;
        }
        if (o.Contents.Count == 0)
        {
            if (list.Count > 1)
                opts.Add(new Option($"SWITCH TO {list[(o.RecipeIndex + 1) % list.Count].Name}", false,
                    () => o.RecipeIndex = (o.RecipeIndex + 1) % list.Count));
            if (list.Count > 2)
            {
                int back = (o.RecipeIndex % list.Count + list.Count - 1) % list.Count;
                opts.Add(new Option($"BACK TO {list[back].Name}", false, () => o.RecipeIndex = back));
            }
            if (o.Info.Pickup == "hold_when_empty")
                opts.Add(new Option("LIFT", true, () => { objects.Remove(tx, ty, o); a.Held = new Stack(o.Type, 1); }));
        }
        else if (o.Contents.LastOrDefault(c => GameData.Info(c.Type).Gives == null && c.Type != WorldObjectType.Water) is { Count: > 0 } last)
        {
            // Water poured in stays in (it isn't a thing to carry); anything else comes back out.
            int take = Math.Min(last.Count, GameData.Info(last.Type).Stack);
            opts.Add(new Option($"TAKE {GameData.Display(last.Type)}", false, () =>
            {
                o.RemoveCount(last.Type, take);
                a.Held = new Stack(last.Type, take);
            }));
        }
    }

    // One use taken from a container stack: a skin of 3 becomes 2; the last use leaves it empty.
    public static Stack? Emptier(Stack h)
    {
        var info = GameData.Info(h.Type);
        if (h.Count > 1) return new Stack(h.Type, h.Count - 1);
        return info.Emptied is { } e ? new Stack(e) : null;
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
            if (!Complete(o, rec) || !Powered(objects, x, y, o.Type)) { o.Timer = 0; continue; }
            o.Timer += dt;
            if (o.Timer < rec.Powered) continue;
            o.Timer = 0;
            Finish(o, rec, map, objects, x, y);
        }
    }

    // Beside a working power source, or beside a shaft that carries power from one. (x, y) is the
    // machine's anchor; anywhere along a big machine's sides counts.
    public static bool Powered(WorldObjectMap objects, int x, int y, WorldObjectType? type = null)
    {
        var self = type is { } t ? objects.GetAll(x, y).FirstOrDefault(o => o.Type == t) : null;
        foreach (var (nx, ny) in type is { } tt ? WorldObjectMap.Around(x, y, tt) : Neighbours.Select(d => (x + d.Item1, y + d.Item2)))
        {
            if (Networks.LiveShafts.Contains((nx, ny))) return true;
            foreach (var n in objects.GetAll(nx, ny))
                if (n != self && Networks.IsSource(n)) return true;
        }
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
        if (info.Fuel is { } fuel && h.Type != fuel) return false;      // an engine takes only its fuel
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
            opts.Add(new Option(info.Light ? "LEAD" : "HITCH", true, () => { objects.Remove(tx, ty, o); a.Hitched = o; }));
        if (o.Contents.Count == 0 && info.Pickup == "hold_when_empty")
            opts.Add(new Option("LIFT", true, () => { objects.Remove(tx, ty, o); a.Held = new Stack(o.Type, 1); }));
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
                    if (items.Count > 0 || map.IsSolid(tx, ty) || Occupied(tx, ty)) return;
                    if (rule.TargetAfter != null && rule.TargetAfter != "keep" && GameData.Info(GameData.Parse(rule.TargetAfter)).IsFloor && floor != null) return;
                    break;
                case "@water":
                    if (items.Count > 0 || !IsWater(map, tx, ty)) return;
                    break;
                case "@grass":
                    if (items.Count > 0 || floor != null || map.IsSolid(tx, ty) || map.Terrain.Get(tx, ty) != 0) return;
                    break;
                case "@cliff":                  // a cliff face, faced from below (where stone is quarried)
                    if (!map.IsCliffFace(tx, ty) || a.Facing != Direction.North) return;
                    break;
                case "@shore":                  // bare sand at the water's edge (where clay is dug)
                    if (items.Count > 0 || floor != null || !IsShore(map, tx, ty)) return;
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
        // Refilling something already full does nothing: don't offer it.
        if (rule.HeldCount > 1 && held is { } full && rule.HeldAfter == GameData.NameOf(full.Type) && full.Count >= rule.HeldCount) return;

        var tgt = target;
        bool tgtFloor = targetIsFloor;
        string tag = $"{rule.Verb}:{(rule.Name != null ? rule.Name : rule.Target.TrimStart('@'))}";
        int hits = HitsFor(rule, held);
        if (hits > 1 && tgt != null)
        {
            // Heavy work takes several swings: each press is one hit; the last one does the job.
            opts.Add(new Option(rule.Label, false, () =>
            {
                tgt.Hits++;
                tgt.Shake = 0.15f;
                Hit?.Invoke(tgt.Type, tx, ty);
                if (tgt.Hits < hits) return;
                tgt.Hits = 0;
                Apply(a, rule, map, objects, tx, ty, tgt, tgtFloor);
            }, tgt.Hits + 1 < hits ? "SWING:" + tag : tag, tgt.Hits, hits));
            return;
        }
        opts.Add(new Option(rule.Label, rule.Hold, () => Apply(a, rule, map, objects, tx, ty, tgt, tgtFloor), tag));
    }

    private static void Apply(IActor a, Rule rule, TileMap map, WorldObjectMap objects, int tx, int ty, WorldObject target, bool targetIsFloor)
    {
        var heldBefore = a.Held;

        if (rule.Cost > 0)
            a.Held = heldBefore.Value.Count - rule.Cost > 0 ? new Stack(heldBefore.Value.Type, heldBefore.Value.Count - rule.Cost)
                   : GameData.Info(heldBefore.Value.Type).Emptied is { } emptied ? new Stack(emptied) : null;
        else if (rule.HeldChanges)
            a.Held = rule.HeldAfter == null ? null : new Stack(GameData.Parse(rule.HeldAfter), rule.HeldCount);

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
                    if (--target.Count <= 0 && target.Info.Spent is { } spent) { target.Was = target.Type; target.Type = spent; target.Count = 0; target.Timer = 0; }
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
            for (int i = 0; i < rule.SpawnCount; i++) Spawn(map, objects, tx, ty, GameData.Parse(rule.Spawn), 1, a.Facing);
        if (rule.Spawn2 != null) Spawn(map, objects, tx, ty, GameData.Parse(rule.Spawn2), 1, a.Facing);
        if (rule.Heal > 0) a.Heal(rule.Heal);
    }

    private static void Remove(WorldObjectMap objects, int x, int y, WorldObject o, bool floor)
    {
        if (floor) objects.SetFloor(x, y, null);
        else objects.Remove(x, y, o);
    }

    // ------------------------------------------------------------------ helpers

    private static readonly (int, int)[] Neighbours = { (0, 1), (1, 0), (0, -1), (-1, 0) };
    // The next ring out (diagonals, then two away), tried for a bare tile before doubling up.
    private static readonly (int, int)[] Ring2 = { (1, 1), (-1, 1), (1, -1), (-1, -1), (0, 2), (2, 0), (0, -2), (-2, 0) };

    // A neighbour whose belt runs away from (x, y): outputs go there first, so a station feeds a belt.
    private static bool LeadsAway(WorldObjectMap objects, int x, int y, (int, int) d)
    {
        var f = objects.Floor(x + d.Item1, y + d.Item2);
        return f != null && f.Info.Moves > 0 && Automation.Step(f.Dir) == d;
    }

    public static bool IsWater(TileMap map, int x, int y) =>
        map.Terrain != null && map.Terrain.Get(x, y) is int m && m > 0 && QuarterTerrain.Materials[m - 1].Name.Equals("water", StringComparison.OrdinalIgnoreCase);

    // Whether something solid at (x, y) would split the open ground around it: its open sides can
    // no longer all reach each other nearby (within a few tiles) without passing through it.
    public static bool Splits(TileMap map, WorldObjectMap objects, int x, int y, int r = 6)
    {
        bool Open(int ax, int ay) => (ax, ay) != (x, y) && !map.IsSolid(ax, ay) && !objects.IsSolid(ax, ay);
        var sides = Neighbours.Select(d => (x + d.Item1, y + d.Item2)).Where(c => Open(c.Item1, c.Item2)).ToList();
        if (sides.Count <= 1) return false;
        var seen = new HashSet<(int, int)> { sides[0] };
        var q = new Queue<(int, int)>(seen);
        while (q.Count > 0)
        {
            var (cx, cy) = q.Dequeue();
            foreach (var d in Neighbours)
            {
                var n = (cx + d.Item1, cy + d.Item2);
                if (Math.Abs(n.Item1 - x) > r || Math.Abs(n.Item2 - y) > r || seen.Contains(n) || !Open(n.Item1, n.Item2)) continue;
                seen.Add(n); q.Enqueue(n);
            }
        }
        return sides.Any(c => !seen.Contains(c));
    }

    // Whether something solid at (x, y) would cut the player off from any ground they can reach now
    // (a log fallen across a pass, a tree grown back in the only gap). Falls back to the local test
    // when there's no player to measure from.
    // standing: something already stands there (a beast) -- would it cut anyone off if it stayed?
    public static bool CutsOff(TileMap map, WorldObjectMap objects, int x, int y, bool standing = false)
    {
        if (Automation.PlayerTile?.Invoke() is not { } from) return !standing && Splits(map, objects, x, y);
        if (from.X == x && from.Y == y) return !standing;
        // Cheap first: if its open sides join up close by, it can't cut anything off.
        if (!Splits(map, objects, x, y, 3)) return false;
        // Beasts move on: ground behind one still counts as ground the player can get to.
        bool Open(int ax, int ay) => (standing && ax == x && ay == y) || !map.IsSolid(ax, ay) && !objects.IsSolidStill(ax, ay);
        if (!Open(x, y)) return false;
        int Reach(bool block)
        {
            var seen = new HashSet<(int, int)> { (from.X, from.Y) };
            var q = new Queue<(int, int)>(seen);
            while (q.Count > 0)
            {
                var (cx, cy) = q.Dequeue();
                foreach (var d in Neighbours)
                {
                    var n = (cx + d.Item1, cy + d.Item2);
                    if (seen.Contains(n) || (block && n == (x, y)) || !Open(n.Item1, n.Item2)) continue;
                    seen.Add(n); q.Enqueue(n);
                }
            }
            return block ? seen.Count : seen.Contains((x, y)) ? seen.Count - 1 : -1;
        }
        int before = Reach(false);
        return before >= 0 && Reach(true) < before;
    }

    // Swings a job takes with this tool in hand: a better edge (steel) takes fewer, never under one.
    public static int HitsFor(Rule rule, Stack? held) =>
        Math.Max(1, rule.Hits - (held is { } h ? GameData.Info(h.Type).Edge : 0));

    public static bool IsShore(TileMap map, int x, int y) =>
        map.Terrain != null && map.Terrain.Get(x, y) is int m && m > 0 && QuarterTerrain.Materials[m - 1].Name == "SAND" && NextToWater(map, x, y);

    public static bool NextToWater(TileMap map, int x, int y) => Neighbours.Any(d => IsWater(map, x + d.Item1, y + d.Item2));

    // Puts new things down: on the tile itself when there's room (a station's output, a yield on
    // an empty tile), otherwise in the first clear neighbour. A stackable output is one stack.
    public static void Spawn(TileMap map, WorldObjectMap objects, int tx, int ty, WorldObjectType type, int count, Direction? away = null)
    {
        // Always an item, never floor: crafted rail or belts arrive as a stack to carry and lay.
        var info = GameData.Info(type);
        int pieces = info.Stack > 1 ? 1 : count;
        int each = info.Stack > 1 ? count : 0;
        // Out of a big structure: anywhere along its sides, a belt leading away first.
        List<(int, int)> bigCells = null;
        if (objects.GetAll(tx, ty).FirstOrDefault(o => o.Info.IsBig) is { } big && objects.AnchorOf(big) is { } an)
        {
            var foot = WorldObjectMap.Tiles(an.X, an.Y, big.Type).ToHashSet();
            var ring = WorldObjectMap.Around(an.X, an.Y, big.Type).ToList();
            bool Away((int X, int Y) c) => objects.Floor(c.X, c.Y) is { } f && f.Info.Moves > 0
                && !foot.Contains((c.X + Automation.Step(f.Dir).Item1, c.Y + Automation.Step(f.Dir).Item2));
            bigCells = ring.OrderByDescending(Away).ThenBy(c => Math.Abs(c.X - tx) + Math.Abs(c.Y - ty))
                .Concat(ring.SelectMany(c => Neighbours.Select(d => (c.X + d.Item1, c.Y + d.Item2))).Where(c => !foot.Contains(c)))
                .Distinct().Select(c => (c.Item1 - tx, c.Item2 - ty)).ToList();
        }
        for (int p = 0; p < pieces; p++)
        {
            // A felled tree falls away from whoever felled it; station output prefers a belt
            // leading away; otherwise the first clear side.
            var order = Neighbours.OrderByDescending(d => LeadsAway(objects, tx, ty, d))
                .ThenByDescending(d => away is { } ad && Automation.Step(ad) == d)
                .ThenBy(d => away is { } ad2 && Automation.Step(ad2) == (-d.Item1, -d.Item2))
                .Concat(Ring2);
            // Pass 0 wants a bare tile (one thing per tile reads cleanly); pass 1 takes any room left.
            bool placed = false;
            var cells = bigCells ?? order.Prepend((0, 0)).ToList();
            // A station's blocking output (a kiln, a cart, a kit) never closes off a station or a
            // holder beside where it lands: it goes further out rather than leave one of them with
            // fewer than two open sides to walk up to.
            bool fromStation = info.Blocking && objects.GetAll(tx, ty).Any(o => o.Info.Station != null || o.Info.Holder > 0);
            // ...and a station or holder put out (a workbench off the table) gets open sides of its own.
            bool isStation = info.Station != null || info.Holder > 0;
            int OpenSides(int bx, int by) => Neighbours.Count(e => !map.IsSolid(bx + e.Item1, by + e.Item2) && !objects.IsSolid(bx + e.Item1, by + e.Item2));
            bool Hems(int bx, int by, int keep) => Neighbours.Any(d =>
            {
                int sx = bx + d.Item1, sy = by + d.Item2;
                if (!objects.GetAll(sx, sy).Any(o => !o.Info.IsBig && (o.Info.Station != null || o.Info.Holder > 0))) return false;
                return Neighbours.Count(e => (sx + e.Item1, sy + e.Item2) != (bx, by)
                    && !map.IsSolid(sx + e.Item1, sy + e.Item2) && !objects.IsSolid(sx + e.Item1, sy + e.Item2)) < keep;
            });
            // Passes: 0 a bare tile that hems nothing in, 1 any room that hems nothing in, 2 further
            // out (up to six tiles) where it takes no station's last open side and cuts nobody off,
            // 3 anywhere at all. A finished thing is
            // never lost for want of room, and never walls the player in if there's any other way.
            var further = new List<(int, int)>();
            for (int r = 3; r <= 6; r++)
                for (int ddy = -r; ddy <= r; ddy++)
                    for (int ddx = -r; ddx <= r; ddx++)
                        if (Math.Max(Math.Abs(ddx), Math.Abs(ddy)) == r) further.Add((ddx, ddy));
            for (int pass = 0; pass < 4 && !placed; pass++)
            foreach (var (dx, dy) in pass >= 2 ? cells.Concat(further) : cells)
            {
                int nx = tx + dx, ny = ty + dy;
                if (map.IsSolid(nx, ny) || Occupied(nx, ny)) continue;
                if (dx == 0 && dy == 0 && info.Blocking) continue;
                if (pass < 2 && fromStation && (Hems(nx, ny, 2) || isStation && OpenSides(nx, ny) < 2)) continue;
                if (pass == 2 && fromStation && (Hems(nx, ny, 1) || isStation && OpenSides(nx, ny) < 1)) continue;
                if (pass < 3 && info.Blocking && CutsOff(map, objects, nx, ny)) continue;
                if (pass == 0 && objects.GetAll(nx, ny).Count > 0) continue;
                var w = new WorldObject(type, each) { Hop = WorldObject.HopTime };
                if (!objects.TryPlace(nx, ny, w)) continue;
                w.Slide = new Microsoft.Xna.Framework.Vector2(-dx, -dy) * TileMap.TileSize;
                Spawned?.Invoke(type, Math.Max(1, each), nx, ny);
                placed = true;
                break;
            }
        }
    }
}
