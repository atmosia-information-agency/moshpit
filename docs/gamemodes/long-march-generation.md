# Long March generation notes

See the [live playtest](long-march.md#local-playtest) or [paused preview](../structures.md#long-march-preview).

## Department clusters

The playtest uses Room Lab's **Domain walls** at full scale. Each architectural setting switches
between two levels on opposite sides of its own smooth noise contour. The lattice spacing is 320
tiles and the jump strength is 70%. The six regional presets still blend over 14 tiles. A region's
favored room theme overrides the shuffled card 75% of the time. Corridors can start even when the
neighboring hall already runs in the same direction.

![Three 384 by 384 tile plans before and after the change. Seed 42 has large banks of corridors, seed 3 has dense department blocks and seed 9 has long security rooms.](long-march-districts.png)

The comparison uses seeds 1, 2, 3, 4, 9, 42, 127 and 396. Each plan covers tiles −192 through 191
on both axes before furnishing. Count each pair of distinct rooms once if their floor tiles are
two cardinal steps apart. For the area samples, divide each plan into 32 × 32 squares. Count a
square as mostly passages when rooms occupy less than 5% of its walkable floor.

| Measure | Previous layout | Domain walls |
| --- | ---: | ---: |
| Neighboring room pairs with the same theme | 44.4% | 59.8% |
| Squares that are mostly passages | 4.1% | 12.6% |
| Squares over 80% room floor | 17.6% | 20.4% |
| Rooms at least 100 tiles long | 52 | 53 |
| Halls at least 100 tiles long | 231 | 269 |
| Median steps from a passage to a room | 8 | 10 |
| 90th percentile steps to a room | 22 | 41 |

Walking distances use the central 257 × 257 tiles, allowing routes through the surrounding sample.
Count cardinal steps with doors open and furniture omitted. Both map types survey a 50-tile radius
and project the layout farther out. Every team starts near a wall map or a shared handheld.

### Planning cost

A Release run on seeds 42, 3 and 9 took a median of 2.79 seconds with domain walls and 2.83 seconds
with the earlier enclosed domains (120-tile spacing, 30% chance, 110% jump). These are cumulative
planner times for a 1,500-tile route east. The test requested sections every 25 tiles in batches of
128 faces, rebuilt each section once and drew a survey every sixth section. It excluded spawning
entities and simulating the live grid.

The main cost on long routes was checking proposed rooms against every earlier rectangle. The
planner now indexes the full rectangles, including their undrawn ends, and stores drawn tiles in
blocks. With domain walls, 99% of growth batches in each run took under 0.4 ms. The slowest batch
took 28 ms, so the 5 ms budget checked between batches is a soft limit.

## Crossing parallel halls

Nearby dividers share a potential crossing in each 16-tile band. Corners, existing openings and
short overlaps can rule out a site. On seed 42, follow the openings north and south through
`(-119, 11)`. Junctions between corridors stay open. Windows still face at least one room.

### Earlier crossing experiment

The earlier experiment also capped parallel branches at 65% and tried fitting a room on a rejected
roll. A quarter of eligible hall junctions received doors. The current generator keeps the crossings
and allows the long banks of halls to form again.

![The same 61 by 61 tiles of seed 42 before and after the change. The revised plan has several north-south crossings through the parallel east-west corridors.](long-march-crossings.png)

This earlier view shows the floor plan around `(-92, 120)` before furnishing.

#### Walking distance in the earlier experiment

For each seed, sample the central 257 × 257 tiles with another 39 tiles on each side for routes
that leave the sample. From every hall or opening, count four-directional steps to the nearest
room floor and to the second distinct department theme. Treat doors as open and ignore furniture.
The numbers below pool the sampled tiles, so seeds with more hallway floor contribute more walks.

| Measure | Previous layout | Revised layout |
| --- | ---: | ---: |
| Department share of walkable floor | 40.1% | 46.4% |
| Median steps to a room | 15 | 9 |
| 90th percentile steps to a room | 51 | 24 |
| More than 32 steps from a room | 23.6% | 3.4% |
| Median steps to a second department theme | 32 | 20 |

Seeds were 4, 9, 12, 23, 37, 42, 56, 71, 81, 92, 111, 127, 182, 251, 367 and 396. These figures
describe a tuning pass on the in-game generator. Room Lab retains its previous settings.

## What does a detour cost?

A scout who can see a clinic through glass may still need a long walk to reach its entrance. To
measure the cost of stopping at a particular floor tile, add the shortest walks from start to tile
and from tile to extraction, then subtract the shortest walk directly to extraction. Zero means the
tile lies on at least one shortest route. This also handles two equally fast routes around a block.
For a supply shelf, measure from an accessible tile next to it.

This adapts Kyzrati's [Dungeon Metrics](https://www.gridsagegames.com/blog/2014/07/dungeon-metrics/).
Cogmind measures a room's distance from the nearest point on a shortest route. It also looks two
connections out to distinguish isolated caves from hubs. In Long March, a shortcut may let a team
rejoin the march farther ahead. Measuring the whole trip gives that shortcut credit. Room Lab's
ancestry display tracks the order of growth and misses later shortcuts.

### Rewarding a side room

`MarchRoutes` estimates the cost of a stop using the
original floor plan within 16 walking steps of the find. Doors count as open and furniture is
ignored. Two breadth-first searches approximate the longest shortest walk between points on that
boundary, staying inside the explored area. Call its length `d`. Going via the find takes 32 steps,
so the detour score is `1 - d / 32`. A straight corridor or a bend scores zero. A shelf eight steps
down a narrow dead end scores 0.5. A single way back to the boundary scores 1, even if a busy hall
runs past the other side of a solid wall. Shortcuts outside the search area go unseen.

Each room container gets two independent draws from its main catalogue. For the starting chance,
search square rings out to 14 tiles for the nearest floor of a different room, ignoring corridors
and reclaimed walls. Start at 9% and add up to 76 percentage points, weighted 70% by distance divided
by 14 and 30% by local corridor probability. Scale that addition by `min(1, 25 / room area)`.

Then close `70% × detour score` of the remaining gap to 85% on each draw. A 15% chance becomes
39.5% halfway down the branch and 64% at the end. The same factor gives the selected worktop in
each bay an independent chance of a higher-value department bundle. A worktop can get both finds
even when it straddles a section boundary with the rest of the bay.

Filing cabinets, dressers, plastic crates and cargo wardrobes double the chance of a handheld map,
up to 100%. For example, two 25% draws from five eligible items give a 10% chance of a map. A
second chance on misses brings that to 20% without replacing an existing find. Only one map fits
in the draw, even when both rolls succeed.

Make three more rolls at 58% each from the fixture's everyday contents. Place these last so
crowded shelves keep the valuable items. The [SpaceBlock pools](../../Resources/Prototypes/_Moshpit/SpaceBlock/loot.yml)
suggested individual items such as cable and stock parts for electrical crates, syringes and body
bags for surgery, hand labelers and cloth for cargo, and holsters and boots for security. Leave
SpaceBlock's high-value equipment bundles in that mode. Separately, fabrication supply containers
roll for boards, modular parts and beakers. A machine shop with an accessible site has a 72% chance
of an autolathe. The equivalent chances are 60% in robotics, 48% in surgery, 36% at equipment issue
and 29% at a practice range.

Aim for one rare material stack per three basic stacks across the building. Fabrication storage
gets a separate 23% roll for a single refined material. Dressers and grey wardrobes have an 8%
chance of durathread. Some industrial and electronics worktop bundles pair a rare material with
a basic stack, so a player can spot supplies without opening containers.

To measure the mix, count worktop drops and stacks actually inserted by `MarchStockSystem.Fill`
in sections −4 through 4 on both axes. Across seeds 42, 3, 9, 45, 103, 432, 1, 7, 23, 67, 123, 271,
888 and 1449, the sample contained 833 single units of gold, silver, plasma, plasteel, uranium,
diamond or durathread and 2,489 stacks of steel, glass, plastic, cloth or wood. Exclude ores,
cables, machinery and fuel already inside generators. Individual districts vary with room mix.

Corridor walls get a 5% roll per eligible tile before clearance and spacing checks. Select a closet
independently of its placement rank so the lowest roll in a cluster has the same mix as a lone site.
Maintenance closets account for 70% of placements and make one draw with 65% junk, 20% basic supplies
and 15% handheld maps. The other placements are oxygen closets (20%) and fire closets (10%). These
keep their safety equipment even in busy thoroughfares. All three types roll independently for
[first aid](../structures.md#scavenging-and-power) after their usual contents.

### First route study

The standalone `Moshpit-Route-Study.html` compares intact routes with the best single opening.
It also includes seeds 42 and 127 for inspection outside the sample. To reproduce the sample with
[Room Lab](../structures.md#room-lab-biomes), use continuous diffusion, half-Cauchy spans, the
98% corridor setting, 10% merging, 80% widening, biomes and enclosed domains. Use the other defaults.

1. Grow seeds 0 through 31 to radius 212. Keep the disk of radius 180 around the origin. Try targets
   exactly 100 tiles north, south, east and west. Exclude the 38 targets that land on walls.
2. Flood the floor from both endpoints using four directions, treating doors as open. For each wall,
   add the cheapest distance from each endpoint to any of its walkable neighbors and two steps to
   cross the wall. Keep the shortest trip, including the option to leave the wall intact.
3. Compare distances before furnishing. A removable wall tile can include a future window. The
   calculation assumes full knowledge and ignores diagonal movement, tools, breach time and danger.

| Observation | Result |
| --- | ---: |
| Trips compared | 90 |
| Shortest, median and longest intact trip | 100, 132 and 188 steps |
| Trips where one opening saved at least 20 steps | 16 |
| Trips where one opening saved at least 40 steps | 4 |

On seed 26, walking south to `(0, -100)` took 178 steps. Opening `(-2, -3)` cut that to 126.
On seed 4, the best opening for the eastward trip was near the destination at `(94, -2)`, saving 46
steps. Test whether scouts can spot useful shortcuts from either side. Compare the time saved with
the cost of making noise, spending tools and leaving an opening behind.

## How stations make repeated rooms recognizable

These observations come from the placed tiles and entities. The SS14 coordinates are grid indices.
The Lamprey examples are on the first level of the pinned map.

| Place | What repeats and what varies |
| --- | --- |
| [Bagel](../../Resources/Maps/bagel.yml), dorms and library | Tubes seven tiles apart flank a clear steel walk at `y = 26`. Seating, plants and machines occupy a darker strip. Near `(-10, 17)`, carpet outlines a notched library table with seats on three sides. |
| [Box](../../Resources/Maps/box.yml), bar and medbay | At `(19, -8)` two booths pair rows of seats across a table under warm lights. At `(30, -19)` a reception counter turns back at the ends. Staff sit behind it, patients across the aisle. Corridor lights are four or five tiles apart. |
| [Saltern](../../Resources/Maps/saltern.yml), medbay | Near `(9, -10)` two bedside stations mirror one another. Each has a table under a tube, a bed, a chair and a curtain. |
| [Lamprey](https://github.com/vgstation-coders/vgstation13/blob/b119b92c6bd1adf0a53aef299aadb7e591acb4fb/maps/LampreyStation.dmm), medbay and xenobiology | Along `y = 229` six wards vary from three to eight beds. Worktables face the beds across an aisle with a light at the far end. Near `(359, 171)` containment cells face a central aisle while a separate gallery looks through the windows. |
| Lamprey, rungs and Warzone Bar | At `x = 219`, the three rungs repeat a recessed light flanked by plants on a solid post between windows. Near `(283, 294)` two L-shaped counters and a ring of machines divide an open bar. |

### What the preview tries

Repeat relationships that players can read from the doorway. A desk faces waiting seats, a curtain
screens a bed, and the stools mark the public side of a bar. Fit the group as a unit, then fill small
spaces around it. Glass, shelving and counters can break up a sightline or separate work areas without
changing the room outline. Check the remaining walkable floor after each placement.

A local preference changes the odds of each room use. Several libraries or wards in a row are fine.
Look for stretches where the same use varies in scale, orientation, furniture and access. Compare the
longitudinal aisles on seed 127 with the small rooms on seed 42. A rug follows the first group that
fits, while an edge strip or central stripe follows the shape of the bay.

Keep tubes on solid posts and favor nearby work surfaces. Use warmer light for crew spaces and cooler
light for clinical and technical work. Let a few fixtures fail individually and occasionally lose an
entire room or hall. Check the result with normal ghost lighting. Light from a neighboring bay may
still spill through a window. A useful next experiment is to compare the gallery view of a supply
cache with the actual walk to its entrance using the detour measure above.

### First lighting check

In the client, the dark floors on seed 9 made the desks near the origin hard to pick out under
ordinary tubes. Security now uses the station LED variant. Try the same position on seed 396 to see
light posts between work areas. The original seed 42 had a failed wall light near a junction at `(33, 15)`.

The first pass grew seeds 4, 9, 26, 42, 127, 396 and 1902 through section `(4, 4)`, then inspected
sections `-3` to `3` on both axes. Across those 343 sections, 399 of 7,737 placed fixtures were dark
wall tubes. Failed floor strips left bare floor and fell outside that count. Light spill makes the
share of dark tiles a separate question. Regenerating each section reproduced its floors, furniture
and lights.

On seed 9 at `(-3, 6)` a solid wall had a tube trapped behind the interview room glass. Checking
only the wall missed partitions placed as furniture on the lamp's own tile. Wall lights now need
clear floor or a worktop in front of them. At `(44, 2)` the original floor strip looked like a
floating wall tube. Open interiors now use the station's small light post with its usual collision.

## Ideas to test

- **Time the journey on foot.** [Procedural Map Generation](https://www.gridsagegames.com/blog/2014/06/procedural-map-generation/)
  emphasizes loops and the cost of dead ends. [Procedural Layouts](https://www.gridsagegames.com/blog/2019/03/roguelike-level-design-addendum-procedural-layouts/)
  shows how entrances, exits and barriers shape travel. Compare candidate extraction routes after
  furnishing. A path through an unfinished growth front can change, so keep these measurements in
  the analysis tools until the route is settled. A fixed extraction should stay put during play.
- **Give junctions a job.** [Tunneling Algorithm](https://www.gridsagegames.com/blog/2014/06/mapgen-tunneling-algorithm/)
  puts terminals at intersections and breaks up large open spaces with machinery. Try a reception
  counter, directions or emergency equipment where routes meet. Keep some approaches empty for
  movement and sightlines. Check whether two players can agree on a rendezvous from a verbal description.
- **Choose a room's purpose before its contents.** [Furnishing a/the Dungeon](https://www.gridsagegames.com/blog/2014/07/furnishing-athe-dungeon/)
  places important machinery and stockpiles first, then fills around them. A ward, treatment booth
  and dispensary can share a medical theme while having different silhouettes, circulation and
  contents. Leave some rooms sparse. Test a concentrated supply cache down an expensive detour
  against the same total supplies scattered along the route. [Item distribution](https://www.gridsagegames.com/blog/2014/02/item-types-distribution/)
  discusses limits on repeated items. In a streamed world, a global pool depleted in visit order
  would make a scout's route decide everyone else's loot.
- **Reserve landmarks, fit ordinary rooms locally.** [Dungeon Prefabs](https://www.gridsagegames.com/blog/2014/07/dungeon-prefabs/)
  and [Map Prefabs, in Depth](https://www.gridsagegames.com/blog/2017/01/map-prefabs-in-depth/)
  distinguish landmarks that shape the map from layouts fitted after growth. Reserve extraction
  and its approaches early. Orient a single-entry store toward its door. Keep multiple entrances
  connected around an island in a through room. Vary contents while keeping the landmark recognizable.
- **Confine damage to a region.** [Cellular Automata](https://www.gridsagegames.com/blog/2014/06/mapgen-cellular-automata/)
  uses exclusion areas to guide irregular growth and tunnels to reconnect isolated areas. Try this
  for collapsed or overgrown wings inside an enclosed domain. Preserve a clear route through it.
  [Map Composition](https://www.gridsagegames.com/blog/2015/05/map-composition/) separates encounters
  from the underlying layout, useful when testing a new hazard on a familiar route.
- **Keep comparisons repeatable.** [Debugging Map Seed Divergence](https://www.gridsagegames.com/blog/2018/11/debugging-mapgen-seed-divergence/)
  traces a divergence to player-dependent decisions consuming random draws. Keep growth, furniture,
  lighting and loot independently seeded. Compare the same coordinates after different travel orders.
  A 12 × 16,053 starting room on seed 127 makes a useful check that decoration stays local.
