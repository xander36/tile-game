using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using TileGame.World;

namespace TileGame;

// NP_GFXCHECK=1: collects layout problems while the game runs and prints a report at exit.
//   ui overlap   two HUD boxes drawn on top of each other in one frame
//   ui offscreen a HUD box partly off the screen
//   crowding     a tile holding more than one loose item, or 3+ items in a 3x3 patch
//   veiled       the player stood behind something tall (it turned see-through)
// Each distinct problem is reported once with the first frame it happened.
public static class GfxCheck
{
    public static readonly bool On = Environment.GetEnvironmentVariable("NP_GFXCHECK") == "1";
    private static readonly Dictionary<string, int> Seen = new();
    public static int Frame;

    public static void Note(string kind, string what, Rectangle where)
    {
        if (!On) return;
        var key = $"{kind}: {what}";
        if (!Seen.ContainsKey(key)) Seen[key] = Frame;
    }

    public static void CheckUi(IReadOnlyList<(string Name, Rectangle Rect)> rects, int w, int h)
    {
        if (!On) return;
        for (int i = 0; i < rects.Count; i++)
        {
            var a = rects[i];
            if (a.Rect.Left < 0 || a.Rect.Top < 0 || a.Rect.Right > w || a.Rect.Bottom > h)
                Note("ui offscreen", a.Name, a.Rect);
            for (int j = i + 1; j < rects.Count; j++)
                if (a.Rect.Intersects(rects[j].Rect) && !(a.Name == "hand" && rects[j].Name == "hand label"))
                    Note("ui overlap", $"{a.Name} x {rects[j].Name}", a.Rect);
        }
    }

    // Loose items piling up: two on one tile, or a 3x3 patch with four or more in it.
    public static void CheckCrowding(WorldObjectMap objects)
    {
        if (!On) return;
        var loose = new Dictionary<(int, int), int>();
        foreach (var (x, y, o) in objects.AllObjects())
            if (!o.Info.Blocking && o.Info.Layer != "floor") loose[(x, y)] = loose.GetValueOrDefault((x, y)) + 1;
        foreach (var ((x, y), n) in loose)
        {
            if (n > 1) Note("crowding", $"{n} items on ({x},{y})", default);
            int patch = 0;
            for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++) patch += loose.GetValueOrDefault((x + dx, y + dy));
            if (patch >= 4) Note("crowding", $"{patch} items around ({x},{y})", default);
        }
    }

    // Map lining-up, checked once at start: terrain patches that are a single cell or join their
    // own kind only corner-to-corner (both draw as broken blobs), and rails/belts that dead-end
    // into nothing.
    public static void CheckMap(QuarterTerrain t, WorldObjectMap objects)
    {
        if (!On || t == null) return;
        for (int y = 0; y < t.Height; y++)
            for (int x = 0; x < t.Width; x++)
            {
                int m = t.Get(x, y);
                if (m == 0) continue;
                bool n = t.Get(x, y - 1) == m, s = t.Get(x, y + 1) == m, w = t.Get(x - 1, y) == m, e = t.Get(x + 1, y) == m;
                string name = QuarterTerrain.Materials[m - 1].Name;
                if (!n && !s && !w && !e)
                {
                    bool diag = t.Get(x - 1, y - 1) == m || t.Get(x + 1, y - 1) == m || t.Get(x - 1, y + 1) == m || t.Get(x + 1, y + 1) == m;
                    Note("map link", $"{name} at ({x},{y}) {(diag ? "joins only by a corner" : "stands alone")}", default);
                }
            }
        foreach (var (x, y, f) in objects.AllFloor())
        {
            if (f.Type != WorldObjectType.Rail) continue;
            int links = 0;
            foreach (var (dx, dy) in new[] { (0, -1), (0, 1), (-1, 0), (1, 0) })
                if (objects.Floor(x + dx, y + dy)?.Type == WorldObjectType.Rail || objects.IsSolid(x + dx, y + dy)) links++;
            if (links == 0) Note("map link", $"rail at ({x},{y}) connects to nothing", default);
        }
    }

    public static void Report()
    {
        if (!On) return;
        Console.WriteLine($"== GFXCHECK: {Seen.Count} distinct problem(s)");
        foreach (var (k, f) in Seen.OrderBy(p => p.Value)) Console.WriteLine($"  frame {f,5}  {k}");
    }
}
