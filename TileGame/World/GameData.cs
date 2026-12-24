using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace TileGame.World;

// A stack of one kind of thing: what a hand, a cart slot, a station slot or a belt cell holds.
public readonly record struct Stack(WorldObjectType Type, int Count = 1);

public sealed class ObjectInfo
{
    public WorldObjectType Type;
    public string Name;
    public string Art = "icon";          // icon (8x8 ground icon) | tool (directional held poses)
    public string Footprint = "single";  // single | pair | full
    public string Layer = "item";        // item | floor
    public string Pickup = "bare";       // bare | never | hold_when_empty
    public bool Blocking, Overhead, Natural, Pushable, Hitch, Lays, Field, Light, Faces;
    public int Stack = 1, Weapon = 1, Yield, Uses, Holder, Bay, Power, Food, Edge;
    public float RegrowAfter, Moves, Wanders, Respawn, Burn;
    public WorldObjectType? RegrowTo, Spent, Gives, Emptied, Fuel;
    public bool RegrowBack;              // regrows into what it was (a spent vein back into its ore)
    public string Station, Needs, Rides, Net;
    public string Label;                 // display name when the type name reads badly   // Net: "water" (pipe) or "power" (shaft) for laid networks
    public string[] Tags = Array.Empty<string>();
    // An animal keeps away from anyone holding a tool with one of these tags (a beast shies from
    // a blade: hunting means cornering it, while rope or wheat in hand lets you walk right up).
    public string[] Shies = Array.Empty<string>();
    // Big structures: W x H tiles, anchored at the bottom-left tile and reaching up and right.
    // They can't be carried whole: PACK UP folds one into its Kit, and holding a kit offers to
    // build what it Builds (BuildVerb: BUILD, or PITCH for a hut) wherever its footprint fits.
    public int W = 1, H = 1;
    public WorldObjectType? Kit, Builds;
    public string BuildVerb = "BUILD";
    // House pieces (World/Houses.cs): a stack that Raises a wall or roof piece where it's laid; the
    // piece's Part ("wall" or "roof") and the stack it goes back into (From); a door or window Fits
    // onto a wall.
    public WorldObjectType? Raises, From;
    public string Part, Fits;

    public bool IsBig => W > 1 || H > 1;
    public bool IsFloor => Layer == "floor";
    public bool Has(string tag) => Tags.Contains(tag);
}

public sealed class Rule
{
    public string Held;                  // null = empty hands, "#tag", or a type name
    public string Target;                // a type name, or @empty / @any / @water / @grass
    public string Verb, Name;
    public bool OrderFree, Hold, HeldChanges, TargetChanges;
    public string HeldAfter, TargetAfter, TargetCount;
    public string Spawn, Spawn2;
    public int SpawnCount = 1, Cost, Heal, Hits = 1, HeldCount = 1;

    public string Label => Name == null ? Verb : $"{Verb} {Name}";
}

public sealed class Recipe
{
    public string Name;
    public WorldObjectType Out;
    public int Count = 1;
    public List<Stack> In = new();
    public string Strike;                // a tool tag that must be held to finish (forge: hammer)
    public float Powered;                // seconds per batch when powered (0 = finishes on fill)
    public int Queue = 1;                // how many batches of input it accepts at once
}

public static class GameData
{
    private static readonly Dictionary<WorldObjectType, ObjectInfo> Infos = new();
    public static List<Rule> Rules { get; } = new();
    public static Dictionary<string, List<Recipe>> Stations { get; } = new();
    // Villager jobs by tool tag: what the job is called and what it works on, most urgent first.
    public static Dictionary<string, (string Name, WorldObjectType[] Targets)> Jobs { get; } = new();

    public static string NameOf(WorldObjectType t) =>
        string.Concat(t.ToString().Select((c, i) => char.IsUpper(c) && i > 0 ? "_" + char.ToLowerInvariant(c) : char.ToLowerInvariant(c).ToString()));

    public static WorldObjectType Parse(string name) =>
        Enum.Parse<WorldObjectType>(string.Concat(name.Split('_').Select(p => char.ToUpperInvariant(p[0]) + p[1..])));

    // Display name for prompts: "board_stack" -> "BOARD STACK".
    public static string Display(WorldObjectType t) => Info(t).Label ?? NameOf(t).Replace('_', ' ').ToUpperInvariant();

    public static ObjectInfo Info(WorldObjectType t)
    {
        if (Infos.Count == 0) Load();
        return Infos.TryGetValue(t, out var i) ? i : Infos[t] = new ObjectInfo { Type = t, Name = NameOf(t) };
    }

    public static void Load(string path = null)
    {
        path ??= Path.Combine(AppContext.BaseDirectory, "Content", "data", "game.json");
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        var root = doc.RootElement;
        Infos.Clear(); Rules.Clear(); Stations.Clear();

        foreach (var o in root.GetProperty("objects").EnumerateObject())
        {
            var i = new ObjectInfo { Type = Parse(o.Name), Name = o.Name };
            var v = o.Value;
            i.Art = Str(v, "art") ?? i.Art;
            i.Footprint = Str(v, "footprint") ?? i.Footprint;
            i.Layer = Str(v, "layer") ?? i.Layer;
            i.Pickup = Str(v, "pickup") ?? i.Pickup;
            i.Blocking = Bool(v, "blocking"); i.Overhead = Bool(v, "overhead"); i.Natural = Bool(v, "natural");
            i.Pushable = Bool(v, "pushable"); i.Hitch = Bool(v, "hitch"); i.Lays = Bool(v, "lays"); i.Field = Bool(v, "field");
            i.Stack = Int(v, "stack", 1); i.Weapon = Int(v, "weapon", 1); i.Yield = Int(v, "yield"); i.Edge = Int(v, "edge");
            i.Uses = Int(v, "uses"); i.Holder = Int(v, "holder"); i.Bay = Int(v, "bay"); i.Power = Int(v, "power");
            i.Food = Int(v, "food");
            i.Light = Bool(v, "light"); i.Faces = Bool(v, "faces");
            i.Net = Str(v, "net"); i.Label = Str(v, "label");
            i.Wanders = Float(v, "wanders"); i.Respawn = Float(v, "respawn"); i.Burn = Float(v, "burn");
            if (Str(v, "gives") is { } gv) i.Gives = Parse(gv);
            if (Str(v, "emptied") is { } em) i.Emptied = Parse(em);
            if (Str(v, "fuel") is { } fu) i.Fuel = Parse(fu);
            i.Station = Str(v, "station"); i.Needs = Str(v, "needs"); i.Rides = Str(v, "rides");
            if (v.TryGetProperty("moves", out var mv)) i.Moves = (float)mv.GetDouble();
            if (Str(v, "spent") is { } sp) i.Spent = Parse(sp);
            if (v.TryGetProperty("size", out var sz)) { i.W = sz[0].GetInt32(); i.H = sz[1].GetInt32(); }
            if (Str(v, "kit") is { } kt) i.Kit = Parse(kt);
            if (Str(v, "builds") is { } bd) i.Builds = Parse(bd);
            i.BuildVerb = Str(v, "build_verb") ?? i.BuildVerb;
            if (Str(v, "raises") is { } rs) i.Raises = Parse(rs);
            if (Str(v, "from") is { } fr) i.From = Parse(fr);
            i.Part = Str(v, "part"); i.Fits = Str(v, "fits");
            if (v.TryGetProperty("tags", out var tg)) i.Tags = tg.EnumerateArray().Select(t => t.GetString()).ToArray();
            if (v.TryGetProperty("shies", out var sh)) i.Shies = sh.EnumerateArray().Select(t => t.GetString()).ToArray();
            if (v.TryGetProperty("regrow", out var rg))
            {
                i.RegrowAfter = (float)rg.GetProperty("after").GetDouble();
                var becomes = rg.GetProperty("becomes").GetString();
                if (becomes == "was") i.RegrowBack = true; else i.RegrowTo = Parse(becomes);
            }
            Infos[i.Type] = i;
        }

        foreach (var r in root.GetProperty("rules").EnumerateArray())
        {
            var rule = new Rule
            {
                Held = r.TryGetProperty("held", out var h) && h.ValueKind == JsonValueKind.String ? h.GetString() : null,
                Target = Str(r, "target"), Verb = Str(r, "verb"), Name = Str(r, "name"),
                OrderFree = Bool(r, "order_free"), Hold = Bool(r, "hold"),
                Spawn = Str(r, "spawn"), Spawn2 = Str(r, "spawn2"), SpawnCount = Int(r, "spawn_count", 1),
                Cost = Int(r, "cost"), Heal = Int(r, "heal"), Hits = Int(r, "hits", 1), HeldCount = Int(r, "held_count", 1),
            };
            if (r.TryGetProperty("held_after", out var ha)) { rule.HeldChanges = true; rule.HeldAfter = ha.ValueKind == JsonValueKind.String ? ha.GetString() : null; }
            if (r.TryGetProperty("target_after", out var ta)) { rule.TargetChanges = true; rule.TargetAfter = ta.ValueKind == JsonValueKind.String ? ta.GetString() : null; }
            if (r.TryGetProperty("target_count", out var tc)) rule.TargetCount = tc.ValueKind == JsonValueKind.String ? tc.GetString() : tc.GetInt32().ToString();
            Rules.Add(rule);
        }

        foreach (var s in root.GetProperty("stations").EnumerateObject())
        {
            var list = new List<Recipe>();
            foreach (var r in s.Value.EnumerateArray())
            {
                var rec = new Recipe
                {
                    Name = Str(r, "name"), Out = Parse(Str(r, "out")), Count = Int(r, "count", 1),
                    Strike = Str(r, "strike"), Queue = Int(r, "queue", 1),
                };
                if (r.TryGetProperty("powered", out var pw)) rec.Powered = (float)pw.GetDouble();
                foreach (var inp in r.GetProperty("in").EnumerateObject()) rec.In.Add(new Stack(Parse(inp.Name), inp.Value.GetInt32()));
                list.Add(rec);
            }
            Stations[s.Name] = list;
        }

        Jobs.Clear();
        if (root.TryGetProperty("jobs", out var jobs))
            foreach (var j in jobs.EnumerateObject())
                Jobs[j.Name] = (j.Value.GetProperty("name").GetString(),
                    j.Value.GetProperty("targets").EnumerateArray().Select(t => Parse(t.GetString())).ToArray());
    }

    private static string Str(JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    private static bool Bool(JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.True;
    private static int Int(JsonElement e, string k, int def = 0) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : def;
    private static float Float(JsonElement e, string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? (float)v.GetDouble() : 0f;
}
