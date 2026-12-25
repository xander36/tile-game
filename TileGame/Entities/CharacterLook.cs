using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using TileGame.World;

namespace TileGame.Entities;

// What the player looks like in one art style.
public sealed class CharacterLook
{
    // ARC: the 16x16 walk sheet and lifting sheet (2 frames x S/E/N rows).
    public Texture2D Body;
    public Texture2D Lifting;

    // Blend: a full rig (walk, hold and lift poses with hand anchors). Null = use Body/Lifting.
    public CharacterRig Rig;

    // Rig tool art held in the hands (96x32: S, E, N cells), and art for loads carried overhead
    // (the object without its ground shadow). Missing entries fall back to the world sprite.
    public IReadOnlyDictionary<WorldObjectType, Texture2D> HeldTools = new Dictionary<WorldObjectType, Texture2D>();
    public IReadOnlyDictionary<WorldObjectType, Texture2D> Carried = new Dictionary<WorldObjectType, Texture2D>();
}

// The blend character sheet, drawn by tools/character_art.py, plus its player.json:
// columns are stand / step A / step B; rows are walk S,E,N, hold S,E,N, lift S,E,N and
// hands-over-tool S,E,N. Hold[v] is the pixel the hands close around; a held tool's cell puts
// its own grip pixel (ToolGrip) there, so the two always meet.
public sealed class CharacterRig
{
    public Texture2D Sheet { get; }
    public int FrameW { get; }
    public int FrameH { get; }
    public int[] Cycle { get; }
    public Point[] Hold { get; }         // indexed by view row: 0 S, 1 E, 2 N
    public Point ToolGrip { get; }
    public bool[] ToolBehind { get; }    // by view row: the tool is drawn behind the body

    private CharacterRig(Texture2D sheet, int fw, int fh, int[] cycle, Point[] hold, Point grip, bool[] behind)
    {
        Sheet = sheet; FrameW = fw; FrameH = fh; Cycle = cycle; Hold = hold; ToolGrip = grip; ToolBehind = behind;
    }

    public static CharacterRig Load(Texture2D sheet, string jsonPath)
    {
        using var doc = JsonDocument.Parse(GameFiles.ReadAllText(jsonPath));
        var r = doc.RootElement;
        Point P(JsonElement e) => new(e[0].GetInt32(), e[1].GetInt32());
        var views = new[] { "S", "E", "N" };
        var cycle = new List<int>();
        foreach (var c in r.GetProperty("cycle").EnumerateArray()) cycle.Add(c.GetInt32());
        var behind = new bool[3];
        foreach (var v in r.GetProperty("toolBehind").EnumerateArray()) behind[Array.IndexOf(views, v.GetString())] = true;
        return new CharacterRig(sheet,
            r.GetProperty("frameW").GetInt32(), r.GetProperty("frameH").GetInt32(), cycle.ToArray(),
            Array.ConvertAll(views, v => P(r.GetProperty("hold").GetProperty(v))),
            P(r.GetProperty("toolGrip")), behind);
    }

    public Rectangle Frame(int poseRow, int view, int frame) =>
        new(frame * FrameW, (poseRow * 3 + view) * FrameH, FrameW, FrameH);
}

// Which pixels of a texture region are solid (alpha 200 and up), cached per region.
public static class SpriteMask
{
    private static readonly Dictionary<(Texture2D, Rectangle), bool[]> Cache = new();

    public static bool[] Of(Texture2D tex, Rectangle src)
    {
        if (Cache.TryGetValue((tex, src), out var m)) return m;
        var data = new Color[src.Width * src.Height];
        tex.GetData(0, src, data, 0, data.Length);
        m = Array.ConvertAll(data, c => c.A >= 200);
        Cache[(tex, src)] = m;
        return m;
    }

    // The solid pixels of a region drawn at dest (flipped horizontally if asked), in world pixels.
    public static IEnumerable<Point> World(Texture2D tex, Rectangle src, Rectangle dest, bool flip)
    {
        var m = Of(tex, src);
        for (int y = 0; y < src.Height; y++)
            for (int x = 0; x < src.Width; x++)
                if (m[y * src.Width + x])
                    yield return new Point(dest.X + (flip ? src.Width - 1 - x : x), dest.Y + y);
    }
}

// The opaque bounds of a region of a texture (alpha 200 and up; soft shadows don't count),
// relative to the texture. Cached: textures never change after loading.
public static class SpriteBounds
{
    private static readonly Dictionary<(Texture2D, Rectangle), Rectangle> Cache = new();

    public static Rectangle Of(Texture2D tex, Rectangle src)
    {
        if (Cache.TryGetValue((tex, src), out var b)) return b;
        var data = new Color[src.Width * src.Height];
        tex.GetData(0, src, data, 0, data.Length);
        int x0 = int.MaxValue, y0 = int.MaxValue, x1 = -1, y1 = -1;
        for (int y = 0; y < src.Height; y++)
            for (int x = 0; x < src.Width; x++)
                if (data[y * src.Width + x].A >= 200)
                {
                    x0 = Math.Min(x0, x); x1 = Math.Max(x1, x);
                    y0 = Math.Min(y0, y); y1 = Math.Max(y1, y);
                }
        b = x1 < 0 ? new Rectangle(src.X, src.Y, 0, 0) : new Rectangle(src.X + x0, src.Y + y0, x1 - x0 + 1, y1 - y0 + 1);
        Cache[(tex, src)] = b;
        return b;
    }
}
