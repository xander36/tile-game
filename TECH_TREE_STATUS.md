# Tech tree: what's built (2026-12-22)

Design: `tech-tree.md`. All objects, rules and station recipes live in one data file,
`TileGame/Content/data/game.json`. The player and villagers both act through
`TileGame/World/Interactions.cs` (the `(held, target) -> outcome` table), so anything one can
do, the other can.

Check it all with `cd TileGame && NP_SIM=1 dotnet run` (72 steps, tiers 0-4 plus villagers, real map).
Watch it with `NP_DEMO=village NP_SCRIPT=../tools/village_demo.txt` (a pre-built settlement).

## Controls

E acts. Q cycles when several things are possible (shown as `Q 1/3`). "(HOLD)" options need
E held until the bar fills (twist rope, eat, lift a station, hitch a cart).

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

## Not yet (deliberately)

- Leather/tannery, loom/cloth, pack animals, pipes/aqueducts, steam engine, power lines,
  generators, drones: tiers 2-5 extras. The doc's own advice: decide the tier ceiling first.
- "Assign route" UI: minecarts take the only line they're on, no route picking yet.
- Villager specialists that improve with time; shelter requirement for recruits.
- New tools have blend art only; ARC style borrows it.
