using System;
using System.Collections.Generic;
using System.Linq;
using TileGame.Entities;
using TileGame.World;

namespace TileGame.UI;

// The guided path through the tech tree (tech-tree.md tiers 0-4): one goal shown at a time,
// each finished by something the player actually does (an action tag from Interactions) or by
// something now existing in the world. Goals already met are skipped, so the order is a guide,
// not a gate.
public sealed class Goals
{
    public sealed record Goal(string Tier, string Title, string Hint, Func<Goals, bool> Done);

    private readonly HashSet<string> _did = new();      // action tags the player has performed
    private readonly HashSet<WorldObjectType> _seen = new();   // things that have existed (held or in the world)
    private bool _engineOn, _recruited, _employed, _house;
    private float _scan;

    private const string T0 = "SCAVENGER", T1 = "SETTLER", T2 = "ARTISAN", T3 = "PROTO-INDUSTRY", T4 = "INDUSTRY";

    public static readonly Goal[] All =
    {
        new(T0, "PICK UP A STICK", "WALK UP TO ONE, PRESS E", g => g.Seen(WorldObjectType.Stick) && g.Did("PICK UP:stick")),
        new(T0, "MAKE A CRUDE AXE", "STICK IN HAND, E ON A BLACK FLINT", g => g.Seen(WorldObjectType.CrudeAxe)),
        new(T0, "CHOP DOWN A TREE", "FACE A TREE WITH THE AXE: E E E", g => g.Did("CHOP:tree")),
        new(T0, "SPLIT THE LOG", "CHOP THE FALLEN LOG INTO BOARDS", g => g.Did("CHOP:log")),
        new(T0, "BUILD A TABLE", "LIFT THE BOARDS, E ON OPEN GROUND", g => g.Seen(WorldObjectType.Table)),

        new(T1, "MAKE A STONE HAMMER", "DROP THE AXE. STICK + ROUND GREY STONE", g => g.Seen(WorldObjectType.StoneHammer)),
        new(T1, "BREAK A BOULDER", "HAMMER IT FOR STONE AND FLINT", g => g.Did("BREAK:boulder")),
        new(T1, "GATHER FIBER", "CUT TALL GRASS: SICKLE OR AXE", g => g.Seen(WorldObjectType.Fiber)),
        new(T1, "TWIST SOME ROPE", "HOLD FIBER, THEN HOLD E", g => g.Seen(WorldObjectType.Rope)),
        new(T1, "MAKE A HOE", "BRING THE TABLE STICK, STONE, ROPE", g => g.Seen(WorldObjectType.Hoe)),
        new(T1, "PLANT SEEDS", "TILL GRASS WITH THE HOE, PLANT", g => g.Did("PLANT:soil")),
        new(T1, "HARVEST GRAIN", "WILD OR GROWN: EMPTY HANDS, E", g => g.Seen(WorldObjectType.Wheat)),
        new(T1, "HALTER A BEAST", "HOLD ROPE, FACE A BEAST, HOLD E", g => g.Seen(WorldObjectType.PackBeast)),
        new(T1, "BUILD A KILN", "TABLE: SWITCH TO KILN, BRING PARTS", g => g.Seen(WorldObjectType.Kiln)),
        new(T1, "SMELT COPPER", "GREEN ROCK + HAMMER, THEN THE KILN", g => g.Seen(WorldObjectType.CopperIngot)),
        new(T1, "BUILD A CART", "TABLE: SWITCH TO CART, BRING PARTS", g => g.Seen(WorldObjectType.Cart)),

        new(T2, "HUNT A BEAST", "IT SHIES FROM A BLADE: CORNER IT, E E E", g => g.Seen(WorldObjectType.Hide)),
        new(T2, "TAN SOME LEATHER", "TANNERY: A HIDE, THEN POUR WATER", g => g.Seen(WorldObjectType.Leather)),
        new(T2, "WEAVE CLOTH", "LOOM: FOUR FIBER", g => g.Seen(WorldObjectType.Cloth)),
        new(T2, "PITCH A HUT", "TABLE: HUT KIT. HOLD E ON OPEN 2x2", g => g.Seen(WorldObjectType.Hut)),
        new(T2, "RECRUIT A VILLAGER", "A FREE HUT DRAWS A WANDERER: OFFER WHEAT", g => g._recruited),
        new(T2, "PUT THEM TO WORK", "GIVE A TOOL, OR SHOW WHAT TO HAUL", g => g._employed),
        new(T2, "BUILD A FORGE", "TABLE: SWITCH TO FORGE", g => g.Seen(WorldObjectType.Forge)),
        new(T2, "CAST BRONZE", "COPPER + TIN INGOTS IN THE KILN", g => g.Seen(WorldObjectType.BronzeIngot)),
        new(T2, "FORGE A BRONZE PICK", "FORGE, THEN STRIKE WITH A HAMMER", g => g.Seen(WorldObjectType.BronzePick)),
        new(T2, "BUILD A STORAGE SHED", "TABLE: SHED KIT. ONE BAY A MATERIAL", g => g.Seen(WorldObjectType.StorageShed)),
        new(T2, "BUILD A HOUSE", "WORKBENCH: WALLS, A ROOF ON TOP, A DOOR", g => g._house),
        new(T2, "MOVE A BUILDING", "EMPTY IT, HOLD E: PACK UP TO A KIT", g => g.DidAny("PACK UP:")),
        new(T2, "BUILD A WATER WHEEL", "TABLE: WHEEL KIT. HOLD E BY WATER", g => g.Seen(WorldObjectType.WaterWheel)),

        new(T3, "BUILD A SAWMILL", "KIT FROM THE TABLE. BESIDE THE WHEEL", g => g.Seen(WorldObjectType.Sawmill)),
        new(T3, "MINE COAL", "BLACK SEAMS IN THE QUARRY", g => g.Seen(WorldObjectType.Coal)),
        new(T3, "SMELT IRON", "PICK THE RUSTY VEIN, KILN + COAL", g => g.Seen(WorldObjectType.IronIngot)),
        new(T3, "LAY A RAILWAY", "FORGE RAILS, LAY THEM, ADD A CART", g => g.Seen(WorldObjectType.Minecart)),
        new(T3, "PIPE WATER", "FORGE PIPES, LAY FROM THE WATER", g => g.Did("LAY:PIPE")),
        new(T3, "MAKE STEEL", "FORGE: IRON INGOT + COAL", g => g.Seen(WorldObjectType.SteelIngot)),

        new(T4, "LAY A BELT", "BELTS FEED STATIONS AND SHEDS", g => g.Did("LAY:BELT")),
        new(T4, "BUILD A STEAM ENGINE", "FORGE: ENGINE KIT, STEEL + COPPER", g => g.Seen(WorldObjectType.SteamEngine)),
        new(T4, "FIRE IT UP", "COAL IN, WATER BESIDE IT", g => g._engineOn),
        new(T4, "RUN A SHAFT", "SHAFTS CARRY POWER TO MACHINES", g => g.Did("LAY:SHAFT")),
        new(T4, "BUILD A BLAST FURNACE", "2x2 KIT. POWERED: SMELTS ALONE", g => g.Seen(WorldObjectType.BlastFurnace)),
    };

    public int Index { get; private set; }
    public Goal Current => Index < All.Length ? All[Index] : null;
    public event Action<Goal> Completed;

    public bool Did(string tag) => _did.Contains(tag);
    public bool DidAny(string prefix) => _did.Any(t => t.StartsWith(prefix));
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
            {
                if (!o.IsNatural) _seen.Add(o.Type);
                if (o.Info.Fuel != null && o.On) _engineOn = true;
            }
            if (Houses.All(objects).Count > 0) _house = true;
            foreach (var v in Entity.Bodies?.Invoke().OfType<Villager>() ?? Enumerable.Empty<Villager>())
            {
                if (v.Hut != null) _recruited = true;
                if (v.Job is Villager.Role.Worker or Villager.Role.Hauler) _employed = true;
            }
        }
        // Finish the current goal, then skip any later ones already met.
        while (Current is { } g && g.Done(this))
        {
            Index++;
            Completed?.Invoke(g);
        }
    }
}
