using System;
using System.Collections.Generic;
using System.Linq;
using TileGame.Entities;
using TileGame.World;

namespace TileGame.UI;

// The guided path through the lower tiers (tech-tree.md tiers 0-1): one goal shown at a time,
// each finished by something the player actually does (an action tag from Interactions) or by
// something now existing in the world. Goals already met are skipped, so the order is a guide,
// not a gate.
public sealed class Goals
{
    public sealed record Goal(string Title, string Hint, Func<Goals, bool> Done);

    private readonly HashSet<string> _did = new();      // action tags the player has performed
    private readonly HashSet<WorldObjectType> _seen = new();   // things that have existed (held or in the world)
    private float _scan;

    public static readonly Goal[] All =
    {
        new("PICK UP A STICK", "WALK UP TO ONE, PRESS E", g => g.Seen(WorldObjectType.Stick) && g.Did("PICK UP:stick")),
        new("MAKE A CRUDE AXE", "HOLD THE STICK, FACE A FLINT, E", g => g.Seen(WorldObjectType.CrudeAxe)),
        new("CHOP DOWN A TREE", "FACE A TREE WITH THE AXE: E E E", g => g.Did("CHOP:tree")),
        new("SPLIT THE LOG", "CHOP THE FALLEN LOG INTO BOARDS", g => g.Did("CHOP:log")),
        new("BUILD A TABLE", "LIFT THE BOARDS, E ON OPEN GROUND", g => g.Seen(WorldObjectType.Table)),
        new("MAKE A STONE HAMMER", "STICK + STONE. Q PICKS HAMMER", g => g.Seen(WorldObjectType.StoneHammer)),
        new("BREAK A BOULDER", "HAMMER IT FOR STONE AND FLINT", g => g.Did("BREAK:boulder")),
        new("GATHER FIBER", "CUT TALL GRASS: SICKLE OR AXE", g => g.Seen(WorldObjectType.Fiber)),
        new("TWIST SOME ROPE", "HOLD FIBER, THEN HOLD E", g => g.Seen(WorldObjectType.Rope)),
        new("MAKE A HOE", "BRING THE TABLE STICK, STONE, ROPE", g => g.Seen(WorldObjectType.Hoe)),
        new("PLANT SEEDS", "TILL GRASS WITH THE HOE, PLANT", g => g.Did("PLANT:soil")),
        new("HARVEST GRAIN", "WILD OR GROWN: EMPTY HANDS, E", g => g.Seen(WorldObjectType.Wheat)),
        new("BUILD A KILN", "TABLE: SWITCH TO KILN, BRING PARTS", g => g.Seen(WorldObjectType.Kiln)),
        new("SMELT COPPER", "GREEN ROCK + HAMMER, THEN THE KILN", g => g.Seen(WorldObjectType.CopperIngot)),
        new("BUILD A CART", "TABLE: SWITCH TO CART, BRING PARTS", g => g.Seen(WorldObjectType.Cart)),
    };

    public int Index { get; private set; }
    public Goal Current => Index < All.Length ? All[Index] : null;
    public event Action<Goal> Completed;

    public bool Did(string tag) => _did.Contains(tag);
    public bool Seen(WorldObjectType t) => _seen.Contains(t);

    public Goals()
    {
        Interactions.Performed += (actor, tag, _) => { if (actor is Player and not Villager) _did.Add(tag); };
    }

    public void Update(Player player, WorldObjectMap objects, float dt)
    {
        if (player.HeldType is { } h) _seen.Add(h);
        if (player.Hitched is { } c) _seen.Add(c.Type);
        if ((_scan -= dt) <= 0 && objects != null)
        {
            _scan = 0.5f;
            foreach (var (_, _, o) in objects.AllObjects())
                if (!o.IsNatural) _seen.Add(o.Type);
        }
        // Finish the current goal, then skip any later ones already met.
        while (Current is { } g && g.Done(this))
        {
            Index++;
            Completed?.Invoke(g);
        }
    }
}
