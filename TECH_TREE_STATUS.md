# Tech tree: what's built (updated 2026-12-22)

Design: `tech-tree.md`. All objects, rules and station recipes live in one data file,
`TileGame/Content/data/game.json`. The player and villagers both act through
`TileGame/World/Interactions.cs` (the `(held, target) -> outcome` table), so anything one can
do, the other can.

Check it all with `cd TileGame && NP_SIM=1 dotnet run` (80 checks: tiers 0-4, villagers, swings and falling, bodies; real map).
Watch it with `NP_DEMO=village NP_SCRIPT=../tools/village_demo.txt` (a pre-built settlement).

## Controls

E acts. Q picks the next choice when several things are possible. HOLD options need E held
until the bar fills (twist rope, eat, lift a station or boards, hitch a cart). Heavy work takes
swings: a tree 3, a log 2, a boulder or vein 2 (pips on the prompt fill per swing). F1 shows the
dev line (style, paint brush).

## Screen

- **Prompt** over your head: `[E] CHOP ...` and `[Q] NEXT: ... 1/3`; corner brackets mark the tile
  E will act on (gold for hold actions). Nothing possible? A dim reason instead: "BREAK NEEDS A
  HAMMER", "HANDS FULL", "NO ROOM HERE".
- **Hand** slot, bottom left: the one thing you carry, or the cart you pull and its load.
- **Panel**, bottom right, when facing a station or holder: plan n/m, what it makes, each
  ingredient with have/need, strike or power needs; shed and cart bays.
- **Goal**, top left: 15 steps through tiers 0-1 (stick, crude axe, tree, boards, table,
  hammer, boulder, fiber, rope, hoe, planting, grain, kiln, copper, cart). Steps already done are
  skipped; a toast says when one is met.
- **Feedback**: chips fly on each swing, the target shakes, new things hop out (a felled tree
  falls away from you) with a rising "+1 LOG". Station and shed contents stay in the panel, not
  piled on the sprite; carts and minecarts show their load in the bed.
- **Bodies**: the player and villagers block each other; anything tall in front of a body turns
  see-through. Villager tags show only near you and never cover each other or the UI.

## In

| Tier | Built |
|---|---|
| 0 | stick + flint -> crude axe; chop tree -> stump + log + stick (stumps regrow); chop log -> boards (count = axe yield); 4 boards -> table |
| 1 | stone, clay, copper/tin veins (hammer, 3/2 uses then spent), tall grass and reeds (cut -> fiber, seeds; regrow); stone axe, stone hammer, sickle (same two-item combo, Q picks); twist fiber -> rope (hold); kiln; hoe -> till -> plant -> sprout -> crop -> ripe (timers, watering doubles speed); harvest -> wheat (eat heals); clay jug, fill at water; cart (4 bays, hitch to pull, slower when loaded) |
| 2 | tin, bronze ingot (kiln alloy); forge (deposit, then STRIKE with a hammer); bronze axe (8 boards a log); water wheel (only beside water); storage shed (one bay per material, 24 each); villagers: recruit with wheat, give an axe -> woodcutter, show any item -> hauler of that item |
| 3 | rail (crafted at the forge, laid from a stack, joins up by itself); minecart: load it and it runs the line, unloads into the station at the end, runs home empty; sawmill: water-wheel powered, queues 4 logs, works alone |
| 4 | belts: laid facing the way you face, move one thing a tile every 0.5 s, feed stations and holders, stations push output onto a belt leading away; turn or take up by hand |

Stations are generic: a station is a list of recipes in `game.json`; the plan is chosen at the
station (empty hands cycle, or walking up holding an ingredient offers the next plan that uses it).

## Checking graphics

- `NP_GFXCHECK=1` reports at exit: HUD boxes overlapping or off screen, loose items crowding
  (two on a tile, four in a 3x3), the player hidden behind something tall, and map cells that
  don't link up (terrain standing alone or joined only by a corner, rail to nowhere).
- `NP_SCRIPT` demos can use `goto X Y [DIR]` (shortest open path) and `act LABEL [n]` (choose
  that option and press E n times); `NP_TRACE=1` prints the tile, prompt and faced tile per step.
- `NP_SHOT_AT=60,240,...` with `NP_SHOT=x.png` saves one screenshot per listed frame.
- `tools/tier0_demo.txt` plays tiers 0-1 from a fresh start (stick to boulder, ~40 s);
  `tools/village_demo.txt` with `NP_DEMO=village` shows the later tiers.

## Not yet (deliberately)

- Leather/tannery, loom/cloth, pack animals, pipes/aqueducts, steam engine, power lines,
  generators, drones: tiers 2-5 extras. The doc's own advice: decide the tier ceiling first.
- "Assign route" UI: minecarts take the only line they're on, no route picking yet.
- Villager specialists that improve with time; shelter requirement for recruits.
- New tools have blend art only; ARC style borrows it.
