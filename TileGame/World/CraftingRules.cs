using System.Collections.Generic;

namespace TileGame.World;

public static class CraftingRules
{
    private static readonly Dictionary<
        (WorldObjectType? Held, WorldObjectType? Target),
        (WorldObjectType? NewHeld, WorldObjectType? NewTarget, int NewTargetCount, string Verb, WorldObjectType? SpawnNearby)> Rules = new()
    {
        [(WorldObjectType.Stick, WorldObjectType.Flint)] = (WorldObjectType.CrudeAxe, null, 0, "COMBINE", null),
        [(WorldObjectType.Flint, WorldObjectType.Stick)] = (WorldObjectType.CrudeAxe, null, 0, "COMBINE", null),
        // Chopping a tree leaves the stump in place and drops a log in a nearby tile, both at
        // once -- not a second chop needed to "reveal" the log.
        [(WorldObjectType.CrudeAxe, WorldObjectType.Tree)] = (WorldObjectType.CrudeAxe, WorldObjectType.Stump, 0, "CHOP", WorldObjectType.Log),
        [(WorldObjectType.CrudeAxe, WorldObjectType.Log)] = (WorldObjectType.CrudeAxe, WorldObjectType.BoardStack, 4, "CHOP", null),
        [(WorldObjectType.BoardStack, null)] = (null, WorldObjectType.Table, 0, "BUILD", null),
    };

    public static bool TryResolve(
        WorldObjectType? held, WorldObjectType? target,
        out WorldObjectType? newHeld, out WorldObjectType? newTarget, out int newTargetCount, out string verb, out WorldObjectType? spawnNearby)
    {
        if (Rules.TryGetValue((held, target), out var outcome))
        {
            (newHeld, newTarget, newTargetCount, verb, spawnNearby) = outcome;
            return true;
        }

        newHeld = held;
        newTarget = target;
        newTargetCount = 0;
        verb = null;
        spawnNearby = null;
        return false;
    }
}
