# Tech tree: what's built (updated 2026-12-23)

Design: `tech-tree.md`. All objects, rules and station recipes live in one data file,
`TileGame/Content/data/game.json`. The player and villagers both act through
`TileGame/World/Interactions.cs` (the `(held, target) -> outcome` table), so anything one can
do, the other can.

Check it all with `cd TileGame && NP_SIM=1 dotnet run` (183 checks: tiers 0-4, the beast, networks, villager jobs, big structures and kits, houses, swings and falling, bodies, worldgen over 40 seeds; real map).
Watch it with `NP_DEMO=village NP_SCRIPT=../tools/village_demo.txt` (a pre-built settlement),
or `NP_WORLD=gen NP_SEED=1 NP_SCRIPT=../tools/worldgen_demo.txt` (a generated world).
Play it through with `tools/playtest.sh [seeds]` (see "Playtesting" below).

## Worlds

A plain run makes a new world from a random seed (`World/WorldGen.cs`, after ARCRPG's proc_gen
experiments): cellular-automaton rock, two ridges splitting it into home, middle and far lands,
pockets joined by carved passes, a lake and pond with sand shores. The passes out of home are
locked by a thicket (CLEAR with an axe) and further out by a rockfall (BREAK with a hammer), so
the tiers open the map. Wood, flint and grain at home; clay and reeds on the shores; copper and
tin past the thicket, coal and iron past the rockfall. Trees that would wall a resource in are
cleared (the fewest needed). Every world is checked keys-before-locks
and rerolled if not. F5 makes the next world. `NP_SEED=n` picks one, `NP_WORLD=map` forces the
hand-made map (demos and the sim use it by default), `NP_WORLDMAP=out.png` renders the whole
map and exits, `NP_WORLDTXT=dir` writes it as map text.

## Tools, items, sound

- A carried tool rides slung on your back at 45 degrees (`Entities/ToolCarry.cs`: its upright
  art row-sheared so the shaft is a clean pixel staircase while the head stays exactly as drawn,
  and 4 shaft rows shorter so it sits tight), head up past the shoulder, bobbing and swaying with the step. Putting it to work (CHOP, BREAK,
  HUNT...) or Space brings it into the hands for a three-frame swing (raised overhead, 45 degrees forward, struck; never
  behind the back) in exact quarter turns of the upright and of the same 45-degree shear, the
  shaft 4 rows longer so it reaches into the target tile,
  blade coming down into the target, turning on the character's own hand. Between hits it stays
  in the hands, resting where it struck; walking off slings it again. Small things (flint, rope, wheat) aren't drawn on the body: the hand slot
  shows them.
- One animal, the **beast**: wanders, shies from anyone holding a blade or axe, HALTER it into a
  pack beast (carries 2, hitches to a cart), or HUNT it for hide and meat.
- Sound effects: CC0 (public domain) clips from OpenGameArt packs, listed in ART_PROVENANCE.md;
  events in `Content/sounds/sounds.json`, played by `Core/Sfx.cs` (villagers quieter with
  distance, panned). Recorded demo videos (`NP_RECORD`) get the sound mixed in.

## Controls

E acts. Q picks the next choice when several things are possible. HOLD options need E held
until the bar fills (twist rope, eat, lift a station or boards, hitch a cart, build from a kit,
PACK UP a building). Heavy work takes
swings: a tree 3, a log 2, a boulder or vein 2 (pips on the prompt fill per swing). F1 shows the
dev line (world seed, paint brush).

## Screen

- **Prompt** over your head: `[E] CHOP ...` and `[Q] NEXT: ... 1/3`; corner brackets mark the tile
  E will act on (gold for hold actions). Nothing possible? A dim reason instead: "BREAK NEEDS A
  HAMMER", "HANDS FULL", "NO ROOM HERE".
- **Hand** slot, bottom left: the one thing you carry, or the cart you pull and its load.
- **Panel**, bottom right, when facing a station or holder: plan n/m, what it makes, each
  ingredient with have/need, strike or power needs; shed and cart bays.
- **Goal**, top left: 40 steps in five chapters, Scavenger to Industry, from a stick to a blast
  furnace. Steps already done are skipped; a toast says when one is met.
- **Feedback**: chips fly on each swing, the target shakes, new things hop out (a felled tree
  falls away from you) with a rising "+1 LOG". Station and shed contents stay in the panel, not
  piled on the sprite; carts and minecarts show their load in the bed.
- **Bodies**: the player and villagers block each other; anything tall in front of a body turns
  see-through. Villager tags show only near you and never cover each other or the UI.

## In

| Tier | Built |
|---|---|
| 0 | stick + flint -> crude axe; chop tree (3 swings) -> stump + log + stick, the tree falls away from you (stumps regrow); chop log (2 swings) -> boards (count = axe yield); 4 boards -> table |
| 1 | stone, clay, copper/tin veins, tall grass, reeds, wild grain; stone axe, stone hammer, sickle (same two-item combo, Q picks); twist fiber -> rope (hold); kiln; hoe -> till -> plant -> sprout -> crop -> ripe (watering doubles speed); harvest by hand -> wheat in hand + seeds; REAP with a sickle -> wheat and the crop replants; clay jug (fill at water, water crops, pour into stations); cart (4 bays, slower when loaded); wild beasts graze and wander, rope + beast (hold) -> pack beast: 2 bays, LEAD it (no slowdown) |
| 2 | beast (shies from a blade or axe; a hit stuns it) -> HUNT (3 swings) -> hide + raw meat; roast meat at the kiln (eat: heals 4); tannery: hide + water (POUR from a jug or skin, or piped) -> 2 leather; loom: 4 fiber -> cloth; waterskin (leather + rope): 3 waterings a fill; hut kit (boards + cloth + rope) -> PITCH a hut; tin, bronze; forge (deposit, then STRIKE); bronze axe, bronze pick; water wheel; storage shed; villagers: a hut standing empty draws a wanderer, who walks in from the map's edge and waits by it; recruit with wheat only with a free hut near (they move in); a tool gives a job: axe = woodcutter, hammer/pick = miner, sickle = farmer; shown any item = hauler (stocks sheds and stations, never carts or beasts); workers stop with "PILE FULL" rather than bury the place in their main output (logs and boards, ore, wheat; the stick a felled tree drops or a boulder's flint just lies about); haulers serve the whole village (18 tiles from home) |
| 3 | coal seams (hammer), iron veins (bronze pick only); iron ingot (kiln: ore + coal); steel (forge: iron + coal); steel axe (12 boards a log) and steel pick: a steel edge takes a swing fewer at every job; rail + minecart; sawmill; copper pipes: a run touching water carries it, fills any station that needs water beside it and waters crops beside it |
| 4 | belts; steam engine (forge: steel + copper): load coal, needs water beside it (open or piped), burns a coal per 60 s; iron shafts carry its power (or a wheel's) along the run to every machine beside it; blast furnace: powered, smelts iron alone |

Also: gather loose stackables onto the stack in hand (STACK, e.g. coal); stations with many plans
offer SWITCH TO next and BACK TO previous; anything that can't be done yet shows dimmed with why
("RECRUIT: NEEDS A FREE HUT NEARBY"). Animals respawn where they were found, out of your sight.

## Big structures and kits

Small stations (table, kiln, forge, loom) stay one tile and are LIFTed whole. Anything bigger
stands on several tiles and moves as a one-tile kit, carried overhead like a log:

| Structure | Footprint | Kit (made at) |
|---|---|---|
| hut | 2x2 | hut kit (table) |
| storage shed (6 bays) | 2x2 | shed kit (table) |
| blast furnace | 2x2 | furnace kit (table) |
| water wheel | 2x1 | wheel kit (table); must touch water |
| sawmill | 2x1 | sawmill kit (table) |
| tannery | 2x1 | tannery kit (table) |
| steam engine | 2x1 | engine kit (forge) |

Holding a kit shows where it would stand: a see-through ghost on a warm tint when it fits, red
when it doesn't (the prompt says why: "NEEDS 2x2 CLEAR", "NEEDS WATER BESIDE IT"). The footprint
always takes in the tile you face and reaches away from you, sliding sideways to fit. Hold E to
BUILD (PITCH for a hut). An empty building PACKs UP back into its kit (hold E); a loaded one says
"EMPTY IT FIRST", a lived-in hut "SOMEONE LIVES HERE". Every tile of a big building is the
building: face any part of it, and belts, shafts, pipes and water count along any side; its
output comes out along its sides, onto a belt leading away if there is one. In `game.json`:
`"size": [w, h]` and `"kit"` on the structure, `"builds"` on the kit.

## Houses, a tile at a time

`World/Houses.cs`. The workbench (from the table: 2 boards, rope) makes the pieces, four to a batch
except doors and windows: wattle (2 sticks, clay) and thatch (3 fiber) to start, then plank walling
and shingles (2 boards each), then stone blocks (2 stone, clay) and slates (2 stone), and footing
(2 stone). A house starts as footing laid flat like rail (LAY FOOTING; you walk on it): that is its
real size on the ground. Then it goes up from there, a piece off the stack in hand onto the tile you
face (BUILD WALL / BUILD ROOF), and everything stands on something (since 2026-12-24):
- a wall only on footing: on the footing's front row (nothing but ground in front of it) or on top
  of another wall. A house goes up from the front.
- a roof only on a wall or another roof ("NOTHING TO HOLD IT UP"). The house is seen from the front
  and above, so the roof leans back past the footing over the ground behind, as many rows as the
  wall is tall ("TOO FAR PAST THE WALLS"). That ground stays open: you walk behind the house under
  its roof, which draws over you and turns see-through, like a tree's canopy.
- pieces come down from the top ("TAKE DOWN WHAT'S ON TOP FIRST"): hold E on a piece with empty
  hands (or holding more of the same) to TAKE it DOWN onto the stack. The footing stays (TAKE UP). A door is fitted with
FIT DOOR on a wall's bottom row, off the corners; a window needs two wall tiles side by side, off
the corners. TAKE DOOR / TAKE WINDOW lift them off again first.

Every piece picks how it's drawn from its neighbours, whatever its material:
- roof: no roof above is the ridge (see-through above its cap), no roof below is the eave, between
  is the slope; ends take edge pieces. Roofs side by side join when they're the same kind of row,
  or when the roof above them already joined, so a wing built out in front keeps one roof whose eave
  runs into it, while roofs of different heights that only touch meet as two roofs with their own
  corners.
- wall: left edge, right edge, middle (or a single post-to-post tile), upper storey or bottom row;
  a wall right under a roof sits in the eave's shadow.
- footing: joins its neighbours like tilled ground; an open side ends in a kerb.
A door or window that no longer fits after a change drops off onto the ground. No wall goes under a
door, and nothing is built where it would wall you in.

A group of pieces where every column runs roof over wall, its walls on footing, and there's a door
on its bottom row is a house: a toast says so with its footing's size ("HOUSE 5x3: ROOM FOR 3").
It's a home like a hut, with room for a villager for every four tiles of footing: a free house draws wanderers and takes recruits. A house someone lives in
can't be taken down or built onto in a way that stops it being a house. Huts stay: a hut kit is
still the quick early shelter. Art: `tools/house_art.py` (sheets of 4 columns: left, middle, right,
single; roof rows ridge/slope/eave, wall rows upper/bottom; `--preview DIR` draws a sample street).

## Renewal

Nothing the tree needs runs out for good. A mined-out vein regrows to what it was (150 s); tin
veins give 3. Trees and boulders come back where the world first had them, out of sight and never
on built or laid ground. Clay is DUG with a hoe from any bare shore, stone QUARRIED with a hammer
from a cliff face (stand below it, facing up). Rail, belt, pipe and shaft stacks can be dropped.

Nothing walls the player in. A blocking output (a kiln, a cart, a log, a kit) never lands where it
would cut the player off from ground they can reach, and a station's never leaves a station or
holder with fewer than two open sides (if there's no such room near, it goes further out, and only
with nowhere else at all does it take a station's last side); a station put out (a workbench off
the table) gets two open sides of its own the same way. Trees, boulders and beasts never come back
where they'd cut the player off either. Beasts move on out of passes and gaps (and out of any spot where they'd stand between the
player and some ground) and make their home on open ground. Villagers with nothing to do step out
of passes and dead ends; push against one that stands in your way and after a moment they step
aside, or the two of you squeeze past each other in a one-tile pass.

## Playtesting

`NP_SCRIPT=play NP_SEED=n NP_FAST=1` runs `Dev/Playthrough.cs`: a bot that plays all 40 goals on
a generated world with the real controls, reading what to do from `game.json` (rules, station
plans, kits) rather than a script, and prints each goal's game time. Like a player, it moves a
wheel that got built in, runs a shaft on to find room, and chops, breaks or hunts its way through
to a tool or vein that got cut off. `tools/playtest.sh [seeds]` runs seeds 1-12 (four at a time,
about a minute and a half) and tabulates goals reached, time and where it got stuck. Of seeds 1-24,
all 24 reach every goal and see the furnace smelt (2026-12-24, with houses on footing; earlier
runs had seed 11 stick when beasts stood in the pass to the coal, and seed 13's engine run dry at
the very end). A full run is about 30-50 minutes of game time (kiln ~1 min, forge ~7, house ~13,
steel ~22, blast furnace ~37).

Digging into a failed run: `NP_TRACE_BLOCK=1` says what stands in the way when the bot can't reach
something (with a local map, and the whole map with reachable ground marked when it goes round in
circles); `NP_WATCH=x,y[,r]` reports everything done at or appearing within r of a tile, and by
whom; `NP_TRACE_SITE=1` shows why sites for big structures were turned down; `NP_PROF=1` reports
time per part of the update when a script ends.

## Checking graphics

- `NP_GFXCHECK=1` reports at exit: HUD boxes overlapping or off screen, loose items crowding
  (two on a tile, four in a 3x3), the player hidden behind something tall, and map cells that
  don't link up (terrain standing alone or joined only by a corner, rail to nowhere).
- `NP_SCRIPT` demos can use `goto X Y [DIR]` (shortest open path) and `act LABEL [n]` (choose
  that option and press E n times); `NP_TRACE=1` prints the tile, prompt and faced tile per step.
- `NP_SHOT_AT=60,240,...` with `NP_SHOT=x.png` saves one screenshot per listed frame.
- `NP_SCRIPT=scratch` builds a village from the bare map with the real controls (Dev/FromScratch.cs
  writes each step from the world as it is: crude axe, table, stone axe, loom, cloth, four huts, a
  wanderer recruited for each as woodcutter, fiber hauler, farmer and board hauler, a field, a shed;
  about 5 minutes of game time). `NP_RECORD_EVERY=2` records it as a 2x time-lapse (2.5 min); `NP_FAST=1`
  runs it with no recording in about a minute.
- `tools/tier0_demo.txt` plays tiers 0-1 from a fresh start (stick to boulder, ~40 s);
  `tools/village_demo.txt` with `NP_DEMO=village` shows the settlement (rail, wheel, belts, recruiting);
  `tools/industry_demo.txt` with `NP_DEMO=village NP_WARP=29,18` shows steam, shafts, pipes, the
  tannery, a farmer, a pack beast and a miner;
  `tools/kits_demo.txt` with `NP_DEMO=village NP_WARP=27,15` builds a wheel from its kit (red ghost
  away from water first) and packs up an empty hut and pitches it elsewhere.
- `NP_DEMO=houses` is the village plus a street of houses built a tile at a time (thatch over
  wattle; a two-storey shingle and plank house; an L-shaped slate and stone house with a wing),
  a workbench, and the player holding thatch to build more.
- `NP_DEMO=build` clears a building site beside the village with stacks of footing, wattle and
  thatch, a door and two windows; `tools/house_demo.txt` builds a 5x3 house there a tile at a time:
  footing, two storeys of wall, a window, three rows of roof from behind, a walk behind it, the door.

## Not yet (deliberately)

- Tier 5 (generators, power lines, drones): the doc's own advice is to decide the ceiling first.
- "Assign route" UI: minecarts take the only line they're on.
- Specialists that improve with time; thirst/hunger (food only heals for now).
- One art style since 2026-12-24 (the gritty "blend" art; the flat ARC style and F2 are gone).
  Machines are weathered like the rest of the world (soot, grime, rust runs, coursed stone: `grime`, `soot`, `rust_streaks`, `masonry` in
  `tools/tech_art.py`).
