using System.Collections.Generic;
using TileGame.Entities;

namespace TileGame.World;

public class WorldObject
{
    public WorldObjectType Type;
    public int Count;
    public bool IsNatural;

    // Which 8x8 quadrant(s) of its movement-tile this instance occupies -- assigned by
    // WorldObjectMap.TryPlace, not by callers constructing a WorldObject directly.
    public SubCell Cells;

    // Shared by every object that holds things (stations, carts, sheds, minecarts, belt cells):
    // one list of stacks. A station's slots are its current recipe's inputs; a holder's are bays.
    public List<Stack> Contents = new();
    public int RecipeIndex;
    public float Timer;                  // regrowth, powered processing, belt movement
    public bool Watered;                 // crops grow twice as fast
    public bool Moving;                  // a minecart under way
    public Microsoft.Xna.Framework.Vector2 Slide;   // draw offset while sliding into its tile
    public int Hits;                     // swings taken so far toward a multi-hit rule
    public WorldObjectType? Was;         // a spent vein: the ore it seeps back into
    public float Clock;                  // animals: time to the next wander step; engines: burn time left
    public Microsoft.Xna.Framework.Point? Home;   // animals stay near where they were born
    public bool On;                      // engines: burning (power on); pipes: carrying water
    public float Shake;                  // seconds of hit-shake left
    // A built column (World/Houses.cs): its storeys bottom up ([0]'s wall is Type) and the roof on top.
    public List<Storey> Storeys;
    public WorldObjectType? Roof;
    public float Hop;                    // seconds of spawn-hop left (arcs up while it slides in)
    public const float HopTime = 0.35f;

    // Where to draw it relative to its cell: sliding in, hopping, shaking from a hit.
    public Microsoft.Xna.Framework.Vector2 DrawOffset =>
        Slide + new Microsoft.Xna.Framework.Vector2(Shake > 0 ? ((int)(Shake * 60) % 2 == 0 ? 1 : -1) : 0,
            Hop > 0 ? -System.MathF.Round(System.MathF.Sin(System.MathF.PI * (1 - Hop / HopTime)) * 6) : 0);
    public Direction Dir = Direction.East;   // rails, belts, laid things

    public ObjectInfo Info => GameData.Info(Type);

    public WorldObject(WorldObjectType type, int count = 0, bool isNatural = false)
    {
        Type = type;
        Count = count;
        IsNatural = isNatural;
    }

    public int CountOf(WorldObjectType t)
    {
        int n = 0;
        foreach (var s in Contents) if (s.Type == t) n += s.Count;
        return n;
    }

    public void Add(WorldObjectType t, int n)
    {
        for (int i = 0; i < Contents.Count; i++)
            if (Contents[i].Type == t) { Contents[i] = new Stack(t, Contents[i].Count + n); return; }
        Contents.Add(new Stack(t, n));
    }

    public void RemoveCount(WorldObjectType t, int n)
    {
        for (int i = Contents.Count - 1; i >= 0 && n > 0; i--)
        {
            if (Contents[i].Type != t) continue;
            int take = System.Math.Min(n, Contents[i].Count);
            n -= take;
            if (Contents[i].Count == take) Contents.RemoveAt(i);
            else Contents[i] = new Stack(t, Contents[i].Count - take);
        }
    }
}

// One storey of a built column: what its wall is made of, and the door or window half fitted on its
// front face (Houses.None, Door, WinL, WinR).
public sealed class Storey
{
    public WorldObjectType Wall;
    public byte Fit;
    public Storey(WorldObjectType wall, byte fit = 0) { Wall = wall; Fit = fit; }
}
