using System.Collections.Generic;

namespace TileGame.World;

public static class CraftingRules
{
    private static readonly Dictionary<
        (WorldObjectType? Held, WorldObjectType? Target),
        (WorldObjectType? NewHeld, WorldObjectType? NewTarget, int NewTargetCount, string Verb)> Rules = new()
    {
        [(WorldObjectType.Stick, WorldObjectType.Flint)] = (WorldObjectType.CrudeAxe, null, 0, "COMBINE"),
        [(WorldObjectType.Flint, WorldObjectType.Stick)] = (WorldObjectType.CrudeAxe, null, 0, "COMBINE"),
        [(WorldObjectType.CrudeAxe, WorldObjectType.Tree)] = (WorldObjectType.CrudeAxe, WorldObjectType.Log, 0, "CHOP"),
        [(WorldObjectType.CrudeAxe, WorldObjectType.Log)] = (WorldObjectType.CrudeAxe, WorldObjectType.BoardStack, 4, "CHOP"),
        [(WorldObjectType.BoardStack, null)] = (null, WorldObjectType.Table, 0, "BUILD"),
    };

    public static bool TryResolve(
        WorldObjectType? held, WorldObjectType? target,
        out WorldObjectType? newHeld, out WorldObjectType? newTarget, out int newTargetCount, out string verb)
    {
        if (Rules.TryGetValue((held, target), out var outcome))
        {
            (newHeld, newTarget, newTargetCount, verb) = outcome;
            return true;
        }

        newHeld = held;
        newTarget = target;
        newTargetCount = 0;
        verb = null;
        return false;
    }
}
