# No Pockets — Tech Tree v0.1

Every tier below is built entirely from mechanics already scoped in the design doc: single-slot carry, facing-tile interaction, field-combination, generic station recipe-slots, stackable objects, and natural-vs-constructed object tagging. Nothing here requires breaking the one-slot rule — later tiers *fractally reapply* it (NPCs, carts, and belts each carry/hold according to the same core logic, just at larger scale).

---

## Tier 0 — Scavenger (confirmed, current scope)

**New raw materials:** Stick, Flint (natural, ground spawn, single-carry)

**Field crafts (no station):**
- Stick + Flint → **Crude Axe** (held tool)

**World object chains:**
- Tree (natural) + chop (holding Axe) → Stump + **Log tile** (large object)
- Log tile: pick up whole (must drop Axe) → carryable raw log, **or** chop again (holding Axe) → **Board/Wood stack** (stackable object)

**First station:**
- **Table** — built by depositing 4 Boards at a chosen tile. Unlocks station-based (multi-ingredient) crafting.

---

## Tier 1 — Settler

*Theme: leaving pure scavenging behind — cultivation, shaping tools instead of finding them, first "escape valve" from the one-slot rule via containers and animals.*

**New raw materials:**
- Stone (natural, ground/quarry-tile spawn)
- Clay (natural, found near water tiles)
- Copper Ore (natural, found in rocky/hill tiles)
- Fiber/Reeds (natural, found near water or fields)
- Seeds (found in wild grass tiles, or byproduct of harvesting)

**New field crafts:**
- Stick + Stone → **Stone Axe** (upgrade; better yield when chopping — e.g., bigger board stack per log)
- Stick + Stone (different combo prompt) → **Stone Hammer** (needed for some Tier 1 station builds)
- Fiber, held + standing still for a beat → **Twine/Rope bundle** (a bundling action, not a combination — reinforces the "commit time instead of a second item" pattern established for stacks)

**New station: Kiln/Furnace**
- Built at Table (boards + stone) or directly via deposit like Table.
- Recipe slots: `{ material: "copper ore", required: 2 }, { material: "boards" (fuel), required: 1 }` → produces **Copper Ingot** (held item, refined material tier).

**New world object: Farm Plot**
- Player places Seeds on a tilled-dirt tile (tilling = new verb, holding Hoe, target: dirt tile).
- Plot has its own state machine: `planted → growing → ripe` (timer-based, ties into the natural/respawn system already scoped).
- Harvest at `ripe` state (bare hands or Sickle) → food item (single-carry, consumable — first consumable resource).
- New tool: Stick + Flint (different combo, or Stick + sharpened Stone) → **Sickle**.

**New object: Cart/Travois** *(first formal escape valve)*
- Built at Table: Boards + Rope (twine bundle).
- Is a **large carryable object** with its own small internal capacity (3–5 generic slots) — mechanically it's a mini-station that happens to be mobile. Player pushes/pulls it rather than holding it overhead; while attached, player's single "hand" slot is occupied by the cart itself, but the cart's slots let multiple raw materials be moved in one trip.
- New verb: "Load cart" (holding item, facing cart, deposit into next open cart slot) / "Unload cart" (reverse).

**New actor: Pack Animal**
- Found/tamed in the world (goat/ox), led via Rope.
- Has its own small carry capacity (like the cart) but is an independent world actor, not an item — extends hauling without touching the player's own carry rule.
- Ties into future NPC AI patterns (see Tier 2) as the simplest possible "external actor with limited carry."

**New held item: Waterskin**
- Crafted at Table (Leather placeholder until Tier 2, or early version from Reeds/Clay-fired vessel).
- Fill at any water tile (interaction: holding empty waterskin, facing water, "fill" prompt).
- Used to water Farm Plots (speeds `growing` state) or as a drink (basic survival stat, if hunger/thirst systems exist).

---

## Tier 2 — Artisan

*Theme: multi-stage production chains, specialization stations, and the first NPC labor — parallelizing the one-slot bottleneck instead of removing it.*

**New raw materials:**
- Tin Ore (natural, rarer than copper)
- Animal Hide (dropped by killed/hunted animals, large object — must be carried like a log)
- Loose fiber batches (already have Fiber from Tier 1; now consumed in bulk)

**New refined materials:**
- **Bronze Ingot** — Furnace recipe: Copper Ingot + Tin Ingot (2-slot alloy recipe)
- **Leather** — new station **Tannery**: deposit Hide + Water (from waterskin) → Leather (stackable)
- **Cloth** — new station **Loom**: deposit Fiber stack (bulk, e.g. 4) → Cloth bolt (stackable)

**New station: Forge**
- Requires Hammer (held, consumed as a tool-use requirement rather than deposited — i.e., station checks "is player holding Hammer" as a precondition, doesn't consume it).
- Recipe slots: Bronze Ingot × N → **Bronze Axe / Bronze Tools** (better yield/durability tier than Stone tools).
- Establishes the **production chain pattern**: Furnace output (Ingot) becomes Forge input — first case of one station's product feeding another, which is the seed of all later automation.

**New infrastructure: Water Wheel**
- Placed on a river-adjacent tile (world placement, not carried once built — like a station but with a placement precondition on terrain type).
- Acts as a **passive power source**: any station built adjacent to it (e.g., a Mill) processes its recipe queue on a timer without requiring the player to be present for each individual deposit — first mechanic that reduces player round-trips rather than just batching them (stacks) or storing them (cart).

**New building: Storage Shed**
- A stationary, larger-capacity version of a stockpile — visually organized by material type (each "bay" in the shed holds one material's stack, similar to station recipe slots but purely for storage, not crafting).
- Solves the "yard full of loose stacks" clutter problem once material variety increases.

**New actor: Villager (recruitable NPC)**
- Recruited via a shelter + food offering mechanic (a hut built at Table-tier + a Farm Plot yield deposited nearby).
- NPCs use the **same interaction rules as the player**: single-slot carry, facing-tile interaction, can path to a resource, pick it up, carry it to a station/stockpile, deposit, repeat.
- Assignable roles are really just **behavior scripts constrained by the same one-slot logic** (e.g., "Woodcutter" = loop of chop tree → carry log → deposit at shed → repeat). This is the natural endpoint of the interaction rules-table approach from the engine spec — NPCs consume the same `(held, target, state) → outcome` table the player does.

---

## Tier 3 — Proto-Industrial

*Theme: infrastructure that moves objects for you — rail and pipe networks — turning logistics into a design puzzle rather than a walking simulator.*

**New raw materials:**
- Coal (natural, deeper/rockier tiles)
- Iron Ore (natural, rarer than copper/tin)

**New refined materials:**
- **Steel** — Forge recipe: Iron Ingot + Coal (fuel) → Steel Ingot (higher tool/structure tier)

**New station: Sawmill**
- Water Wheel–powered (or later, steam-powered).
- Once "fed" a queue (player or NPC deposits multiple logs into an input bay), it auto-converts logs → boards on a timer without a deposit-per-item requirement — the first station that meaningfully batches beyond a single recipe completion.

**New infrastructure: Rail + Minecart**
- Track tiles (placed like a build/construction object, forms a connected path across the object layer).
- Minecart: a **large object with its own state machine** — `empty → loaded → moving → arrived → unloading`. Player or NPC loads one object onto it at a station; it then autonomously moves along track to a destination station and unloads.
- This is a **large-scale version of the stack/cart mechanic**, applied at the world-traversal level rather than the carry level — same underlying design language (an object that holds/moves other objects), new physical scale.

**New infrastructure: Aqueduct/Pipe tiles**
- Similar object-layer chain to rail, but for liquids (water) — connects a water source tile to distant stations, removing the waterskin round-trip for stations that need water as an ingredient (Tannery, certain Furnace recipes).

**New verb: "Assign route"**
- Player selects a start and end station; the engine pathfinds/validates a connected track or pipe. This is the first true **automation UI** element — a system the player designs once and which runs without further single-slot interactions.

**NPC roles expand:**
- **Haulers** — NPCs specifically assigned to load/unload minecarts or ferry between shed bays and stations, still fundamentally single-slot actors, just given fixed routes instead of open-ended AI.
- **Specialists** — NPCs locked to operating a specific station (Miller, Blacksmith), improving output quality/speed the longer they're assigned.

---

## Tier 4 — Industrial

*Theme: assembly lines and mechanical power distribution — player shifts from hauler to systems architect.*

**New raw materials/refinement:**
- Refined Iron/Steel at scale (same chain as Tier 3, now at higher throughput via Sawmill-style batching stations for metal)

**New infrastructure: Conveyor Belt tiles**
- Object-layer tiles that shift **one held object one tile per tick** in a set direction — mechanically the smallest possible unit of automated movement, a direct scale-down of the minecart concept to per-tile granularity.
- Stations can be placed with input/output sides that connect directly to belts, removing the need for a player or NPC to manually deposit/collect at that station once the belt network is built.

**New mechanic: Assembly Line**
- Multiple stations chained via belts (Furnace → belt → Forge → belt → Assembly station), each consuming the previous one's output automatically.
- This directly formalizes the "production chain" pattern introduced in Tier 2 (Furnace feeding Forge), now made physically automatic instead of requiring a player/NPC to carry the intermediate ingot by hand.

**New infrastructure: Steam Engine + Mechanical Power (belts/shafts)**
- Replaces the single-station Water Wheel model with a **distributable power source** — one engine can power multiple connected stations via a power-line object layer, similar in spirit to rail/pipe but carrying "power" instead of physical objects.

**Player role shift:**
- The player is now primarily **laying track, belts, and power lines**, and intervening by hand mainly for: unique/rare items, combat, exploration, and fixing broken links in the network. The one-slot rule remains fully intact for the player at all times — it simply matters less for *bulk* production, and matters *more* for precision moments (carrying a single rare component to the one station that needs it).

---

## Tier 5 — Advanced / Automation Era *(optional ceiling — decide if you want to cap before this)*

*Theme: electrification and full automation; the civilization's logistics run without the player, but the player's personal bottleneck (still one slot) becomes the defining trait of what only a *person* can do.*

**New infrastructure:**
- **Generator station** (coal/steam → electricity) + **power line network** (upgrade of Tier 4 mechanical power, longer range, more connections).
- **Self-loading stations** — belts feed directly into station input bays with no manual deposit step at all once built.
- **Automated minecarts/drones** — full point-to-point automation without NPC haulers, freeing villagers for specialist/service roles instead of logistics.

**Design payoff:**
- By this tier, the *civilization* effectively has no single-carry bottleneck — but the *player character* still does. This creates a clean late-game identity: the player becomes the one who goes where the automation can't (exploration, combat, rare-resource retrieval, manual repair/rerouting), while the systems they built run the bulk economy. The core mechanic never breaks; it just becomes the specific niche only the player fills.

---

## Cross-Tier Notes for Implementation

- **Every new station is just new recipe-slot data**, not new station logic — Furnace, Tannery, Loom, Forge, Sawmill, Assembly stations all reuse the generic `recipeSlots` structure from the engine spec.
- **Carts, pack animals, minecarts, and belts are all variations of "an object/actor that holds objects and moves them"** — differing in capacity, autonomy, and movement granularity (per-tile for belts, per-track-segment for minecarts, player-led for carts/animals). Worth implementing as a shared base type early rather than four separate systems.
- **NPCs reuse the player's interaction rules-table.** The single-slot carry system was designed as external data from the start specifically so it could be driven by AI as well as player input — Tier 2+ depends on this holding true.
- **Natural vs. constructed tagging** (from the engine spec) now needs to extend to ore veins, coal deposits, and animal spawns, each with their own respawn/depletion rules, since Tier 1+ leans on renewable-but-finite resource nodes rather than the infinite-feeling early game.
- **Recommend deciding the tier ceiling before deep implementation** (Proto-Industrial vs. full Advanced/Automation) — Tiers 3–5 require the object layer to support *moving* objects (belts, carts, rail) in addition to the static objects everything through Tier 2 needs, which is a meaningfully bigger engine lift than anything scoped so far.
