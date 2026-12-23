# No Pockets — Design Doc v0.2

*Top-down, tile-based survival / town-building game where everything moves by hand*

## v0.2 Direction (2026-12-22)

No Pockets now builds on **what Tilebreaker learned** instead of starting its world from scratch. Tilebreaker
spent 50 commits learning how a GBA-era top-down world fits together: paths that autotile into any
shape, ponds and seas with banks, cliffs raised in levels, trees that pack into forests, houses that
stretch to any size and break whole. No Pockets gives every one of those systems a job, and draws
them all in **new, original art** (the art plan lives with Tilebreaker).

### Pitch

You arrive in a wild valley with nothing, and nothing to put it in. Chop, haul, dig and build a camp
into a village. Every settler you attract has no pockets either, so the village becomes a moving
chain of people each carrying one thing. If it isn't in someone's hands, it's on the ground where
everyone can see it.

### What each Tilebreaker system becomes

| Tilebreaker system | Its job in No Pockets |
|---|---|
| Path brush (autotiles into any shape) | **Roads.** Heavy loads are slow on grass and full speed on path. Carts (the v0.1 escape valve) only roll on path. Laid one gravel load at a time. |
| Paving / cobble brushes | Tier-2 road made of cut stone. Settlers prefer it. A paved square is a milestone. |
| Tall grass | Fibre (cut with a blade, twist into rope). At night creatures hide in it, and the existing hide-your-legs drawing hides them too. |
| Trees + forest packing | **Wood.** Chop leaves a stump plus a log (built in v0.1). Stumps regrow. Saplings are carried and planted, and Tilebreaker's packing grid decides the legal spots, so planted groves look like real forests. |
| Pond (2x2 blocks) | **Digging.** A shovel dig on a 2x2 block leaves a pit plus a **dirt load** you must carry away. A pit touching water floods. Water fills buckets (crops, clay, putting out fires). |
| Cliffs (levels, 2x2 blocks) | **Terraforming = defence.** Drop dirt loads on a block to raise it a level, dig to lower it. Creatures can't climb a cliff face, so cliffs are your walls. A cave entrance in a level-1 face opens a mine. |
| Sea + sand bars | Map edge and coast biome. Sand for glass later. |
| Fences, log fence | Built post by post. Stop creatures. Needs a gate piece. |
| Any-size house + roof/wall/door/window parts | **Build sites.** Right-drag a footprint and it becomes a blueprint whose deposit slots scale with its size (walls cost boards, roof costs thatch). Bigger house, more settlers. Doors and windows are parts you carry in. |
| Rocks, boulders | Too heavy to lift, so you push them. A pick breaks them into stones. |
| Signs | **The logistics language.** Write a material on a sign ("LOGS") and settlers deliver that material there. |
| Whole-structure breaking | Taking a building down refunds most of its materials, as piles on the ground. |
| Saves (object layer + player) | Already what v0.1 asked for: no inventory array, just the world. |

### Settlers (the hook)

- A finished house attracts a settler; bigger houses hold more.
- **You give a settler a job by handing them what you're holding.** An axe makes a woodcutter, a
  shovel makes a digger, empty hands make a hauler. No menus: the one-slot rule is also the job UI.
- Settlers read signs. Haulers move loose items to the matching sign. Woodcutters chop near their
  house and drop logs at the nearest LOGS sign.
- They carry one thing too, so roads, sign placement and stockpile layout are the late-game puzzle.

### Day and night

- Night brings creatures out of tall grass, forest edges and caves. The existing ooze and rat are the
  first two.
- Light is a held torch (so you carry nothing else: the v0.1 trade-off) or a placed campfire or
  lantern with a radius.
- You fight with whatever you hold. An axe hits hard and a stick hits weakly. Nothing carried overhead
  can be used to fight (this settles the v0.1 open question).
- Fences and cliffs block creatures, and settlers go indoors at night.

### Progression milestones

1. **Camp:** stick + flint → axe, the first log, boards, a table (all built in v0.1).
2. **Shelter:** the first house build site; survive the first night.
3. **Hamlet:** 3 settlers, a working sign, a road.
4. **Workshop:** stations beyond the table (kiln, forge), carts.
5. **Village:** a paved square, a well, a bridge over the river. Valley exits open new biomes
   (deep forest, rocky highlands, coast).

### World

The valley is **procedurally generated out of Tilebreaker units**: forest packing for woods, pond
blocks for lakes, cliff levels for highlands, sea for the coast. No hand-copied maps from any other
game.

### Engine: MonoGame (2026-12-22)

The game stays in MonoGame. Tilebreaker (browser, private) stays the **lab**: it studies how
top-down worlds fit together and checks new art. Its rules come across as data and small C# systems.

- **Why MonoGame:** it ships real desktop builds for Windows, Mac and Linux and suits Steam. It is
  also the route to consoles (MonoGame's console platforms are open to registered developers). A
  browser game is easier to share as a link, but reaching consoles from JavaScript means a port.
- **Cost:** Tilebreaker's runtime rules (133 KB of JS) don't come for free. Quarter tiles remove most
  of them, though: diagonal bridges, edge ownership, borrowed pieces, 2x2 block limits and synthetic
  half-tiles were all workarounds for whole-tile art. What's left to port is small: tree
  packing, the building grammar, cliff levels and fences.
- **Quarter-tile terrain is in (2026-12-22):** `World/QuarterTerrain.cs`, with sheets generated by
  `tools/quarter_art.py` (two styles, ARC and blend; F2 switches in game). Map codes in layer0 are
  `p` path, `s` sand, `c` stone, `w` water. Lower-priority materials run under higher ones where they
  meet. Dev painting: keys 1-4 pick a material, left mouse paints, right mouse erases.
- **Checks:** `python3 tools/quarter_art.py --check` verifies every quarter piece against drawing
  whole random grids directly. A screenshot mode (`NP_SHOT=out.png`, `NP_STYLE`, `NP_WARP=x,y`,
  `NP_SHOT_FRAMES`, run under `xvfb-run`) lets the game's own output be compared with the generator:
  0 mismatched pixels on 2026-12-22.
- **This repo only ever holds original art.** Every image is listed in `ART_PROVENANCE.md`, and the
  local pre-commit hook refuses anything that isn't.

### Phases

- **P0, hygiene:** done 2026-12-22 (ripped sheet untracked, provenance list, pre-commit hook),
  apart from the git-history question.
- **P1, quarter terrain + styles:** done 2026-12-22 for path, sand, stone and water in two styles.
  Next: more materials (tilled soil, tall grass, shallow water), quarter cliffs drawn in ARCRPG's
  top/side wall convention, and a decision on diagonal touches.
- **P2, structures in the chosen style:** trees with forest packing, fences, the any-size house kit,
  rocks. The rules port from Tilebreaker; the pixels are new.
- **P3, carry gameplay on the new world:** the v0.1 systems below, in a generated valley.
- **P4, terrain verbs:** shovel and dirt loads (ponds, cliffs), laying path, planting, fences.
- **P5, build sites:** the any-size house as a deposit blueprint; stations.
- **P6, settlers, signs and night.**
- **P7, release builds:** desktop first. Before anything public: an art-gate pass against the
  reference tiles, and an IP lawyer's look if it's commercial.

### Rules table as data

v0.1's `CraftingRules.cs` dictionary becomes a JSON file, matched order-independently, so the
Stick + Flint / Flint + Stick duplicate goes away:

```json
[
  {"held": "stick",  "target": "flint", "verb": "COMBINE", "held_after": "crude_axe", "target_after": null},
  {"held": "crude_axe", "target": "tree", "verb": "CHOP", "target_after": "stump", "spawn": "log"},
  {"held": "crude_axe", "target": "log",  "verb": "CHOP", "target_after": {"board_stack": 4}},
  {"held": "shovel", "target": "@ground", "verb": "DIG", "terrain": "pit", "spawn": "dirt_load"},
  {"held": "dirt_load", "target": "@ground", "verb": "RAISE", "terrain": "cliff+1", "held_after": null},
  {"held": "crude_axe", "target": "@settler", "verb": "GIVE", "settler_job": "woodcutter"}
]
```

---

# v0.1 systems (still current unless v0.2 says otherwise)

## Core Concept
A top-down, tile-based survival/crafting game (Don't Starve-like loop) with **no traditional inventory**. The player can carry exactly **one object at a time** — a tool or a large object — similar to Zelda's Power Bracelet mechanic. Every pickup is a deliberate trade-off, not a checklist addition.

---

## Core Design Pillars

1. **One-slot carry rule.** The player has a single `heldObject` slot. No stacking inventory, no menus.
2. **The world is the inventory.** Materials, tools, and stockpiles live on the ground as physical, visible objects.
3. **Crafting is spatial, not menu-driven.** Combining items happens by proximity + contextual prompts, not a crafting UI.
4. **Every action is a trade-off.** Carrying a tool means not carrying your yield. Carrying a torch means not carrying a weapon.

---

## Carry System

- Player state: `heldObject: ObjectType | null`
- Interactions are derived from `(heldObject, targetObject, targetState)` — ideally implemented as an external rules/data table rather than hardcoded per-item logic, so recipes can scale without new code.
- Interaction target = the tile the player is **facing** (not just any adjacent tile), so players can be precise when multiple objects are nearby.
- Contextual prompt UI updates live as the player moves/turns: "Pick up", "Combine", "Deposit", "Build", etc.

---

## Confirmed Crafting Progression (early game)

1. **Stick** — raw material, found on ground, single-carry.
2. **Flint** — raw material, found on ground, single-carry.
3. **Crude Axe** — made by field-combining Stick + Flint (no station required). This is the tutorial moment: teaches pickup, proximity-combine, and commit-to-craft in one action.
4. **Tree → Log tile**: chopping a tree (while holding Axe) turns the tree into a stump and drops a **Log tile** (large object, its own grid tile).
   - Player can pick up the Log directly (must drop Axe first) to carry it whole to a build site (e.g., palisades, raw structures, bonfire fuel).
   - OR chop the Log again (while holding Axe) to convert it into a **stack of Wood/Boards**.
5. **Wood/Board Stack** — a stack tile (e.g., "3 boards") that can be carried as one large object (whole stack) OR peeled off one unit at a time. Stack size may scale with tool tier later (better axe = bigger yield per log).
6. **Table** — first **station**. Built by depositing boards at a chosen location (e.g., costs 4 boards). Unlocks station-based crafting (recipes too complex for two-item field combination).

### Field Crafting vs Station Crafting
- **Field crafting**: two raw objects combined by proximity, no station needed (Stick + Flint).
- **Station crafting**: requires standing at a fixed structure (Table); supports multi-ingredient recipes via a deposit system.
- Stations should hold **generic recipe slot data** (not hardcoded per station type) to scale cleanly to future stations (forge, tannery, etc.):
  ```
  recipeSlots: [
    { material: "boards", required: 4, current: 2 },
    { material: "flint", required: 1, current: 0 }
  ]
  ```
- Player deposits one held material at a time into a station; when all slots are filled, station produces the result as a new pickup-able object.

---

## Stacking / Bundling

- Stacks (wood, stone, etc.) preserve the one-object rule while reducing tedious back-and-forth trips.
- A stack is treated as a single large object for carry purposes, but can be partially drawn from (take 1 board from a 3-stack).
- Future: crafted "bags" or carts could raise stack capacity or let players haul multiple material types at once (see Escape Valve below).

## Escape Valve (future consideration)
- A **cart/travois**: a large carryable object with a small internal capacity (3–5 slots), unlocked mid-game. Softens the one-object constraint once the player has invested in it, without breaking the core rule (it's still one object being carried — it just happens to hold things).

---

## World Object System

### Grid Structure
- Standard 2D tile grid: terrain layer (walkability, type) — static.
- **Separate object layer** on top: each cell references 0 or 1 world object (tree, stump, log stack, table, etc.).

### World Object State Machine
Most world content is a single object transforming through states, not separate objects:
- Tree → Stump → (regrowth logic, later)
- Log tile → chopped → Board stack (decrementing) → empty
- Table (empty) → Table (partially loaded) → Table (recipe complete, awaiting collection)

Each world object needs:
- `type`
- `state`
- `interactionSet` (valid verbs given current state: chop, pick up, combine, deposit)
- `capacity/progress` value where relevant (stack count, recipe slots filled)

### Natural vs Constructed Objects
- Tag objects as `natural` (trees, rocks, flint nodes — can respawn on a timer/regen rule) vs `constructed` (log stacks, tables — persist until consumed/destroyed, never auto-respawn).

---

## Interaction / Proximity Detection

- Adjacency check (4-directional, likely facing-based) run on player movement/interact input.
- Interaction resolves against the **faced tile's object**.
- UI prompt reacts live to what's held + what's faced.

---

## Persistence / Save Format

- No inventory array to serialize — save state is essentially:
  - Snapshot of the object layer (what's sitting where, and its state)
  - Player position, facing direction, and `heldObject`
- Simpler than traditional inventory-based saves.

---

## Open Design Questions (not yet decided)

- Combat: can the player fight while holding a large object (log, stack)? Likely not — ties into the same held-object constraint (e.g., holding a torch vs a weapon at night).
- Recipe discovery: mystery-first-combination vs always-visible recipe list (leaning toward hybrid: discover once, then remembered).
- Combination directionality: does order matter (Stick+Flint vs Flint+Stick)? Leaning toward order-independent for early recipes, reserved for advanced recipes later if desired.
- Failed combination feedback: non-punishing bounce message ("these don't seem to combine") to encourage experimentation.
- Boards vs raw logs: distinct structural roles (boards for upgraded builds, logs for crude builds) vs simple refinement/yield tradeoff — undecided.
- Specialized stations (forge, tannery) — width vs depth of future tech tree not yet scoped.
- Tree regrowth / resource node respawn rules not yet defined.

---

## Engine Requirements Summary (for implementation)

- [ ] Tile grid with separate terrain and object layers
- [ ] World object state machine (generic, data-driven per type)
- [ ] Player single-slot carry system (`heldObject`)
- [ ] Facing-direction-based interaction targeting
- [ ] Contextual interaction UI (pick up / combine / deposit / build)
- [ ] Rules table for `(heldObject, targetObject, targetState) → outcome` (external data, not hardcoded)
- [ ] Stackable object support (partial draw from stack, carry whole stack as one object)
- [ ] Generic station recipe-slot system (deposit-based, multi-ingredient)
- [ ] Natural vs constructed object tagging + respawn logic for natural nodes
- [ ] Save/load: object layer snapshot + player state (no inventory array needed)
