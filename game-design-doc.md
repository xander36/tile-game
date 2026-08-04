# No Pockets — Design Doc v0.1

*Top-down, tile-based survival/crafting game*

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
