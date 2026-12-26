using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using TileGame.Entities;
using TileGame.UI;
using TileGame.World;

namespace TileGame.Dev;

// NP_SCRIPT=play: plays the whole game, every goal from a stick to a blast furnace, on a generated
// world (NP_SEED picks it), through the real controls. Nothing is placed for it and nothing is
// hand-routed for one map: it reads how to make each thing from Content/data/game.json (the rules
// table and the station plans), finds what it needs on foot, opens the thicket and the rockfall
// when the next thing lies past them, and picks building sites as it goes. So a run tests the
// data as well as the world: a thing nothing can make, a goal with no way to it, or a world that
// hides a key behind its own lock shows up as a stuck goal.
//
//   cd TileGame && NP_SCRIPT=play NP_SEED=3 NP_FAST=1 dotnet run          # about a minute
//
// It prints each goal as it is met, with the game time, and a summary at the end ("play: ..." on
// stderr); with NP_RECORD it makes a video of the run.
public sealed class Playthrough : ScriptBot
{
    private readonly Goals _goals;
    public Playthrough(Func<SceneState> scene, Player player, Func<double> time, Goals goals) : base(scene, player, time)
    {
        _goals = goals;
        // NP_WATCH="x,y": say whenever something is done at or appears on that tile, and by whom.
        // NP_WATCH="x,y[,r]": say whenever something is done at or appears within r tiles of it.
        if (Environment.GetEnvironmentVariable("NP_WATCH")?.Split(',') is { Length: >= 2 } ws)
        {
            var w = (X: int.Parse(ws[0]), Y: int.Parse(ws[1]));
            int r = ws.Length > 2 ? int.Parse(ws[2]) : 0;
            bool Near((int X, int Y) at) => Math.Abs(at.X - w.X) <= r && Math.Abs(at.Y - w.Y) <= r;
            Interactions.Performed += (a, tag, at) => { if (Near(at)) Console.Error.WriteLine($"watch: {(a == player ? "player" : "villager")} {tag} at {at} (t={_clock:0}s, player at {Me})"); };
            Interactions.Spawned += (t, n, x, y) => { if (Near((x, y))) Console.Error.WriteLine($"watch: {t} appeared at ({x},{y}) (t={_clock:0}s, player at {Me})"); };
        }
    }
    protected override string Tag => "play";

    private Point _home;
    private double _waited;
    private readonly HashSet<WorldObjectType> _traced = new();
    private bool _rescuing;
    private readonly HashSet<WorldObjectType> _making = new();
    public string Stuck { get; private set; }

    public IEnumerable<string> Run() => Story().TakeWhile(_ => _warnings < 80 && Stuck == null).Append("end");

    private IEnumerable<string> Story()
    {
        yield return "wait 0.3";
        _home = Me;
        int tries = 0, last = -1;
        while (_goals.Current is { } g)
        {
            int idx = _goals.Index;
            tries = idx == last ? tries + 1 : 0;
            last = idx;
            if (tries >= 6) { Stuck = g.Title; Warn($"STUCK at goal {idx + 1}: {g.Title}"); yield break; }
            yield return $"caption {idx + 1}/{Goals.All.Length} {g.Title}";
            foreach (var l in Achieve(g.Title)) yield return l;
            for (int i = 0; i < 4 && _goals.Index == idx; i++) yield return "wait 0.5";
            if (_goals.Index == idx) foreach (var l in Rescue()) yield return l;
        }
        yield return "caption ALL GOALS MET";
        foreach (var l in Finale()) yield return l;
    }

    private IEnumerable<string> Achieve(string goal) => goal switch
    {
        "PICK UP A STICK" => Take(WorldObjectType.Stick),
        "CHOP DOWN A TREE" => Work(WorldObjectType.Tree),
        "SPLIT THE LOG" => Split(),
        "BREAK A BOULDER" => Work(WorldObjectType.Boulder),
        "PLANT SEEDS" => PlantSeeds(),
        "HARVEST GRAIN" => Hold(WorldObjectType.Wheat, 1),
        "HALTER A BEAST" => Halter(),
        "HUNT A BEAST" => Hunt(),
        "RECRUIT A VILLAGER" => Recruit(),
        "PUT THEM TO WORK" => Employ(),
        "MOVE A BUILDING" => MoveBuilding(),
        "BUILD A HOUSE" => BuildHouse(),
        "LAY A RAILWAY" => Railway(),
        "PIPE WATER" => PipeWater(),
        "LAY A BELT" => Lay(WorldObjectType.Belt, 3),
        "FIRE IT UP" => FireEngine(),
        "RUN A SHAFT" => Shafts(),
        _ => TypeNamed(goal) is { } t ? Ensure(t) : Unknown(goal),
    };

    // "BUILD A STORAGE SHED" -> StorageShed: goals that only need a thing to exist name it.
    private static readonly Dictionary<string, WorldObjectType> Named = new()
    {
        ["MAKE A CRUDE AXE"] = WorldObjectType.CrudeAxe, ["BUILD A TABLE"] = WorldObjectType.Table,
        ["MAKE A STONE HAMMER"] = WorldObjectType.StoneHammer, ["GATHER FIBER"] = WorldObjectType.Fiber,
        ["TWIST SOME ROPE"] = WorldObjectType.Rope, ["MAKE A HOE"] = WorldObjectType.Hoe,
        ["BUILD A KILN"] = WorldObjectType.Kiln, ["SMELT COPPER"] = WorldObjectType.CopperIngot,
        ["BUILD A CART"] = WorldObjectType.Cart, ["TAN SOME LEATHER"] = WorldObjectType.Leather,
        ["WEAVE CLOTH"] = WorldObjectType.Cloth, ["PITCH A HUT"] = WorldObjectType.Hut,
        ["BUILD A FORGE"] = WorldObjectType.Forge, ["CAST BRONZE"] = WorldObjectType.BronzeIngot,
        ["FORGE A BRONZE PICK"] = WorldObjectType.BronzePick, ["BUILD A STORAGE SHED"] = WorldObjectType.StorageShed,
        ["BUILD A WATER WHEEL"] = WorldObjectType.WaterWheel, ["BUILD A SAWMILL"] = WorldObjectType.Sawmill,
        ["MINE COAL"] = WorldObjectType.Coal, ["SMELT IRON"] = WorldObjectType.IronIngot,
        ["MAKE STEEL"] = WorldObjectType.SteelIngot, ["BUILD A STEAM ENGINE"] = WorldObjectType.SteamEngine,
        ["BUILD A BLAST FURNACE"] = WorldObjectType.BlastFurnace,
    };
    private static WorldObjectType? TypeNamed(string goal) => Named.TryGetValue(goal, out var t) ? t : null;

    private IEnumerable<string> Unknown(string goal) { Warn($"no plan for goal '{goal}'"); yield return "wait 0.5"; }

    // ------------------------------------------------------------------ getting things

    // A thing exists somewhere (in the world or in hand): goals that only need to have seen it.
    private IEnumerable<string> Ensure(WorldObjectType t)
    {
        if (Exists(t)) yield break;
        foreach (var l in Produce(t)) yield return l;
    }

    private bool Exists(WorldObjectType t) => Held == t || Obj.AllObjects().Any(p => p.Obj.Type == t) || Obj.AllFloor().Any(p => p.Obj.Type == t);

    protected override IEnumerable<string> Hold(WorldObjectType t, int n)
    {
        for (int guard = 0; guard < 30; guard++)
        {
            if (Held == t && HeldCount >= n) yield break;
            var info = GameData.Info(t);
            if (Held == t && info.Stack > 1 && Loose(t) is { } more)
            {
                foreach (var l in Use(more, "STACK")) yield return l;
                continue;
            }
            if (Held == t && info.Stack > 1 && StoredIn(t) is { } shelf)
            {
                foreach (var l in Use(shelf, "UNLOAD")) yield return l;
                continue;
            }
            if (Held != t && Held != null) foreach (var l in Drop()) yield return l;
            if (Held != t && Loose(t) is { } loose)
            {
                foreach (var l in Use(loose, "PICK UP " + GameData.Display(t))) yield return l;
                continue;
            }
            if (Held != t && Buried(t) is { } under)
            {
                // Under something else on its tile: move what's on top, then it's loose.
                foreach (var l in Use(under, "PICK UP")) yield return l;
                foreach (var l in Drop()) yield return l;
                continue;
            }
            if (Held != t && StoredIn(t) is { } store)
            {
                foreach (var l in Use(store, store == StationHolding(t) ? "TAKE" : "UNLOAD")) yield return l;
                continue;
            }
            // Making one would need what's being made right now (a bronze pick to mine the tin for
            // the bronze): give up on it here, the caller has other ways.
            if (Plans(t).Any() && !Rules(t).Any() && Plans(t).All(p => p.Rec.In.Any(i => _making.Contains(i.Type)))) yield break;
            // Not enough about: put down what's in hand (it'll be stacked back on) and make more.
            if (Held != null) foreach (var l in Drop()) yield return l;
            int before = Count(t);
            foreach (var l in Produce(t)) yield return l;
            if (Count(t) <= before && Held != t) { Warn($"making {t} made none"); yield return "wait 0.3"; }
        }
        Warn($"gave up getting {n} {t} (holding {Held} x{HeldCount})");
    }

    // The nearest loose one of a type that can be picked up bare-handed.
    private Point? Loose(WorldObjectType t) =>
        GameData.Info(t).Pickup != "bare" ? null :
        Nearest(p => Obj.GetAll(p.X, p.Y).FirstOrDefault() is { } o && o.Type == t && o.Contents.Count == 0);

    // One lying under something else on the same tile (only the top thing can be picked up).
    private Point? Buried(WorldObjectType t) =>
        GameData.Info(t).Pickup != "bare" ? null :
        Nearest(p => Obj.GetAll(p.X, p.Y) is { Count: > 1 } all && all[0].Type != t && all.Skip(1).Any(o => o.Type == t && o.Contents.Count == 0)
            && WorldObjectMap.CanPickUpBareHanded(all[0].Type) && all[0].Contents.Count == 0);

    // A shed or cart holding some (UNLOAD takes the last bay, so only when that's the one).
    private Point? StoredIn(WorldObjectType t) =>
        Nearest(p => Obj.GetAll(p.X, p.Y).Any(o => o.Info.Holder > 0 && o.Info.Fuel == null && o.Contents.Count > 0 && o.Contents[^1].Type == t))
        ?? StationHolding(t);

    // A station's finished output sitting in it (when the station keeps it).
    private Point? StationHolding(WorldObjectType t) =>
        Nearest(p => Obj.GetAll(p.X, p.Y).Any(o => o.Info.Station != null && o.Contents.Count > 0 && o.Contents[^1].Type == t
            && Interactions.CurrentRecipe(o) is { } r && !r.In.Any(i => i.Type == t)));

    // How to make a thing, from the data: a rule that leaves it in your hand (COMBINE, TWIST,
    // FILL), one that drops it (CHOP a tree for a log, MINE a vein), one that turns a target into
    // it (CHOP a log into boards), a station plan, or a kit for a big structure.
    private IEnumerable<string> Produce(WorldObjectType t)
    {
        if (!_making.Add(t))
        {
            Warn($"needs itself to make {t}" + (Environment.GetEnvironmentVariable("NP_TRACE_BLOCK") == "1" ? $" (making {string.Join(" > ", _making)})" : ""));
            // Usually a tool lies cut off somewhere: cut a way through to it before giving up.
            if (!_rescuing)
            {
                _rescuing = true;
                try { foreach (var l in Rescue()) yield return l; }
                finally { _rescuing = false; }
            }
            if (Environment.GetEnvironmentVariable("NP_TRACE_BLOCK") == "1")
                Console.Error.WriteLine("   where: " + string.Join(" ", Obj.AllObjects().Where(p => p.Obj.Type == t || p.Obj.Contents.Any(c => c.Type == t)).Select(p => $"({p.X},{p.Y}) {p.Obj.Type} top={Obj.GetAll(p.X, p.Y)[0].Type}"))
                    + " | villagers: " + string.Join(",", Folk.Select(v => v.Held?.Type.ToString() ?? "-"))
                    + " | hammers: " + string.Join(" ", Obj.AllObjects().Where(p => p.Obj.Info.Has("hammer") || p.Obj.Contents.Any(c => GameData.Info(c.Type).Has("hammer")))
                        .Select(p => $"({p.X},{p.Y}) {p.Obj.Type} reach={Reach().ContainsKey(new Point(p.X, p.Y)) || Dirs.Any(k => Reach().ContainsKey(new Point(p.X, p.Y) + k))}"))
                    + $" held={_p.Held?.Type}");
            if (Environment.GetEnvironmentVariable("NP_TRACE_BLOCK") == "1" && _traced.Add(t))
                foreach (var w in Obj.AllObjects().Where(p => p.Obj.Info.Has("hammer")).Take(1)) TraceMap(new Point(w.X, w.Y));
            yield return "wait 0.2"; yield break;
        }
        try
        {
            var info = GameData.Info(t);
            if (info.Kit != null) { foreach (var l in Raise(t)) yield return l; yield break; }
            var rule = Rules(t).FirstOrDefault();
            if (rule != null) { foreach (var l in Apply(rule)) yield return l; yield break; }
            var plan = Plans(t).FirstOrDefault();
            if (plan.Rec != null) { foreach (var l in Craft(plan.Station, plan.Rec)) yield return l; yield break; }
            Warn($"nothing in game.json makes {t}");
            yield return "wait 0.3";
        }
        finally { _making.Remove(t); }
    }

    private IEnumerable<Rule> Rules(WorldObjectType t)
    {
        string n = GameData.NameOf(t);
        // Best first: needs nothing we lack (empty hands or a tool we have), and a target in reach.
        return GameData.Rules
            .Where(r => (r.HeldAfter == n || r.Spawn == n || r.Spawn2 == n || r.TargetAfter == n) && r.Held != n)
            .Where(r => !(r.Target == "beast"))                                    // hunting is its own goal
            // not by emptying a full one (watering with a jug of water gives back the jug)
            .Where(r => r.Held == null || r.Held[0] == '#' || GameData.Info(GameData.Parse(r.Held)).Emptied != t)
            .OrderBy(r => TargetCost(r.Target))
            .ThenBy(r => (r.HeldAfter == n || r.TargetAfter == n || r.Spawn == n) ? 0 : 1)
            .ThenBy(r => HaveFor(r.Held) ? 0 : 1);
    }

    // 0: there's one to work on; 1: a loose thing we'd have to make first; 2: none in reach.
    private int TargetCost(string target)
    {
        if (target == null || target[0] == '@') return 0;
        var t = GameData.Parse(target);
        if (Target(t) != null) return 0;
        var info = GameData.Info(t);
        return info.Natural && info.Pickup == "never" || info.IsFloor ? 2 : 1;
    }

    private bool HaveFor(string held) =>
        held == null || (held[0] == '#' ? Tools(held[1..]).Any(Exists) : Exists(GameData.Parse(held)));

    private IEnumerable<(string Station, Recipe Rec)> Plans(WorldObjectType t) =>
        GameData.Stations.SelectMany(s => s.Value.Where(r => r.Out == t).Select(r => (s.Key, r)))
            .OrderBy(p => StationAt(p.Key) != null ? 0 : 1)
            .ThenBy(p => p.r.Powered > 0 ? 1 : 0)
            .Select(p => (p.Key, p.r));

    // Plays one rule: the target first (a loose thing it needs is made and left on the ground),
    // then the right thing in hand, then the verb, as many swings as it takes.
    private IEnumerable<string> Apply(Rule r)
    {
        Point? at = null;
        WorldObjectType? tt = r.Target != null && r.Target[0] != '@' ? GameData.Parse(r.Target) : null;
        if (tt is { } want)
        {
            for (int k = 0; k < 3 && Target(want) == null; k++)
            {
                if (GameData.Info(want).Natural && GameData.Info(want).Pickup == "never" || GameData.Info(want).IsFloor)
                {
                    // past a thicket or a rockfall, as many as stand between
                    for (int g = 0; g < 6 && Target(want) == null && (Target(WorldObjectType.Thicket) ?? Target(WorldObjectType.Rockfall)) != null; g++)
                        foreach (var l in OpenWay()) yield return l;
                    // All worked out: spent veins seep back into ore, given time.
                    if (Target(want) == null && Obj.AllObjects().Any(p => p.Obj.Was == want))
                    {
                        double from = _clock;
                        while (Target(want) == null && _clock - from < 200) yield return "wait 2";
                        _waited += _clock - from;
                        Console.Error.WriteLine($"play: waited {_clock - from:0}s for {want} to come back");
                    }
                    if (Target(want) == null)
                    {
                        // Grown over or a beast in the way: cut, break or hunt a way through.
                        var behind = Obj.AllObjects().Where(p => p.Obj.Type == want).Select(p => new Point(p.X, p.Y))
                            .OrderBy(p => Dist(p, Me)).Take(4).FirstOrDefault(p => ObstaclesTo(p) is { Count: > 0 and <= 8 });
                        if (behind != default)
                            foreach (var l in Unblock(behind)) yield return l;
                    }
                    if (Target(want) == null)
                    {
                        Warn($"no {want} anywhere I can get to");
                        if (Environment.GetEnvironmentVariable("NP_TRACE_BLOCK") == "1" && _traced.Add(want))
                            foreach (var w in Obj.AllObjects().Where(p => p.Obj.Type == want).OrderBy(p => Dist(new Point(p.X, p.Y), Me)).Take(1)) TraceWay(new Point(w.X, w.Y));
                        yield break;
                    }
                }
                else
                {
                    foreach (var l in Hold(want, 1)) yield return l;       // make one, and put it down
                    foreach (var l in Drop()) yield return l;
                }
            }
        }
        // In hand: empty, a tool with the tag, or the named thing (as many as it costs).
        if (r.Held == null) foreach (var l in Drop()) yield return l;
        else if (r.Held[0] == '#') foreach (var l in HoldTool(r.Held[1..])) yield return l;
        else foreach (var l in Hold(GameData.Parse(r.Held), Math.Max(1, r.Cost))) yield return l;

        switch (r.Target)
        {
            case "@any":
                yield return $"act {r.Label.Replace(' ', '_')}";
                yield break;
            case "@water": at = Nearest(p => Interactions.IsWater(Map, p.X, p.Y) && Obj.GetAll(p.X, p.Y).Count == 0); break;
            case "@grass": at = Grass(); break;
            case "@cliff":
                // Stand below a cliff face, facing up into it.
                var below = Nearest(p => Map.IsCliffFace(p.X, p.Y - 1) && Open(p) && Dist(p, _home) < 30, standOn: true);
                if (below == null) { Warn("no cliff face to quarry"); yield break; }
                yield return $"goto {below.Value.X} {below.Value.Y} N";
                yield return $"act {r.Label.Replace(' ', '_')} {Interactions.HitsFor(r, _p.Held)}";
                yield break;
            case "@shore": at = Nearest(p => Interactions.IsShore(Map, p.X, p.Y) && Obj.GetAll(p.X, p.Y).Count == 0 && Obj.Floor(p.X, p.Y) == null); break;
            case "@empty": at = Site(1, 1, null); break;
            default: at = Target(tt.Value); break;
        }
        if (at == null) { Warn($"nowhere to {r.Label}"); yield break; }
        foreach (var l in Use(at.Value, r.Label, Interactions.HitsFor(r, _p.Held), fall: r.Target == "tree")) yield return l;
    }

    // Natural things to work on: standing objects or floor (tall grass, grain) with nothing on top.
    private Point? Target(WorldObjectType t) =>
        GameData.Info(t).IsFloor
            ? Nearest(p => Obj.Floor(p.X, p.Y)?.Type == t && Obj.GetAll(p.X, p.Y).Count == 0)
            : Nearest(p => Obj.GetAll(p.X, p.Y).Any(o => o.Type == t && o.Contents.Count == 0));

    private static IEnumerable<WorldObjectType> Tools(string tag) =>
        Enum.GetValues<WorldObjectType>().Where(t => GameData.Info(t).Has(tag)).OrderByDescending(t => GameData.Info(t).Yield + GameData.Info(t).Weapon);

    // The best tool with a tag that's lying about, or the simplest one made.
    private IEnumerable<string> HoldTool(string tag)
    {
        if (Held is { } h && GameData.Info(h).Has(tag)) yield break;
        // The best one lying about (cut off, a way is cleared to it), else the plainest one made.
        var have = Tools(tag).FirstOrDefault(t => Loose(t) != null || Buried(t) != null);
        if (have != default && (Loose(have) != null || Buried(have) != null))
        {
            foreach (var l in Hold(have, 1)) yield return l;
            yield break;
        }
        var make = Tools(tag).Reverse().FirstOrDefault(t => Rules(t).Any() || Plans(t).Any());
        foreach (var l in Hold(make, 1)) yield return l;
    }

    private IEnumerable<string> Work(WorldObjectType target)
    {
        var rule = GameData.Rules.First(r => r.Target == GameData.NameOf(target) && r.Hits > 1);
        foreach (var l in Apply(rule)) yield return l;
    }

    private IEnumerable<string> Split()
    {
        if (Target(WorldObjectType.Log) == null) foreach (var l in Work(WorldObjectType.Tree)) yield return l;
        foreach (var l in Apply(GameData.Rules.First(r => r.Target == "log"))) yield return l;
    }

    // The thicket (an axe) or the rockfall (a hammer) in reach, cleared: the next lands open up.
    private IEnumerable<string> OpenWay()
    {
        foreach (var gate in new[] { WorldObjectType.Thicket, WorldObjectType.Rockfall })
        {
            if (Target(gate) is not { } at) continue;
            var rule = GameData.Rules.First(r => r.Target == GameData.NameOf(gate));
            Console.Error.WriteLine($"play: opening the {gate} at {at} (t={_clock:0}s)");
            foreach (var l in HoldTool(rule.Held[1..])) yield return l;
            foreach (var l in Use(at, rule.Label, Interactions.HitsFor(rule, _p.Held))) yield return l;
            yield break;
        }
    }

    // ------------------------------------------------------------------ stations

    private Point? StationAt(string key) =>
        Obj.AllObjects().Where(p => p.Obj.Info.Station == key).Select(p => (Point?)new Point(p.X, p.Y))
            .OrderBy(p => Dist(p.Value, Me)).FirstOrDefault();

    private static int Dist(Point a, Point b) => Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y);

    // Sets a station to a plan and brings everything it needs; a forge plan is finished by striking
    // it with a hammer in hand, a powered one by waiting for the machine.
    private IEnumerable<string> Craft(string key, Recipe rec)
    {
        if (StationAt(key) == null)
        {
            var type = Enum.GetValues<WorldObjectType>().First(t => GameData.Info(t).Station == key);
            foreach (var l in Ensure(type)) yield return l;
        }
        if (StationAt(key) is not { } st) { Warn($"no {key} to make {rec.Name}"); yield break; }
        var o = Obj.GetAll(st.X, st.Y).First(x => x.Info.Station == key);
        int before = Count(rec.Out);

        // Inputs made at this same station (copper and tin ingots for bronze) are made first and
        // left beside it, so making them doesn't knock the station off this plan halfway.
        foreach (var i in rec.In)
            if (Plans(i.Type).Any(p => p.Station == key) && LooseCount(i.Type) < i.Count - o.CountOf(i.Type))
                for (int k = LooseCount(i.Type); k < i.Count - o.CountOf(i.Type); k++)
                {
                    foreach (var l in Produce(i.Type)) yield return l;
                    if (Held != null) foreach (var l in Drop()) yield return l;
                }

        for (int guard = 0; guard < 24 && Count(rec.Out) <= before; guard++)
        {
            foreach (var l in SetPlan(st, o, rec)) yield return l;
            if (Interactions.CurrentRecipe(o) != rec) { Warn($"couldn't set {key} to {rec.Name}"); yield break; }
            var need = rec.In.Select(s => (s.Type, N: s.Count - o.CountOf(s.Type))).FirstOrDefault(s => s.N > 0);
            if (need.N > 0)
            {
                if (need.Type == WorldObjectType.Water)
                {
                    foreach (var l in Hold(WorldObjectType.WaterJug, 1)) yield return l;
                    foreach (var l in Use(st, "POUR")) yield return l;
                    continue;
                }
                foreach (var l in Hold(need.Type, Math.Min(need.N, GameData.Info(need.Type).Stack))) yield return l;
                if (Held != need.Type) { Warn($"couldn't get {need.Type} for {rec.Name}"); yield break; }
                foreach (var l in Use(st, "DEPOSIT")) yield return l;
                if (Held != null) foreach (var l in Drop()) yield return l;
                continue;
            }
            if (rec.Strike != null)
            {
                foreach (var l in HoldTool(rec.Strike)) yield return l;
                foreach (var l in Use(st, "STRIKE")) yield return l;
                continue;
            }
            // All in: a powered machine works it off; anything else finished on the last deposit.
            for (int w = 0; w < 30 && Count(rec.Out) <= before; w++) yield return "wait 0.5";
            if (Count(rec.Out) <= before) { Warn($"{key} has all it needs for {rec.Name} but made nothing (power?)"); yield break; }
        }
    }

    // Empty-handed, a station steps through its plans (SWITCH TO); whatever another plan left in
    // it comes out first.
    private IEnumerable<string> SetPlan(Point st, WorldObject o, Recipe rec)
    {
        for (int g = 0; g < 8 && Interactions.CurrentRecipe(o) != rec && o.Contents.Any(c => c.Type != WorldObjectType.Water); g++)
        {
            foreach (var l in Drop()) yield return l;
            foreach (var l in Use(st, "TAKE")) yield return l;
            foreach (var l in Drop()) yield return l;
        }
        for (int g = 0; g < 16 && Interactions.CurrentRecipe(o) != rec; g++)
        {
            foreach (var l in Drop()) yield return l;
            foreach (var l in Use(st, "SWITCH TO")) yield return l;
        }
    }

    private int LooseCount(WorldObjectType t) =>
        Obj.AllObjects().Where(p => p.Obj.Type == t && p.Obj.Contents.Count == 0).Sum(p => Math.Max(1, p.Obj.Count));

    // ------------------------------------------------------------------ big structures

    // Makes the kit and puts the structure up on a site that suits it.
    private IEnumerable<string> Raise(WorldObjectType t)
    {
        var info = GameData.Info(t);
        var kit = info.Kit.Value;
        // No room for a furnace beside the engine's shaft: run the shaft on out to open ground.
        for (int ext = 0; ext < 3 && t == WorldObjectType.BlastFurnace && Site(info.W, info.H, SiteRule(t)) == null; ext++)
        {
            var shafts = Obj.AllFloor().Where(p => p.Obj.Type == WorldObjectType.Shaft).Select(p => new Point(p.X, p.Y)).ToList();
            // Branch from the shaft tile (or the engine's side) with the most open ground near it.
            var engineSides = Engine() is { } en ? AroundOf(en, WorldObjectType.SteamEngine) : Enumerable.Empty<Point>();
            int OpenNear(Point p) { int c = 0; for (int dx = -3; dx <= 3; dx++) for (int dy = -3; dy <= 3; dy++) if (Free(p + new Point(dx, dy))) c++; return c; }
            var end = shafts.Concat(engineSides.Where(p => Free(p) && Obj.Floor(p.X, p.Y) == null))
                .Where(p => Dirs.Any(k => Free(p + k) && Obj.Floor((p + k).X, (p + k).Y) == null) && Reach().ContainsKey(p) | !Free(p))
                .OrderByDescending(OpenNear).Cast<Point?>().FirstOrDefault();
            if (end == null) break;
            Console.Error.WriteLine($"{Tag}: running the shaft on from {end} to find room for the furnace (t={_clock:0}s)");
            bool onShaft = shafts.Contains(end.Value);
            foreach (var l in Lay(WorldObjectType.Shaft, 4, end, p => onShaft ? Dist(p, end.Value) == 1 : p == end.Value)) yield return l;
        }
        foreach (var l in Hold(kit, 1)) yield return l;
        if (Held != kit) { Warn($"no {kit}"); yield break; }
        // No room beside the wheel any more (things got built round it): move the wheel, then
        // put the sawmill up beside it at once, before anything else lands there.
        if (t == WorldObjectType.Sawmill && Site(info.W, info.H, SiteRule(t)) == null)
        {
            foreach (var l in MoveStructure(WorldObjectType.WaterWheel)) yield return l;
            foreach (var l in Hold(kit, 1)) yield return l;
            if (Held != kit) { Warn($"no {kit}"); yield break; }
        }
        foreach (var l in Put(t)) yield return l;
    }

    private IEnumerable<string> Put(WorldObjectType t)
    {
        var info = GameData.Info(t);
        for (int tries = 0; tries < 6 && Held == info.Kit; tries++)
        {
            var site = Site(info.W, info.H, SiteRule(t));
            if (site == null) { Warn($"no site for {t}"); yield break; }
            var (ax, ay) = (site.Value.X, site.Value.Y);
            yield return $"goto {ax} {ay + 1} N";
            if (Me != new Point(ax, ay + 1)) continue;
            yield return $"act {GameData.Info(info.Kit.Value).BuildVerb}";
            if (Held == info.Kit) yield return "wait 0.6";            // someone walked through: try again
        }
        if (Held == info.Kit) Warn($"couldn't put up {t}");
    }

    // What a site needs besides being clear, per structure.
    private Func<Point, Point, bool> SiteRule(WorldObjectType t) => t switch
    {
        // water beside it: a wheel to turn, an engine to fill
        // water beside it, and (a wheel) room beside it for the sawmill it will drive
        WorldObjectType.WaterWheel => (a, _) => AroundOf(a, t).Any(p => Interactions.IsWater(Map, p.X, p.Y)) && RoomBeside(a, t, 2, 1),
        WorldObjectType.SteamEngine => (a, _) => AroundOf(a, t).Any(p => Interactions.IsWater(Map, p.X, p.Y)) && RoomBeside(a, t, 3, 2),
        // beside a power source
        WorldObjectType.Sawmill => (a, _) => AroundOf(a, t).Any(p => Has(p, WorldObjectType.WaterWheel) || Has(p, WorldObjectType.SteamEngine) || Obj.Floor(p.X, p.Y)?.Info.Net == "power"),
        WorldObjectType.BlastFurnace => (a, _) => AroundOf(a, t).Any(p => Obj.Floor(p.X, p.Y)?.Info.Net == "power" || Has(p, WorldObjectType.SteamEngine)),
        _ => null,
    };

    // A w x h footprint could still go up touching this one.
    private bool RoomBeside(Point a, WorldObjectType t, int w, int h)
    {
        var mine = WorldObjectMap.Tiles(a.X, a.Y, t).Select(p => new Point(p.X, p.Y)).ToHashSet();
        foreach (var p in AroundOf(a, t))
            for (int ox = 0; ox < w; ox++)
                for (int oy = 0; oy < h; oy++)
                {
                    var b = new Point(p.X - ox, p.Y + oy);
                    if (Clear(b, w, h, mine) && Reach().ContainsKey(new Point(b.X, b.Y + 1)) && !mine.Contains(new Point(b.X, b.Y + 1))
                        && KeepsAccess(Footprint(b, w, h).Concat(mine).ToHashSet(), new Point(b.X, b.Y + 1), Reach().Count, false)) return true;
                }
        return false;
    }

    private static IEnumerable<Point> AroundOf(Point a, WorldObjectType t) => WorldObjectMap.Around(a.X, a.Y, t).Select(p => new Point(p.X, p.Y));

    // The nearest anchor (bottom-left) where a w x h footprint is clear and can be faced from the
    // tile below it, nearest home first; `ok` adds the structure's own needs.
    private Point? Site(int w, int h, Func<Point, Point, bool> ok, bool strictOnly = false)
    {
        var reach = Reach();
        var found = new List<(Point A, int Score)>();
        foreach (var (stand, dist) in reach)
        {
            var a = new Point(stand.X, stand.Y - 1);
            if (!Clear(a, w, h, null) || ok != null && !ok(a, stand)) continue;
            found.Add((a, dist + Dist(a, _home) * 2));
        }
        // Nearest first, as long as it walls nothing in: every station, holder and kit keeps a
        // side you can walk up to, and so does the start.
        int ground = Reach().Count;
        foreach (var (a, _) in found.OrderBy(f => f.Score).Take(60))
            if (KeepsAccess(Footprint(a, w, h).ToHashSet(), new Point(a.X, a.Y + 1), ground, true)) return a;
        if (Environment.GetEnvironmentVariable("NP_TRACE_SITE") == "1")
            foreach (var (a, _) in found.OrderBy(f => f.Score).Take(5))
            {
                var bl = Footprint(a, w, h).ToHashSet();
                var dd = new HashSet<Point> { new Point(a.X, a.Y + 1) };
                var qq = new Queue<Point>(dd);
                while (qq.Count > 0) { var c = qq.Dequeue(); foreach (var k in Dirs) { var n = c + k; if (dd.Contains(n) || bl.Contains(n) || Map.IsSolid(n.X, n.Y) || Obj.IsSolid(n.X, n.Y)) continue; dd.Add(n); qq.Enqueue(n); } }
                Console.Error.WriteLine($"   site {a}: reach {dd.Count} of {ground} (-{bl.Count}), home {dd.Contains(_home)} {_home}");
            }
        // None leaves every station a side: settle for one that at least walls nobody in.
        if (strictOnly) return null;
        foreach (var (a, _) in found.OrderBy(f => f.Score).Take(60))
            if (KeepsAccess(Footprint(a, w, h).ToHashSet(), new Point(a.X, a.Y + 1), ground, false)) return a;
        return null;
    }

    private static IEnumerable<Point> Footprint(Point a, int w, int h)
    {
        for (int dx = 0; dx < w; dx++) for (int dy = 0; dy < h; dy++) yield return new Point(a.X + dx, a.Y - dy);
    }

    private bool Clear(Point a, int w, int h, HashSet<Point> also) =>
        Footprint(a, w, h).All(p => Free(p) && !_keep.Contains(p) && (also == null || !also.Contains(p))
            && !(Obj.Floor(p.X, p.Y) is { } f && (f.Info.Lays || f.Info.Field || f.Type == WorldObjectType.WildGrain)));

    // Built on `blocked`, from `stand`: the builder can still walk home and no real ground is cut
    // off (all but the footprint and a nook or two stays reachable); strict, every station, holder and kit keeps a side.
    private bool KeepsAccess(HashSet<Point> blocked, Point stand, int ground, bool strict)
    {
        var d = new HashSet<Point> { stand };
        var q = new Queue<Point>(d);
        while (q.Count > 0)
        {
            var c = q.Dequeue();
            foreach (var k in Dirs)
            {
                var n = c + k;
                if (d.Contains(n) || blocked.Contains(n) || Map.IsSolid(n.X, n.Y) || Obj.IsSolid(n.X, n.Y)) continue;
                d.Add(n); q.Enqueue(n);
            }
        }
        if (!d.Contains(_home) && !Dirs.Any(k => d.Contains(_home + k)) && !blocked.Contains(_home)) return false;
        if (d.Count < ground - blocked.Count - 3) return false;          // a nook or two may go, not a whole patch
        if (!strict) return true;
        foreach (var (x, y, o) in Obj.AllObjects())
        {
            if (o.Info.Station == null && o.Info.Holder <= 0 && o.Info.Builds == null) continue;
            var at = Obj.AnchorOf(o) ?? (x, y);
            var sides = o.Info.IsBig ? WorldObjectMap.Around(at.X, at.Y, o.Type).Select(p => new Point(p.X, p.Y)) : Dirs.Select(k => new Point(x, y) + k);
            if (!sides.Any(d.Contains)) return false;
        }
        return true;
    }

    private Point? Grass() =>
        Nearest(p => !Map.IsSolid(p.X, p.Y) && Map.Terrain.Get(p.X, p.Y) == 0 && Obj.Floor(p.X, p.Y) == null && Obj.GetAll(p.X, p.Y).Count == 0
            && !_keep.Contains(p) && Dist(p, _home) <= 12);

    // ------------------------------------------------------------------ goals with their own moves

    private IEnumerable<string> PlantSeeds()
    {
        foreach (var l in Hold(WorldObjectType.Seeds, 1)) yield return l;
        foreach (var l in Drop()) yield return l;
        foreach (var l in HoldTool("hoe")) yield return l;
        var g = Grass();
        if (g == null) { Warn("no grass to till"); yield break; }
        _keep.Add(g.Value);
        foreach (var l in Use(g.Value, "TILL")) yield return l;
        foreach (var l in Hold(WorldObjectType.Seeds, 1)) yield return l;
        foreach (var l in Use(g.Value, "PLANT")) yield return l;
    }

    private Point? BeastAt() => Nearest(p => Has(p, WorldObjectType.Beast));

    private IEnumerable<string> Halter()
    {
        foreach (var l in Hold(WorldObjectType.Rope, 1)) yield return l;
        for (int i = 0; i < 20 && Held == WorldObjectType.Rope; i++)
        {
            if (BeastAt() is not { } b) { yield return "wait 1"; continue; }
            foreach (var l in Use(b, "HALTER")) yield return l;
        }
    }

    // A beast shies from a blade: walk at it from the side away from open ground, so it backs into
    // something; each hit stuns it for the next.
    private IEnumerable<string> Hunt()
    {
        foreach (var l in HoldTool("axe")) yield return l;
        int before = Count(WorldObjectType.Hide);
        for (int i = 0; i < 60 && Count(WorldObjectType.Hide) <= before; i++)
        {
            if (BeastAt() is not { } b) { yield return "wait 1"; continue; }
            foreach (var l in Use(b, "HUNT")) yield return l;
        }
        if (Count(WorldObjectType.Hide) <= before) Warn("couldn't catch a beast");
    }

    protected override IEnumerable<string> Unblock(Point t) => ClearWayTo(t);

    // ------------------------------------------------------------------ cutting a way through

    // What a player can take out of the way, and with what.
    private static readonly WorldObjectType[] Clearable =
        { WorldObjectType.Tree, WorldObjectType.Stump, WorldObjectType.Thicket, WorldObjectType.Boulder, WorldObjectType.Rockfall, WorldObjectType.Beast };

    private static Rule ClearRule(WorldObjectType t) =>
        GameData.Rules.FirstOrDefault(r => r.Target == GameData.NameOf(t) && r.Held != null && r.Held[0] == '#' && r.TargetAfter != "use"
            && (t != WorldObjectType.Beast || r.Verb == "HUNT"));

    // The things in the way, nearest first, on the way to t that takes out the fewest of them
    // (null if even that can't get there).
    private List<Point> ObstaclesTo(Point t, Func<WorldObjectType, bool> atHand = null)
    {
        var cost = new Dictionary<Point, int> { [Me] = 0 };
        var prev = new Dictionary<Point, Point>();
        var dq = new LinkedList<Point>(); dq.AddFirst(Me);
        while (dq.Count > 0)
        {
            var c = dq.First.Value; dq.RemoveFirst();
            foreach (var k in Dirs)
            {
                var n = c + k;
                if (Map.IsSolid(n.X, n.Y)) continue;
                if (n == t) { prev[n] = c; return Path(n); }
                int step;
                if (!Obj.IsSolid(n.X, n.Y)) step = 0;
                else if (Obj.GetAll(n.X, n.Y).All(o => !o.Info.Blocking || Clearable.Contains(o.Type) && (atHand == null || atHand(o.Type)))) step = 1;
                else continue;
                int nc = cost[c] + step;
                if (cost.TryGetValue(n, out var old) && old <= nc) continue;
                cost[n] = nc; prev[n] = c;
                if (step == 0) dq.AddFirst(n); else dq.AddLast(n);
            }
        }
        return null;

        List<Point> Path(Point end)
        {
            var list = new List<Point>();
            for (var p = prev[end]; p != Me; p = prev[p])
                if (Obj.IsSolid(p.X, p.Y)) list.Add(p);
            list.Reverse();
            return list;
        }
    }

    // Cut, break or hunt a way through to t, as a player would.
    // Something in the way that a tool in hand, or lying within reach, takes out.
    // A beast in the way wanders off in a while, so it can always be waited out.
    private bool ToolAtHand(WorldObjectType thing) =>
        thing == WorldObjectType.Beast || ClearRule(thing) is not { } rule || ToolAtHandFor(rule.Held[1..]);

    private bool ToolAtHandFor(string tag) =>
        (Held is { } h && GameData.Info(h).Has(tag)) || Tools(tag).Any(t => Loose(t) != null || Buried(t) != null);

    private IEnumerable<string> ClearWayTo(Point t)
    {
        var obs = ObstaclesTo(t);
        // The way with fewest in it needs a tool there's none of to hand (trees and no axe, shut in):
        // go the way that can be cleared with what there is, if there's one. (Asked once a kind: it's a
        // search of everything in reach.)
        var known = new Dictionary<WorldObjectType, bool>();
        bool AtHand(WorldObjectType k) => known.TryGetValue(k, out var v) ? v : known[k] = ToolAtHand(k);
        if (obs != null && !obs.All(o => Obj.GetAll(o.X, o.Y).Where(x => x.Info.Blocking).All(x => AtHand(x.Type)))
            && ObstaclesTo(t, AtHand) is { Count: > 0 } handy)
            obs = handy;
        if (obs is not { Count: > 0 and <= 8 }) yield break;
        Console.Error.WriteLine($"{Tag}: clearing {obs.Count} thing(s) out of the way to {t} (t={_clock:0}s)");
        foreach (var at in obs)
            for (int k = 0; k < 3; k++)                          // a tree leaves a stump to grub out
            {
                var o = at;
                // a beast that shied off a step or two (backed up a dead end): after it
                if (k > 0 && !Obj.GetAll(o.X, o.Y).Any(x => Clearable.Contains(x.Type))
                    && Obj.AllObjects().Where(p => p.Obj.Type == WorldObjectType.Beast && Math.Max(Math.Abs(p.X - at.X), Math.Abs(p.Y - at.Y)) <= 2
                            && Dirs.Any(d => Reach().ContainsKey(new Point(p.X, p.Y) + d)))
                        .Select(p => (Point?)new Point(p.X, p.Y)).FirstOrDefault() is { } fled)
                    o = fled;
                var thing = Obj.GetAll(o.X, o.Y).FirstOrDefault(x => Clearable.Contains(x.Type));
                if (thing == null || ClearRule(thing.Type) is not { } rule) break;
                string tag = rule.Held[1..];
                bool BeastThere() => Obj.GetAll(o.X, o.Y).Any(x => x.Type == WorldObjectType.Beast);
                // shut in a little pocket by a beast, with nothing to hand to hunt it with: give it a while
                // to wander off (there may be no making anything in there)
                if (thing.Type == WorldObjectType.Beast && !ToolAtHandFor(tag) && Reach().Count < 30)
                {
                    for (int i = 0; i < 12 && BeastThere(); i++) yield return "wait 1";
                    if (!BeastThere()) break;
                }
                foreach (var l in HoldTool(tag)) yield return l;
                if (Held is not { } h || !GameData.Info(h).Has(tag)) { Warn($"no {tag} to clear the {thing.Type}"); yield break; }
                if (!Dirs.Any(d => Reach().ContainsKey(o + d))) yield break;
                foreach (var l in Use(o, rule.Label, Interactions.HitsFor(rule, _p.Held))) yield return l;
            }
    }

    // After a goal fails: any tool lying somewhere cut off, and any kind of vein with none left
    // in reach, gets a way cut through to it.
    private IEnumerable<string> Rescue()
    {
        var reach = Reach();
        bool Reachable(Point p) => reach.ContainsKey(p) || Dirs.Any(k => reach.ContainsKey(p + k));
        var lost = Obj.AllObjects().Where(p => p.Obj.Info.Art == "tool").Select(p => new Point(p.X, p.Y)).Where(p => !Reachable(p)).ToList();
        foreach (var vein in new[] { WorldObjectType.CopperVein, WorldObjectType.TinVein, WorldObjectType.CoalSeam, WorldObjectType.IronVein, WorldObjectType.Boulder })
        {
            var all = Obj.AllObjects().Where(p => p.Obj.Type == vein).Select(p => new Point(p.X, p.Y)).ToList();
            if (all.Count > 0 && !all.Any(Reachable)) lost.Add(all.OrderBy(p => Dist(p, Me)).First());
        }
        foreach (var p in lost.OrderBy(p => Dist(p, Me)).Take(3))
            foreach (var l in ClearWayTo(p)) yield return l;
    }

    private Villager Waiting() => Folk.FirstOrDefault(v => v.Job == Villager.Role.Wanderer && v.Status.StartsWith("WANTS"));

    private IEnumerable<string> Recruit()
    {
        if (!Obj.AllObjects().Any(p => p.Obj.Type == WorldObjectType.Hut && !Folk.Any(v => v.Hut == new Point(p.X, p.Y))))
            foreach (var l in Raise(WorldObjectType.Hut)) yield return l;
        foreach (var l in Hold(WorldObjectType.Wheat, 1)) yield return l;
        for (int i = 0; i < 90 && Waiting() == null; i++) yield return "wait 0.5";
        for (int i = 0; i < 6 && Waiting() is { } v; i++)
        {
            if (Held != WorldObjectType.Wheat) foreach (var l in Hold(WorldObjectType.Wheat, 1)) yield return l;
            foreach (var l in Use(v.Tile, "OFFER")) yield return l;
        }
    }

    private IEnumerable<string> Employ()
    {
        var v = Folk.FirstOrDefault(f => f.Job == Villager.Role.Idle) ?? Folk.FirstOrDefault(f => f.Hut != null);
        if (v == null) { Warn("nobody to employ"); yield break; }
        foreach (var l in HoldTool("axe")) yield return l;
        // Keep one axe: make another for them if this is ours.
        for (int i = 0; i < 6 && v.Job is not (Villager.Role.Worker or Villager.Role.Hauler); i++)
            foreach (var l in Use(v.Tile, "GIVE")) yield return l;
    }

    // The smallest house: three columns of wattle in a row, each roofed with thatch, a door in the
    // middle. Built a tile at a time on a site that walls nothing in: the walls first (that fixes its
    // footprint), then a roof on each, then the door.
    private IEnumerable<string> BuildHouse()
    {
        if (Houses.All(Obj).Count > 0) yield break;
        // Everything made first (the workbench and what it puts out change the ground), then the site.
        foreach (var (t, n) in new[] { (WorldObjectType.Thatch, 3), (WorldObjectType.Wattle, 3), (WorldObjectType.Door, 1) })
            for (int g = 0; g < 4 && LooseCount(t) + (Held == t ? HeldCount : 0) < n; g++)
            {
                if (Held != null && Held != t) foreach (var l in Drop()) yield return l;
                foreach (var l in Produce(t)) yield return l;
                if (Held != null) foreach (var l in Drop()) yield return l;
            }
        // with open ground all along its front, where the door will be
        var site = Site(3, 1, (a, _) => !_badHouseSites.Contains(a)
            && Enumerable.Range(0, 3).All(i => Reach().ContainsKey(new Point(a.X + i, a.Y + 1)) && Free(new Point(a.X + i, a.Y + 1))), strictOnly: true);
        if (site == null) { Warn("no site for a house"); yield break; }
        var a = site.Value;
        var walls = Enumerable.Range(0, 3).Select(i => new Point(a.X + i, a.Y)).ToList();
        foreach (var p in walls) _keep.Add(p);
        try
        {
            foreach (var (stack, label) in new[] { (WorldObjectType.Wattle, "BUILD WALL"), (WorldObjectType.Thatch, "BUILD ROOF") })
                foreach (var t in walls)
                {
                    bool Done() => label == "BUILD WALL" ? Houses.PieceAt(Obj, t.X, t.Y) != null : Houses.PieceAt(Obj, t.X, t.Y)?.Roof != null;
                    if (Done()) continue;
                    foreach (var l in Hold(stack, 1)) yield return l;
                    if (Held != stack) { Warn($"no {stack} for the house"); yield break; }
                    _keep.Remove(t);
                    foreach (var l in Use(t, label)) yield return l;
                    _keep.Add(t);
                    if (Done()) continue;
                    // Say why, take down what went up, and leave this site for another try.
                    var why = Interactions.For(_p, Map, Obj).FirstOrDefault(o => o.Label == label)?.Tag ?? "no such option";
                    Warn($"couldn't {label} at {t}: {why}");
                    _badHouseSites.Add(a);
                    foreach (var b in walls)
                        for (int n = 0; n < 4 && Houses.PieceAt(Obj, b.X, b.Y) is { } col; n++)
                        {
                            var piece = col.Roof ?? col.Storeys[^1].Wall;
                            if (Held != null && Held != GameData.Info(piece).From) foreach (var l in Drop()) yield return l;
                            foreach (var l in Use(b, col.Roof != null ? "TAKE DOWN ROOF" : "TAKE DOWN WALL")) yield return l;
                        }
                    yield break;
                }
            foreach (var l in Hold(WorldObjectType.Door, 1)) yield return l;
            foreach (var l in Use(walls[1], "FIT DOOR")) yield return l;
            if (Houses.All(Obj).Count == 0) Warn("built a house but it isn't one");
        }
        finally { foreach (var p in walls) _keep.Remove(p); }
        // The pieces themselves stand there now; nothing more to keep clear.
        if (Held != null) foreach (var l in Drop()) yield return l;
    }

    private readonly HashSet<Point> _badHouseSites = new();

    private IEnumerable<string> MoveBuilding()
    {
        foreach (var l in Ensure(WorldObjectType.StorageShed)) yield return l;
        var shed = Obj.AllObjects().FirstOrDefault(p => p.Obj.Type == WorldObjectType.StorageShed && p.Obj.Contents.Count == 0);
        if (shed.Obj == null) { Warn("no empty building to move"); yield break; }
        foreach (var l in Drop()) yield return l;
        foreach (var l in Use(new Point(shed.X, shed.Y), "PACK UP")) yield return l;
        if (Held != WorldObjectType.ShedKit) { Warn("couldn't pack up the shed"); yield break; }
        foreach (var l in Put(WorldObjectType.StorageShed)) yield return l;
    }

    // Packs a structure back into its kit and puts it up again on a site that suits it now.
    private IEnumerable<string> MoveStructure(WorldObjectType t)
    {
        var b = Obj.AllObjects().FirstOrDefault(p => p.Obj.Type == t && p.Obj.Contents.Count == 0);
        if (b.Obj == null) { Warn($"no {t} to move"); yield break; }
        Console.Error.WriteLine($"{Tag}: moving the {t} to make room (t={_clock:0}s)");
        foreach (var l in Drop()) yield return l;
        foreach (var l in Use(new Point(b.X, b.Y), "PACK UP")) yield return l;
        if (Held != GameData.Info(t).Kit) { Warn($"couldn't pack up the {t}"); yield break; }
        foreach (var l in Put(t)) yield return l;
    }

    // Lays n of a floor network in a line out from `from` (or near home).
    private IEnumerable<string> Lay(WorldObjectType t, int n, Point? from = null, Func<Point, bool> firstOk = null)
    {
        foreach (var l in Hold(t, n)) yield return l;
        string label = "LAY " + GameData.Display(t);
        Point? last = null;
        for (int i = 0; i < n && Held == t; i++)
        {
            Point? next = last == null
                ? Nearest(p => Free(p) && Obj.Floor(p.X, p.Y) == null && !_keep.Contains(p) && (firstOk == null || firstOk(p)) && (from == null || firstOk != null || Dist(p, from.Value) <= 1))
                : Dirs.Select(d => last.Value + d).Where(p => Free(p) && Obj.Floor(p.X, p.Y) == null && !_keep.Contains(p))
                      .OrderBy(p => from == null ? 0 : -Dist(p, from.Value)).Cast<Point?>().FirstOrDefault();
            if (next == null) break;
            foreach (var l in Use(next.Value, label)) yield return l;
            if (Obj.Floor(next.Value.X, next.Value.Y)?.Type == t) { _keep.Add(next.Value); last = next; }
        }
        if (last == null) Warn($"laid no {t}");
        _lastRun = last;
    }
    private Point? _lastRun;

    private IEnumerable<string> Railway()
    {
        foreach (var l in Lay(WorldObjectType.Rail, 4)) yield return l;
        var rail = _lastRun;
        foreach (var l in Hold(WorldObjectType.Minecart, 1)) yield return l;
        if (rail != null && Held == WorldObjectType.Minecart) foreach (var l in Use(rail.Value, "DROP")) yield return l;
    }

    private IEnumerable<string> PipeWater() =>
        Lay(WorldObjectType.Pipe, 4, null, p => Interactions.NextToWater(Map, p.X, p.Y));

    private Point? Engine() => Obj.AllObjects().Where(p => p.Obj.Type == WorldObjectType.SteamEngine).Select(p => (Point?)new Point(p.X, p.Y)).FirstOrDefault();

    private IEnumerable<string> FireEngine()
    {
        foreach (var l in Ensure(WorldObjectType.SteamEngine)) yield return l;
        if (Engine() is not { } e) yield break;
        foreach (var l in Hold(WorldObjectType.Coal, 4)) yield return l;
        foreach (var l in Use(e, "LOAD")) yield return l;
    }

    private IEnumerable<string> Shafts()
    {
        if (Engine() is not { } e) { Warn("no engine to run a shaft from"); yield break; }
        var tiles = WorldObjectMap.Tiles(e.X, e.Y, WorldObjectType.SteamEngine).Select(p => new Point(p.X, p.Y)).ToList();
        // Every side taken by things lying about: carry one off to make a start for the shaft.
        var sides = AroundOf(e, WorldObjectType.SteamEngine).Where(p => !Map.IsSolid(p.X, p.Y) && Obj.Floor(p.X, p.Y) == null).ToList();
        if (!sides.Any(Free) && sides.FirstOrDefault(p => Obj.GetAll(p.X, p.Y).Count == 1 && Obj.GetAll(p.X, p.Y)[0].Info.Pickup == "bare"
                && Dirs.Any(k => Reach().ContainsKey(p + k))) is { } busy && busy != default)
        {
            foreach (var l in Drop()) yield return l;
            foreach (var l in Use(busy, "PICK UP")) yield return l;
            _keep.Add(busy);
            foreach (var l in Drop()) yield return l;
            _keep.Remove(busy);
        }
        foreach (var l in Lay(WorldObjectType.Shaft, 3, e, p => tiles.Any(t => Dist(t, p) == 1))) yield return l;
    }

    // After the last goal: the blast furnace smelting on its own.
    private IEnumerable<string> Finale()
    {
        if (StationAt("blast_furnace") is not { } bf) yield break;
        var rec = GameData.Stations["blast_furnace"][0];
        foreach (var l in FireEngine()) yield return l;               // keep it fed
        // (a way had to be cleared to it first: go back and load it)
        if (Obj.AllObjects().FirstOrDefault(p => p.Obj.Type == WorldObjectType.SteamEngine).Obj is { } e0 && e0.CountOf(WorldObjectType.Coal) == 0 && !e0.On)
            foreach (var l in FireEngine()) yield return l;
        int before = Count(WorldObjectType.IronIngot);
        foreach (var l in Craft("blast_furnace", rec)) yield return l;
        var eng = Obj.AllObjects().FirstOrDefault(p => p.Obj.Type == WorldObjectType.SteamEngine).Obj;
        Console.Error.WriteLine($"play: engine on={eng?.On} coal={eng?.CountOf(WorldObjectType.Coal)} burn left={eng?.Clock:0}s; furnace powered={Interactions.Powered(Obj, bf.X, bf.Y, WorldObjectType.BlastFurnace)}");
        Console.Error.WriteLine(Count(WorldObjectType.IronIngot) > before
            ? $"play: the blast furnace smelted iron by itself (t={_clock:0}s)"
            : "play: the blast furnace made no iron");
        yield return "wait 2";
    }
}
