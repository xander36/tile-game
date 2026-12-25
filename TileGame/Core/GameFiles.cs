using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Xna.Framework;

namespace TileGame;

// Reads the game's own files (paths like "Content/data/game.json") the same way on the desktop and
// in the browser build: through TitleContainer, relative to where the game is installed, never the
// working folder (starting the game from another folder used to lose the maps).
// The browser has no folder to look in, so its build ships Content/manifest.txt listing every file;
// Exists answers from that list there and from the disk here.
public static class GameFiles
{
    private static HashSet<string> _manifest;
    private static bool _manifestChecked;

    public static Stream Open(string path) => TitleContainer.OpenStream(path);

    public static string ReadAllText(string path)
    {
        using var r = new StreamReader(Open(path));
        return r.ReadToEnd();
    }

    // Like File.ReadAllLines: \n or \r\n, no empty last line for a trailing newline.
    public static string[] ReadAllLines(string path)
    {
        var lines = new List<string>();
        using var r = new StringReader(ReadAllText(path));
        for (string line; (line = r.ReadLine()) != null; ) lines.Add(line);
        return lines.ToArray();
    }

    public static byte[] ReadAllBytes(string path)
    {
        using var s = Open(path);
        using var m = new MemoryStream();
        s.CopyTo(m);
        return m.ToArray();
    }

    public static bool Exists(string path)
    {
        if (!_manifestChecked)
        {
            _manifestChecked = true;
            if (File.Exists(Path.Combine(AppContext.BaseDirectory, "Content", "manifest.txt")) || OperatingSystem.IsBrowser())
                try { _manifest = new HashSet<string>(ReadAllLines("Content/manifest.txt"), StringComparer.Ordinal); }
                catch (Exception) { _manifest = null; }
        }
        return _manifest?.Contains(path.Replace('\\', '/'))
               ?? File.Exists(Path.Combine(AppContext.BaseDirectory, path));
    }
}
