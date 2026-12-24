using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using TileGame.Entities;
using TileGame.World;

namespace TileGame.Dev;

// NP_SCRIPT=scratch: plays a village into being from the bare overworld (sticks, flint, trees,
// grass, wild grain; nothing built) through the real controls. It is a script that writes itself:
// each line (goto / act / wait / caption, as in Core/InputScript.cs) is made only once the one
// before it has played out, from the world as it then is, so felled logs landing where they land
// and villagers walking about don't throw it.
//
//   cd TileGame && NP_STYLE=blend NP_SCRIPT=scratch NP_RECORD=/tmp/scratch.mp4 NP_RECORD_EVERY=3 dotnet run
//
// Layout (the meadow between the grass patch and the woods, either side of the old path):
//   table (14,14), loom where the table puts it, huts north of the path at (17,14) and (20,14)
//   and south at (17,17) and (14,17), the storage shed at (9,14), a field at (9..10, 16..17).
public sealed class FromScratch : ScriptBot
{
    public FromScratch(Func<SceneState> scene, Player player, Func<double> time) : base(scene, player, time) { }
    protected override string Tag => "scratch";


    private static readonly Point Table = new(14, 14);
    private static readonly Point[] Huts = { new(17, 14), new(20, 14), new(17, 17), new(14, 17) };
    private static readonly Point Shed = new(9, 14);
    private static readonly Point[] Field = { new(9, 16), new(10, 16), new(9, 17), new(10, 17) };
    private static readonly Rectangle GrassPatch = new(8, 9, 7, 6);          // where fiber is cut (x 8..14, y 9..14)



    public IEnumerable<string> Run()
    {
        foreach (var h in Huts) foreach (var (x, y) in WorldObjectMap.Tiles(h.X, h.Y, WorldObjectType.Hut)) _keep.Add(new Point(x, y));
        foreach (var (x, y) in WorldObjectMap.Tiles(Shed.X, Shed.Y, WorldObjectType.StorageShed)) _keep.Add(new Point(x, y));
        foreach (var f in Field) _keep.Add(f);
        for (int x = 3; x <= 23; x++) _keep.Add(new Point(x, 15));
        _keep.Add(Table); _keep.Add(new Point(15, 14)); _keep.Add(new Point(13, 14)); _keep.Add(new Point(16, 14));
        for (int x = 9; x <= 22; x++) _keep.Add(new Point(x, 18));

        // A run that has gone wrong stops rather than flailing: the log says where.
        return Story().SelectMany(s => s).TakeWhile(_ => _warnings < 25).Append("end");
    }

    // ------------------------------------------------------------------ the story

    private IEnumerable<IEnumerable<string>> Story()
    {
        yield return L("wait 1.0", "caption NOTHING BUILT: TREES, GRASS, STICKS AND FLINT", "wait 2.0");

        yield return L("caption A STICK AND A FLINT MAKE A CRUDE AXE");
        yield return Take(WorldObjectType.Stick);
        yield return Use(Nearest(WorldObjectType.Flint).Value, "COMBINE CRUDE");

        yield return L("caption FELL A TREE, SPLIT THE LOG INTO BOARDS");
        yield return Fell(new Point(15, 11));
        yield return L("caption FOUR BOARDS MAKE A TABLE");
        yield return Hold(WorldObjectType.BoardStack, 4);
        yield return Use(Table, "BUILD TABLE", from: 'S');

        yield return L("caption A STICK AND A STONE: A BETTER AXE (6 BOARDS A LOG)");
        yield return Take(WorldObjectType.Stick);
        yield return Use(new Point(13, 17), "COMBINE STONE AXE");
        yield return Fell(new Point(17, 10));
        yield return Fell(new Point(16, 9));

        yield return L("caption CUT GRASS FOR FIBER");
        yield return CutGrass(4);
        yield return L("caption TWIST FIBER INTO ROPE: A LOOM FROM THE TABLE");
        yield return Make(Table, "LOOM");
        yield return Relocate(WorldObjectType.Loom, new Point(15, 14), 'S');
        yield return L("caption FOUR FIBER WEAVE ONE CLOTH");
        yield return HutKit();
        yield return L("caption PITCH THE HUT KIT: A 2x2 HUT");
        yield return Pitch(0);

        yield return L("caption A FREE HUT DRAWS A WANDERER");
        yield return Harvest();
        yield return Recruit();
        yield return L("caption GIVEN AN AXE, THEY CUT WOOD");
        yield return Take(WorldObjectType.StoneAxe);
        yield return Give("GIVE");

        yield return L("caption A SECOND HUT");
        yield return HutKit();
        yield return Pitch(1);
        yield return Harvest();
        yield return Recruit();
        yield return L("caption SHOWN FIBER, THE SECOND HAULS IT TO THE LOOM");
        yield return Hold(WorldObjectType.Fiber, 1);
        yield return Give("ASSIGN");

        yield return L("caption YOU CUT, THE HAULER CARRIES: A THIRD HUT");
        yield return CutGrass(5);
        yield return HutKit();
        yield return Pitch(2);
        yield return Harvest();
        yield return Recruit();
        yield return L("caption A STICK AND A FLINT ALSO MAKE A SICKLE: A FARMER");
        yield return Take(WorldObjectType.Stick);
        yield return Use(Nearest(WorldObjectType.Flint).Value, "COMBINE SICKLE");
        yield return L("caption A SICKLE CUTS GRASS AND KEEPS ITS SEED");
        yield return SickleCut(2);
        yield return Give("GIVE");

        yield return L("caption A HOE FROM THE TABLE: TILL A FIELD, PLANT SEEDS");
        yield return Make(Table, "HOE");
        yield return Take(WorldObjectType.Hoe);
        foreach (var f in Field) yield return Till(f);
        yield return Plant();

        yield return L("caption A STORAGE SHED FOR THE WOODCUTTER'S BOARDS");
        yield return Make(Table, "STORAGE SHED");
        yield return Take(WorldObjectType.ShedKit);
        yield return Use(new Point(Shed.X, Shed.Y), "BUILD", from: 'S');

        yield return L("caption A FOURTH HUT: ITS WANDERER HAULS BOARDS TO THE SHED");
        yield return HutKit();
        yield return Pitch(3);
        yield return Harvest();
        yield return Recruit();
        yield return Hold(WorldObjectType.BoardStack, 1);
        yield return Give("ASSIGN");
        yield return Drop();

        yield return Tour();
        yield return L("caption", "end");
    }

    // ------------------------------------------------------------------ jobs

    // Fell a tree from the side that drops the log somewhere open, then split the log.
    private IEnumerable<string> Fell(Point tree)
    {
        foreach (var l in HoldAxe()) yield return l;
        foreach (var l in Use(tree, "CHOP", 3, fall: true)) yield return l;
        var log = Around(tree, 2).FirstOrDefault(p => Has(p, WorldObjectType.Log));
        if (log == default) { Warn($"no log after felling {tree}"); yield break; }
        foreach (var l in Use(log, "CHOP", 2)) yield return l;
    }

    private IEnumerable<string> HoldAxe()
    {
        if (Held is { } h && GameData.Info(h).Has("axe")) yield break;
        var best = new[] { WorldObjectType.StoneAxe, WorldObjectType.CrudeAxe }.FirstOrDefault(t => Nearest(t) != null);
        foreach (var l in Take(best)) yield return l;
    }

    // Cut up to n tufts of grass in the patch with an axe (fiber falls where it grew), then put
    // the axe down so the fiber can be carried.
    private Point? Tuft() => Nearest(p => GrassPatch.Contains(p) && Obj.Floor(p.X, p.Y)?.Type == WorldObjectType.TallGrass && Obj.GetAll(p.X, p.Y).Count == 0);

    private IEnumerable<string> CutGrass(int n)
    {
        // All cut and none lying about: wait for the stubble to grow back (a minute).
        for (int w = 0; w < 70 && Tuft() == null && Nearest(WorldObjectType.Fiber) == null; w++) yield return "wait 1";
        for (int i = 0; i < n; i++)
        {
            var g = Tuft();
            if (g == null) break;
            foreach (var l in HoldAxe()) yield return l;
            foreach (var l in Use(g.Value, "CUT")) yield return l;
        }
        foreach (var l in Drop()) yield return l;
    }

    protected override IEnumerable<string> Hold(WorldObjectType t, int n)
    {
        for (int guard = 0; guard < 20; guard++)
        {
            if (Held == t && HeldCount >= n) yield break;
            if (Held == t && GameData.Info(t).Stack > 1 && Nearest(t) is { } more)
            {
                foreach (var l in Use(more, "STACK")) yield return l;
                continue;
            }
            if (Held != t && Held != null) foreach (var l in Drop()) yield return l;
            if (Held != t && Nearest(t) is { } loose && (t != WorldObjectType.Cloth || Count(t) >= n))
            {
                foreach (var l in Take(t)) yield return l;
                continue;
            }
            foreach (var l in Produce(t)) yield return l;
        }
        Warn($"gave up getting {n} {t} (holding {Held} x{HeldCount})");
    }

    private IEnumerable<string> Produce(WorldObjectType t)
    {
        IEnumerable<string> work = t switch
        {
            WorldObjectType.Fiber => CutGrass(4),
            WorldObjectType.Rope => Rope(),
            WorldObjectType.Cloth => Make(Loom(), "CLOTH"),
            WorldObjectType.BoardStack => Fell(NearestTree()),
            _ => null,
        };
        if (work == null) { Warn($"don't know how to make {t}"); yield return "wait 0.5"; yield break; }
        foreach (var l in work) yield return l;
    }

    private IEnumerable<string> Rope()
    {
        foreach (var l in Hold(WorldObjectType.Fiber, 1)) yield return l;
        yield return "act TWIST";
    }

    // Cloth for a hut kit needs eight fiber through the loom; then four boards, the two cloth and
    // a rope into the table's HUT KIT.
    private IEnumerable<string> HutKit()
    {
        for (int guard = 0; guard < 4 && Count(WorldObjectType.Cloth) < 2; guard++)
            foreach (var l in Make(Loom(), "CLOTH")) yield return l;
        foreach (var l in Make(Table, "HUT KIT")) yield return l;
    }

    private IEnumerable<string> Pitch(int i)
    {
        foreach (var l in Take(WorldObjectType.HutKit)) yield return l;
        // Stand on the path beside the footprint: north huts face N from below, south huts face S.
        var h = Huts[i];
        bool north = h.Y < 15;
        var stand = new Point(h.X, 15);
        foreach (var l in GoFace(stand, north ? 'N' : 'S')) yield return l;
        for (int tries = 0; tries < 6 && Held == WorldObjectType.HutKit; tries++)
        {
            yield return "act PITCH";
            if (Held == WorldObjectType.HutKit) yield return "wait 1.0";     // a beast in the way: let it pass
        }
        if (Held == WorldObjectType.HutKit) Warn($"couldn't pitch hut {i}");
    }

    private IEnumerable<string> Harvest()
    {
        foreach (var l in Drop()) yield return l;
        var g = Nearest(p => Obj.Floor(p.X, p.Y)?.Type == WorldObjectType.WildGrain && Obj.GetAll(p.X, p.Y).Count == 0);
        if (g == null) { Warn("no wild grain left"); yield break; }
        foreach (var l in Use(g.Value, "HARVEST")) yield return l;
    }

    private Villager Waiting() => Folk.FirstOrDefault(v => v.Job == Villager.Role.Wanderer && v.Status.StartsWith("WANTS"));
    private Villager _last;

    private IEnumerable<string> Recruit()
    {
        for (int i = 0; i < 120 && Waiting() == null; i++) yield return "wait 0.5";
        var v = Waiting();
        if (v == null) { Warn("no wanderer came"); yield break; }
        foreach (var l in Use(v.Tile, "OFFER")) yield return l;
        if (v.Job == Villager.Role.Wanderer) Warn("recruit failed");
        _last = v;
    }

    // Hands the held thing to the newest villager (GIVE a tool, or ASSIGN a haul).
    private IEnumerable<string> Give(string verb)
    {
        if (_last == null) yield break;
        foreach (var l in Use(_last.Tile, verb)) yield return l;
    }

    private IEnumerable<string> SickleCut(int n)
    {
        for (int i = 0; i < n && Held == WorldObjectType.Sickle; i++)
            if (Tuft() is { } g) foreach (var l in Use(g, "CUT")) yield return l;
    }

    private IEnumerable<string> Till(Point f)
    {
        if (Obj.Floor(f.X, f.Y) != null || Obj.GetAll(f.X, f.Y).Count > 0) yield break;
        foreach (var l in Use(f, "TILL")) yield return l;
    }

    private IEnumerable<string> Plant()
    {
        foreach (var l in Drop()) yield return l;
        foreach (var f in Field)
        {
            if (Obj.Floor(f.X, f.Y)?.Type != WorldObjectType.Soil) continue;
            if (Nearest(WorldObjectType.Seeds) == null) yield break;
            foreach (var l in Take(WorldObjectType.Seeds)) yield return l;
            foreach (var l in Use(f, "PLANT")) yield return l;
        }
    }

    // A last look round: the farmer reaping the first crop, the woodcutter, the haulers at the shed.
    private IEnumerable<string> Tour()
    {
        foreach (var l in Drop()) yield return l;
        yield return "goto 11 18 N";
        for (int i = 0; i < 80 && !Field.Any(f => Obj.Floor(f.X, f.Y)?.Type == WorldObjectType.CropRipe); i++) yield return "wait 0.5";
        yield return "caption THE FIRST CROP: THE FARMER REAPS AND REPLANTS";
        yield return "wait 7";
        Report();
        yield return "caption A VILLAGE";
        yield return "goto 12 12 E";
        yield return "wait 5";
        yield return "goto 19 12 S";
        yield return "wait 6";
        Report();
    }

    private void Report()
    {
        foreach (var v in Folk) Console.Error.WriteLine($"scratch: villager at {v.Tile}: {v.Job} '{v.Status}' holding {v.Held?.Type}");
        Console.Error.WriteLine("scratch: loose boards at " + string.Join(" ", Obj.AllObjects().Where(p => p.Obj.Type == WorldObjectType.BoardStack).Select(p => $"({p.X},{p.Y})x{p.Obj.Count}")));
        Console.Error.WriteLine($"scratch: t={_clock:0}s; boards loose {Count(WorldObjectType.BoardStack)}, in sheds {Obj.AllObjects().Where(p => p.Obj.Type == WorldObjectType.StorageShed).Sum(p => p.Obj.CountOf(WorldObjectType.BoardStack))}");
    }

    private Point Loom() => Obj.AllObjects().Where(p => p.Obj.Type == WorldObjectType.Loom).Select(p => new Point(p.X, p.Y)).FirstOrDefault();

    private Point NearestTree() => Nearest(p => Has(p, WorldObjectType.Tree) && Math.Abs(p.X - 17) + Math.Abs(p.Y - 13) <= 10) ?? Nearest(WorldObjectType.Tree).Value;


}
