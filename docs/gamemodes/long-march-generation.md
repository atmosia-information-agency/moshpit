# Long March generation notes

See the [live playtest](long-march.md#local-playtest) or [paused preview](../structures.md#long-march-preview).

## Current floor plan

The match and `longmarch` preview use [mixed architecture](../structures.md#long-march-and-mixed-generators).
The default combines ordinary diffusion, clusters, wings, courts, walled districts and open streets.
The 20 fields cover architecture and entrances. They share a 320-tile contour lattice and
110% jumps. Each building inside a district draws its own section method. The street around it keeps
a route open as other buildings join the district. The measurements below track the tuning history.

## Department clusters

The earlier diffusion playtest used Room Lab's **Domain walls** at full scale. Each architectural setting switches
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
Count cardinal steps with doors open and furniture omitted.

### New kinds of places

Players recognize a corridor maze, a highway through halls or departments, a hive of rooms from
one or several departments, a long room, a cluster of large rooms and the occasional “giga”
department. Keep the last one. Players turned the crates in a roughly 100 × 400 engineering room
into a defensive wall. The useful feature was having space, materials and several approaches to
reshape on the spot.

`MarchFields.Propose` picks a hall or a room. `MarchGrowth` fits one rectangle against an exposed
face, then joins it to its neighbors. The regional settings vary the dimensions and the odds of
openings. Even the largest rooms get their interiors from repeated furnishing bays. A neighboring
room can share a wall with a workshop, but the growth step cannot put a freestanding workshop
inside a larger space. Changing region weights alone leaves that limitation in place.

The [Room Lab prototype](../structures.md#long-march-and-mixed-generators) tests room-by-room
patterns, districts and extra drift fields. Isolate **Ordinary growth** first to see the effect
of the fields. Then compare **Walled districts** with **Open streets** on the same seed. Both
reserve rectangular footprints. The other patterns compete for space one addition at a time.

The following sketches use the same two outside entrances. They are separate proposals for the preview.

![Three floor plans with routes from left to right. Freestanding workshops leave several ways through an open commons. An inner strongroom has offset entrances. Two crossings cut through a belt of machines.](long-march-layout-sketches.png)

Try three operations that can combine within one footprint.

- **Place buildings on open floor.** Start with a workshop commons. Scatter enclosed workshops
  around a shared loading area. Players can cross exposed floor, weave between workshops or drag
  crates across a gap to protect one flank. Vary spacing independently of department and room size.
- **Put one room inside another.** Offset the entrances to the outer suite and inner store. Give
  scouts a view of the store through glass. They can look for the way in, cut through, or walk
  around the entire suite. A direct breach also gives hunters a shortcut.
- **Divide the floor and choose where to cross.** Run a belt of machines through several work
  areas. Leave a wide loading gap and a narrow service crossing well apart. One team can hold the
  narrow crossing while another hauls supplies through the wide one.

Start with the commons in a preview. Then put a strongroom in one workshop or run the machine belt
through the yard. Reserve the outside footprint once, connect its entrances before placing props,
and keep the internal walls in the same plan used by surveys and hunters. Leave some giant rooms
undivided. Compare the same approaches with similar amounts of loot and movable furniture. Ask
where players split up, which gaps they close, and whether a second trip takes a different route.

### Station maps

The starting wall map or shared handheld covers spawn. Other charts pick a tile uniformly within
150 tiles of the original map location. Roughly three quarters of centers fall more than 75 tiles
away. Opening a chart advances the building plan as needed to draw the 40-tile survey and resolve
its doors and windows. Only the original architecture enters the shared mental map. The distant
sections stay unloaded until someone approaches.

### Planning cost

Before the station map changes, a Release run on seeds 42, 3 and 9 took a median of 2.79 seconds with domain walls and 2.83 seconds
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
describe a tuning pass on the in-game generator. Room Lab’s **Long March** mode now includes crossings. The earlier **Continuous diffusion** mode leaves them off by default.

## Room Lab hallway tuning

This comparison tested 110% jumps on 22 fields against earlier diffusion with 70% on nine.
The experiment now gives less weight to the five new patterns, especially in regions with few
corridors. Ordinary growth reinforces the local majority of halls or rooms. Mild wall removal
has little effect, leaving more dividers intact. See the [controls](../structures.md#long-march-and-mixed-generators).

These are equal-weight averages over seeds 1–60. The middle column is the earlier weighted
experiment with the district wall fix. Area measurements use the same 384 × 384 crop as above.
Passages include openings. Hall floor includes courts, streets and aisles but excludes openings.

| Measure | Earlier diffusion | Earlier experiment | Tuned mix |
| --- | ---: | ---: | ---: |
| Hall share of walkable floor | 60.6% | 58.9% | 58.9% |
| Passage share of walkable floor | 67.5% | 64.2% | 66.3% |
| 32 × 32 squares over 95% passage floor | 29.2% | 10.9% | 28.0% |
| 32 × 32 squares over 80% room floor | 10.0% | 3.6% | 9.0% |
| Reached 20% halls by 12 steps | 46.2% | 58.8% | 46.7% |
| Reached 20% halls by 24 steps | 66.2% | 82.4% | 67.1% |
| Reached 20% halls by 48 steps | 77.9% | 92.4% | 79.2% |

For walking access, sample up to 512 room floor tiles per seed uniformly without replacement.
Large rooms contribute more starts. Keep 48 tiles clear of the raster edge. Search cardinally
with doors open and furniture omitted. After each full distance layer, divide hallway tiles by
all distinct reachable floor so far, including the start. Count the first time this ratio reaches
the threshold. A search that never reaches it remains in the denominator. The atlas also tests
10% and 30% thresholds. This measures access to a concentration of hallways.

The first 24 seeds were used to compare tuning choices. In a separate check on seeds 61–120,
62.1% of earlier diffusion starts and 64.6% of tuned starts reached 20% by 24 steps. Mostly-passage squares
occupied 26.8% and 23.8% respectively. The experiment still produces fewer uninterrupted corridors.

## Architectural biome survey

The [standalone atlas](../../Tools/_Moshpit/RoomLab/Atlas/README.md) compares earlier diffusion
with the tuned mix. It
measures visible floor plans and walking routes without reading biome assignments. Names were
added after fitting. A family describes a neighborhood, which can straddle several biomes.

The two earlier seed 42 views fell into separate families for parallel halls and corridor mazes.
The baseline also separated corridor highways, long strips of departments, large-room clusters
and giga departments. The distinction between long department rooms and department highways was
less clear. Both kinds of hive landed together. In two samples from that family the dominant
theme occupied 89% and 40% of department floor respectively. These are qualitative checks against
playtest descriptions. We have no labeled boundaries for an accuracy estimate.

The survey flagged 33 of 1,475 tuned experimental neighborhoods across 18 seeds and one of 1,475
baseline neighborhoods. The baseline corridor maze family fell from 127 examples to 88, parallel
halls from 141 to 96. Narrow hall networks stayed close at 81 and 83. Similar aggregate access
can still come from different layouts.

| Pattern | Samples | Seeds | Median floor tiles in 48 steps | Nearby floor beyond 48 steps | Example |
| --- | ---: | ---: | ---: | ---: | --- |
| Open courts and rooms | 28 | 15 | 2,650 | 3.8% | Seed 9 at (−112, 0) |
| Divided corridors | 5 | 5 | 1,407 | 27.5% | Seed 6 at (0, 112) |

Nearby floor is within 24 cardinal steps ignoring obstacles. The table takes the median across
samples after averaging nine searches per sample. Some seeds contain both patterns. These small
groups are leads for playtests. Seed 42 stays out of fitting. Use **Before tuning** at (10, −107)
to compare the earlier rings with the same location now, or at (−107, −303) for the southwest crop.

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

### More room types from station maps

A review of the station beacons on 14 grids turned up departments missing from the original 19
room uses. The expanded set has 47 uses across the five existing floor themes. Command rooms share
the crew and electronics pools. Each department can generate its head’s private quarters.

| Station and grid tile | Arrangement in Long March |
| --- | --- |
| Saltern `(13, −16)` | Opposing morgue drawers with room to pull out each tray. |
| Bagel `(39, −29)` and Gear `(−12, −58)` | Chemistry dispensers beside ChemMasters, and paired stasis beds with a supply counter. |
| Gear `(−53, −23)` and Bagel `(−57, −4)` | A glazed gallery between analyzer and console. In the anomaly lab, spaced vessels behind a split window. |
| Saltern `(−11, 8)` and Marathon `(−53, 54)` | A guard desk flanked by holding cells, or longer-stay cells with a bed, wardrobe and personal table. Tram’s permabrig also has a garden. |
| Box `(−8, 20)` | A wooden judge’s bench facing counsel and a public gallery. |
| Bagel `(0, 2)` and Elkridge `(−32, −11)` | A horseshoe of bridge stations around pilot seats and a blue command conference table. |
| Bagel `(12, 17)` and `(30, −15)`, Box `(−1, 55)` | A bed and dresser near the head’s working desk. Use a colored curtain to screen the berth. |
| Box `(45, −6)` and Sushi `(120, 19)` | Hydroponic tray rows around an extractor and workbench, separated by open aisles. |
| Marathon `(−63, −45)` and Gear `(3, 50)` | Paired pews flanking a chapel aisle and arcade machines with stools facing the screens. |
| Elkridge `(12, 25)` and Gear `(24, 10)` | A mail cart beside a sorting counter and a bank of empty batteries facing grounding rods. |

### How the game fills a room

Fit an arrangement as a unit, then fill small spaces around it. Each use sets its own density.
A large room can fit a full gallery or ward. Smaller rooms can start with one defining group
such as a helm, altar or sleeping alcove. Repeat workstations or seating around it. After every
placement, check that the floor stays connected and that each fixture has a clear approach.
Storage with a tray needs free floor on the side where the tray extends.

Local preferences change the odds of each use. Several libraries or wards in a row are fine.
Look for stretches where the same use varies in scale, orientation, furniture and access.
A rug follows the first group that fits, while an edge strip or central stripe follows the bay.

### Furniture comparison

Sample the 193 × 193 tiles around spawn on seeds 1–24 and 42. For each distinct furnishing bay
reached in that square, count its entire original floor and its planned props after local power
replacements. Exclude bays with fewer than 16 floor tiles. A bay counts as sparse if props cover
less than 10% of its floor. The two passes visit slightly different sets because the grouped pass
reserves aisles at bay boundaries.

| Placement | Sparse bays | Floor covered by props |
| --- | ---: | ---: |
| Individual fixtures | 703 of 4,908 | 18.4% |
| Expanded room arrangements | 1 of 4,901 | 21.8% |

All 47 room uses appeared in the grouped sample. The underlying wall, passage and department
rasters matched on every seed. This check measures furnished room floor. A stretch of empty
corridors or a wide outdoor aisle can still look sparse.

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
