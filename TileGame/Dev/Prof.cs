using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace TileGame.Dev;

// NP_PROF=1: wall time spent per named section, reported when a script ends.
public static class Prof
{
    private static readonly bool On = Environment.GetEnvironmentVariable("NP_PROF") == "1";
    private static readonly Dictionary<string, (Stopwatch W, int N)> T = new();

    public static void Start(string k)
    {
        if (!On) return;
        if (!T.TryGetValue(k, out var e)) e = (new Stopwatch(), 0);
        e.W.Start(); T[k] = (e.W, e.N + 1);
    }

    public static void Stop(string k) { if (On && T.TryGetValue(k, out var e)) e.W.Stop(); }

    public static void Report()
    {
        if (!On) return;
        foreach (var (k, e) in T.OrderByDescending(p => p.Value.W.ElapsedMilliseconds))
            Console.Error.WriteLine($"prof: {k,-16} {e.W.ElapsedMilliseconds,7} ms over {e.N} calls");
    }
}
