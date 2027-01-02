# Procedural structures

Use `structurepreview 42` in the admin console with Mapping permission to inspect a generated 43 × 33
ground outpost. The command creates a separate paused map with grass around the building. As an admin ghost,
use the printed `tp` command to visit it. Return to the game map before using the printed `rmmap` command.
`zoom 2.8` is useful for an overview. Use `zoom 1` to reset it.

The `structurePreview` prototype supplies the default layout, ground tile and margin.
The optional second argument selects a [layout](../Resources/Prototypes/_Moshpit/structures.yml).
For example, `structurepreview 17 MoshpitWreckLarge` shows a damaged hull on the preview terrain.
The console reports the selected method and, for graph layouts, the hallway weight. The preview uses the
layout's own rooms. SpaceBlock adds its themed rooms, guards and cargo during a match.

## Endless building preview

Run `infinitebuilding 42` with Mapping permission. Use `aghost`, then the printed `tp 0.5 0.5 <map>`.
Fly in any direction or try `tp -1500.5 625.5 <map>` to visit a distant section. `zoom 3.2` gives an
overview. Allow a moment for rooms to appear after a long jump. Reset with `zoom 1`, return to your
body with `aghost`, then run `rmmap <map>`.

The preview is a separate paused planet with air, gravity and constant light. `structurePreview.infiniteLayout`
selects the section layout. The generator uses the wreck algorithms and outpost furnishings, fills the
spaces between wings with corridors and opens a two-tile crossing on every shared edge. The seed and
section coordinates determine the layout, so you can retrace your route. Only nearby sections stay loaded.
Edits to distant sections are disposable. Extreme zoom can show the edge of the loaded area.

Sections finish their walls before fitting doors, windows and furniture. The preview places a wooden door
in eligible single-tile openings according to `doorChance`. A room whose theme appears in `supplies.items`
gets one item on a randomly chosen matching `supplies.worktops` surface. The paused map lets admin ghosts
inspect the result. Live SpaceBlock rules and wreck stock are unchanged.

## Long March preview

Run `longmarch 7` with Mapping permission, enter `aghost` and paste the printed `tp 0.5 0.5 <map>`.
Try `zoom 2.5` for an overview or `zoom 1` for the items on a work surface. Leave the preview before
using `rmmap <map>`. That command discards the plan and all changes.

This paused planet and the [live match](gamemodes/long-march.md#local-playtest) use the same
[mixed architecture](#long-march-and-mixed-generators). A single plan grows outward in seed order.
The server reserves fitted rectangles immediately, draws tiles near the growth front and furnishes
one work area at a time. A wing can extend past the visible map. Nearby streets can have buildings
with entirely different interiors. An aisle runs around each building.

| Preview | What to look for around spawn |
| --- | --- |
| `longmarch 1` | Branching wings |
| `longmarch 2` | Brig cells southeast, intake benches northwest |
| `longmarch 3` | Morgue drawers beside spawn |
| `longmarch 4` | Courtyards |
| `longmarch 7` | Research director’s quarters, artifact analyzers to the northwest |
| `longmarch 12` | Chief medical officer’s quarters and an anomaly lab |
| `longmarch 15` | Permabrig bunks and prison wardrobes |
| `longmarch 20` | Bridge six tiles west, hydroponics seven east and three north |

A region's favored theme has a 75% chance to override the shuffled deck. Inside each department,
each work area picks one of its room uses. A green growing aisle holds banks of trays. A courtroom
has a judge’s bench and counsel tables. An office can have a private berth behind curtains.
The [station examples](gamemodes/long-march-generation.md#how-stations-make-repeated-rooms-recognizable)
show where these arrangements came from. Brig cells have open approaches. The labs and bridge
use real machines, which can still need power or equipment links. The generator supplies no
prison timers, live anomalies, artifacts or department credentials.

Hall junctions stay open. Eligible department entrances start at an 80% door chance before local drift.
Most doors take their color from a neighboring department. Some have glass panels. One in five
comes from a pool of plain airlocks, maintenance airlocks and wooden doors. About a third start
open. Both modes remove ID checks. Power, timed actions and door animations stay paused in the
preview, so test prying in a live match.

Use normal ghost lighting to see the [fixtures](../Resources/Prototypes/_Moshpit/long_march_lighting.yml).
The map has no ambient light. Tubes mount on solid walls above clear floor or worktops. Small light
posts fill wide interiors. Crew spaces get warm light,
medical and electronics get cool light, and security gets brighter LEDs.

The starting piece stays lit. Elsewhere, lighting varies gradually between working districts and
blackouts. In a bright district, each circuit has a 2.5% chance of failing and each fitting a 3.5%
chance. At the darkest extreme, only 30% of sites have a fitting, 80% of circuits fail and 40% of
remaining fittings burn out. Working fixtures supply their own light on this paused map. Room Lab
does not simulate lighting.

### Reading a station map

Look for a wall map in the starting room. If no suitable wall is within six steps, look for a
shared handheld near spawn.

The starting map covers the first 40 tiles around spawn. Each other map shows a circular floor
plan with the same radius. Its center can be anywhere within 150 tiles of where the map spawned.
Every tile in that disk is equally likely. Carrying a handheld or reading it again keeps the same plan.
Both kinds work without station power.

Open the map and wait for **Loading…** to clear. Match room colors to the department key or turn
off **Show departments** to trace the corridors. Scroll to zoom and drag to pan. **Recenter** returns
to the survey center listed on the right. The cyan dot follows you. A cyan arrow points toward you
when you're outside the view.

In a Long March round, reading the map adds the floor plan to the whole team's
[mental map](gamemodes/long-march.md#mental-map-and-radio). Zoom out to find disconnected patches.
The plan shows the original rooms, passages, doors and windows. Look around in person to see
machinery or changes to the building.

![An earlier starting map shows the circular floor plan, survey center and department key](gamemodes/long-march-map.png)

### Scavenging and power

Look along straight corridor walls for maintenance, oxygen and fire closets. A two-tile hall
keeps one lane clear and wider halls keep two. Each maintenance closet rolls once for a handheld
map (15%), basic supplies (20%) or junk (65%).
Emergency closets carry a breathing mask and oxygen tank. Fire closets use the standard
firefighting gear and an oxygen or nitrogen tank.
For a better haul, check rooms with worktops and storage, especially down a dead end. Department
lockers are unlocked.

For **first aid**, medical lockers include five gauze and surgery crates include five bruise packs.
Each has a 50% chance of also carrying the other stack. Most other supply containers, including
all three hallway closet types, have a separate 12% chance of five gauze or five bruise packs,
equally likely. This roll leaves the ordinary contents in place. Look for stacks of five basic
treatments on medical worktops too. Advanced treatments remain scarce.

On seed 20, try `tp 7.5 1.5 <map>` for food and water by the growing trays. Look for an
emergency medipen and a health analyzer on the glass table at `tp 11.5 5.5 <map>` on seed 3.

The [storage catalogue](../Resources/Prototypes/_Moshpit/long_march_stock.yml) samples ordinary
filled lockers, cabinets, crates and other storage. Small isolated rooms have better odds of
useful finds. A separate set of rolls adds everyday contents such as uniforms, loose cable,
empty packaging or paperwork. Outside first aid and caches, ordinary stacks in containers are
capped at three. Tool closets, electrical crates and freight can also hold caches of ten sheets or
cloth. Filing cabinets, dressers, plastic crates and cargo wardrobes can also contain handheld maps.

For **gold, silver, plasma, plasteel, uranium and diamonds**, check electrical crates, tool closets,
welding lockers and steel freight crates. Look on electronics worktops for gold with glass or silver
with plastic. Industrial worktops can pair plasma with plastic or uranium with steel. For durathread,
search dressers and grey wardrobes. Each rare stack contains one unit.

Dressers and wardrobes are the best places to find unusual clothing. The pool includes wearable
outputs from the uniform printer's ordinary and emag packs, including bedsheets you can wear as
capes. Each durathread recipe gets a quarter of the ordinary weight. Ponchos, cowboy boots, flannels
and other pieces add variety beyond the printer catalogue.

Workshop, electrical, robotics, salvage and steel freight storage each get a 25% chance of a circuit
board. Of those draws, 40% give a fabricator board. The rest split evenly between power equipment,
computers and other machinery. Look for modular machine parts and beakers in the same containers.

Machine shops can have an autolathe.
Robotics and fabrication labs can have a protolathe or circuit imprinter. Check operating theatres
for medical techfabs, practice ranges for ammo techfabs and security supply rooms for either an
ammo or security techfab. Machines need power. An autolathe in a workshop with an APC comes wired
to it.

Each eligible industrial work area has a 40% chance to get an RTG, substation, APC and power monitor.
The APC runs low-voltage cable to nearby devices, including airlocks, computers and fabricators, up
to 24 cable steps away. The route can cross walls. In a long room, machines at the far end may still
need a cable. If the planned load exceeds one RTG’s output, the workshop uses spare equipment sites
for additional RTGs. A cable at the edge of the explored area may come online as its power room
loads. Always-powered lights and local blackouts are independent of these circuits.

In every Moshpit mode the APC screen shows the current load. High demand no longer trips the breaker.
Manual switches and EMPs can still shut off power, and a shortage can still drain batteries.

About 40% of eligible broken computers in security and electronics become intact departmental
consoles. Each work area goes through its department's choices before repeating a model. Consoles
use normal power and still need any relevant station services. Some
industrial bays have only a portable. The smaller model uses welding fuel and low-voltage cable.
The larger one uses plasma sheets and can switch between medium and high voltage. Both start
unanchored with a little fuel. The [power settings](../Resources/Prototypes/_Moshpit/long_march_power.yml)
control those rolls. This preview stays paused, so fuel consumption and normal power delivery
require a running simulation.

### Streaming and worktop supplies

In a paused preview, only nearby and edited sections need live entities. A removed item stays gone on a return
visit. The planner retains the explored disk, so memory use grows roughly with the square of the
farthest distance reached. Start near the center. A long teleport can show empty space while the
plan catches up. The preview skips normal map initialization, including loading items into weapon
slots. The [live playtest](gamemodes/long-march.md#local-playtest) initializes items and keeps visited
sections running.

[The preview prototype](../Resources/Prototypes/_Moshpit/long_march.yml) sets the architecture,
lighting, room weights, [furniture groups](../Resources/Prototypes/_Moshpit/long_march_furniture.yml)
and weighted supply bundles. Each eligible worktop gets a 30% chance. A furnishing bay keeps the
lowest roll, even if its tables span two sections. Of successful rolls, 30% draw from an alternative
department pool with extra utility and combat gear. An independent 1% chance adds a jackpot to the
regular or alternative find. The chosen worktop can also get a separate
[detour reward](gamemodes/long-march-generation.md#rewarding-a-side-room) even if the ordinary
roll failed. Check medical areas for treatment, industrial areas for tools and barricade materials,
electronics for light and power, and crew rooms for food and water. Security finds include firearms with
matching magazines. These tables are separate from SpaceBlock
and the `infinitebuilding` preview.

## Room Lab

Open the standalone HTML file in Firefox or Chromium. Drag to pan, scroll to zoom, press `R` to try
another seed, or `Home` to return to the orange cross. **Save PNG** exports the visible plan. Bookmark
the URL to save the seed and generator settings.

### Long March and mixed generators

Room Lab opens in **Long March** with **Mixed architecture** enabled. Turn it off for earlier
diffusion on the same seed. The packager reads architecture, fixture inventories and loot pools from
[the Long March preview](../Resources/Prototypes/_Moshpit/long_march.yml).

Use **Overview** and compare **Architecture by biome** with **Architecture used**. Each addition
follows the nearest site at its entrance and can cross a regional border. Each new style
starts with weight 1. Ordinary growth gets the combined preset weight, initially 12. The lab
multiplies the other weights by the chosen preset’s starting corridor probability before drawing
a style. This keeps the new streets and courts
from breaking up most of the deep department blocks. The bar shows the average mix by site.
Floor coverage depends on what fits. Each site still draws its underlying preset and department.

Use the selector below **Mixed architecture** to isolate one style.

* **Ordinary growth** isolates the new fields and corridor tuning. It reinforces the local
  preference for rooms or corridors. Neighbor preferences have their greatest effect near an even
  split. Ordinary corridors use 80% of the width field before rounding to at least one tile.
* **Clusters and bridges** builds suites around hubs and sends narrow links out to new hubs.
* **Branching wings** favors regularly spaced branches along a spine and rooms along the branches.
* **Courtyards** gives small rooms entrances onto large shared halls. These three styles add one
  room or corridor at a time. Preferred connections compete for space as the plan grows.
* **Walled districts** and **Open streets** place whole buildings. Each building draws a layout
  independently from [Graph, Accretion, WFC, Diffusion](#mixing-wreck-layouts) and
  [Partition](#partitioning-a-site). Choose **Building layouts** to see those draws. Open streets
  removes the dividers between adjacent exterior corridors while keeping the walls of the buildings.
  The starting room and tight gaps use continuous growth.

Switching **Mixed architecture** on sets jump strength to 110%. Switching it off restores
the earlier 70%. Under **Drift and jumps**, toggle growth drift and furniture drift separately.
Eleven new architecture fields and nine Lab furniture fields share the original drift strength and span. Each gets an
independent switch for **Domain walls** and **Enclosed domains**. These jumps still work with
drift off. **Local patches** pick one of the active mode’s fields. Reach, density and crossing
spacing change by a factor of two per full jump unit. Zero spacing keeps crossings disabled.
Use **Parameter jumps** for the contours and signed offsets.

**Neutral threshold** controls how often preference drift takes effect. Positive **Hall after
room** and **Room after hall** values favor a switch. Negative values favor repeating the same
kind of space. A negative alignment favors parallel rooms and a positive one favors perpendicular
rooms. Cubing **Remove corridor walls** keeps mild changes small. Positive values above the
threshold also encourage broader adjacent corridors. The individual map views show the local
fields on hover.

By default, mixed architecture lets blended values, drift and jumps exceed the usual preset limits.
Turn off **Allow fields beyond preset limits** to limit the combined fields. Earlier diffusion
also limits the intermediate value before adding a jump. Physical dimensions must remain usable.

### Continuous furniture and worktop finds

The in-game generator places complete groups. The Lab keeps its individual placement experiment
for comparison. Under **Furnishing**, use **Continuous · individual fixtures** to place one object at a time.
Each department blends its room uses locally. **Local specialization** makes some uses more common
nearby without locking the room to a single purpose. For example, an infirmary can shift from beds
and screens to a run of worktops and chairs. No group, offset or facing is copied from a layout.

Set density, clustering, perimeter preference, row axis, regularity, spacing, specialization,
repetition and door clearance independently. These are starting values. **Drift in furniture
placement** controls gradual changes. Domain walls and enclosed domains can also change individual
settings abruptly. The placement pass scores neighboring objects, orients seats toward worktops
or consoles and leaves paths to the fixtures. Adjusting the sliders keeps the same architecture.

Gold marks a stocked worktop and a purple star marks a bonus jackpot. Hover to inspect the items.
These worktops come from the new furniture, so changing it can move finds or change their number.
The [loot survey](../Tools/_Moshpit/RoomLab/Routes/README.md) lists the bundles and measures
how often they appear within walking distance of an extraction route.

Select **Earlier arrangements** for the previous comparison. Larger rooms can roll a long table
with a half-Cauchy length, limited by available floor and the preview's 64-tile run limit. In this
mode, changing furniture drift preserves the original find and its worktop.

### Standalone biome atlas

The [biome atlas](../Tools/_Moshpit/RoomLab/Atlas/README.md) compares sampled neighborhoods from
earlier diffusion and mixed Long March. Select a point on the UMAP to inspect the floor plan. Use
**Paired seed** for the same coordinates on the other generator. Click a floor tile to highlight
the area reachable in 48 steps. For a room start, the atlas also reports the first distance at
which hallway floor reaches the selected share. Change it in **Hallway access from rooms**.
**Closest matches** compares the measurements across worlds.
The [survey notes](gamemodes/long-march-generation.md#architectural-biome-survey) explain the flags.

### Earlier continuous experiments

**Continuous growth** is a Room Lab experiment. It starts with one room and keeps a list of exposed
walls. Most compete for space near the current radius. Some branches get an early turn so they can
grow across the advancing front. Corridors can run along or out from their parent wall. The generator
sometimes cuts an extra opening to a neighbor. Narrow gaps can become corridors even when the chance
of starting a new corridor is zero. Rooms can cross any former section boundary. The seed fixes the
order of additions. Panning grows the whole plan out from the origin, so the memory cost increases
roughly with the square of the distance explored. Changing the generator settings starts over.

**Continuous diffusion** uses the same growing building with correlated architectural choices. Six
seeded noise fields control the two room spans, the axis, length and width of halls, and how often
corridors branch. Each field diffuses along both axes in world coordinates. Sampling it requires only
nearby noise values, so it works across the entire plan without generating separate sections. Nearby
rooms tend to share proportions and line up along a wall. Halls favor extensions at their ends and
rooms along their flanks. Increase **Coherence span** for longer runs of similar architecture.
Both continuous modes shuffle the same room-type deck independently of the architecture. Continuous
diffusion can also [vary the architecture and room themes by region](#room-lab-biomes).

Choose **Lomax** (shape 2) or **Half-Cauchy** for uncapped room widths, room depths and
corridor lengths. The sliders set medians before fitting. With the defaults, rooms start at four tiles
per side with a median of six. The generator attempts a corridor 32% of the time, with a median length
of 24 tiles and a minimum proposal of five. Diffusion uses the corridor chance as a base rate and
adjusts it locally. Existing walls can shorten either kind of space. The size
hint shows the 95th percentile of each proposal. **Uniform** uses the earlier bounded ranges and
occasional double-size rooms. Switching the distribution keeps the corridor settings.

Each large proposal is fitted against existing rectangles and reserves its full footprint. Only the
nearby part is drawn as individual tiles. A very large starting room can take several steps to reach
the first wall.

**Join adjacent spaces** lets corridors merge with corridors and rooms merge with rooms of the same
type. You can restrict merging to corridors or turn it off. **Merge chance** defaults to 50% per
eligible pair. Raise it to 100% to remove every eligible divider or lower it to 0% to keep them all.
The same seed keeps the footprints and the roll for each pair fixed. A retained wall can have a door
or stay solid under the usual entrance and **Extra connections** rules.

Joined spaces share a number and area. Hover details show the size and contents of the original piece
under the pointer. The hall count measures joined groups, so one branching network can count as one hall.

**Between corridors** controls doors and windows on walls with corridors on both sides. Uncheck
**Doors** to leave walkable openings and **Windows** to keep solid walls. These choices persist in
settings links and leave room entrances and windows alone. The switches under **Layers** control
visibility across the entire plan.

**Full-width passage at 1:5** can widen an existing entrance or shortcut across the shared part of a
corridor's short end. The corridors keep separate IDs. The chance rises linearly from zero for a square
to the slider value at five times as long as wide, then stays there. If both corridors meet end to end,
the more elongated one sets the chance. Two parallel flanks never qualify. The slider starts at zero.
Try 80% with continuous diffusion, Half-Cauchy sizes, 10% merging and a 98% corridor chance.
The [Long March comparison](gamemodes/long-march.md#biomes-already-emerge-in-room-lab) shows how
these settings produce both long parallel halls and dense patches of dead ends on the same seed.

All growth settings collapse double walls. Recovered floor belongs to the room or corridor it extends
and counts toward its area. After a wall changes, adjacent walls are checked again to clear leftover
strips and projecting ends inside a space. Door openings remain distinct. The section generators can
still show **Passage** on floor outside a room or designated corridor.

Use **From start** and **+1** to inspect individual additions. **Resume** fills the view. Counts cover
the whole generated area. Turn on **Ancestry** and hover over a room to trace its original entrances
back to the starting room. Later shortcuts do not change this chain. **Settings** copies a Room Lab
link for this mode.

### Room Lab biomes

In **Continuous diffusion**, enable **Biomes**, choose **Biome colors** and click **Overview**.
The preview zooms out to 25% around the current center. Drag to pan and hover to inspect the local
settings. Switch to **Floor plan** to see how those settings translate into rooms and corridors.
The overlay and **Favor regional theme** are independent. Changing the view preserves the plan.

To reproduce the earlier [Long March](gamemodes/long-march.md) experiment before parallel corridor
crossings, append this fragment to the standalone HTML file's URL and reload. Turn **Biomes** off to
compare the original generator on the same seed.

```text
#method=ContinuousDiffusion&distribution=cauchy&mergeChance=10&corridorDoors=false&corridorWindows=false&wideChance=80&biomes=true&jumpModel=contours&wallSpan=320&jumpSize=70&hallChance=98
```

Select a colored preset to edit its baseline. Its number is a relative weight for picking a region.
Set it to zero to exclude the preset. **Sprawl** uses the main corridor, merge, extra connection and
passage sliders. The other presets have their own values. The size distribution, minimum room span,
coherence, joining policy and corridor door and window switches apply across the building.

| Preset | Starting architecture |
| --- | --- |
| Sprawl | The current continuous diffusion settings, including the 98% corridor chance in the link above. |
| Arteries | Long, broad corridors with a strong east–west preference. |
| Warrens | Short, narrow halls with few shortcuts. |
| Network | Many alternate paths and intersections. |
| Offices | Small rooms with frequent dividing walls. |
| Depots | Large rooms, wider corridors and frequent merging. |

**Region spacing** controls how far apart region centers tend to be. **Border blend** sets the
transition scale in tiles. Set it to zero for abrupt changes. One piece takes its settings where it
starts growing and can cross several regions. The overlay samples the field under the pointer, so a
long corridor can extend beyond the region that produced it. Shared walls average both pieces' merge,
shortcut and widening chances. **Axis preference** is the chance to override the usual hall direction.
**Room spread** scales the variation above the minimum room span.

Under **Drift and jumps**, try each effect separately and then combine them.

- **Drift** varies all nine settings independently and smoothly, even within one preset. Increase
  the strength for bigger swings or the span for slower changes. At 100% a drift field can move
  corridor chance by up to 34 percentage points or corridor median by up to 22 tiles.
- **Local patches** remains the default jump model. **Jump patch chance** rolls once per potential
  patch. A patch shifts one setting abruptly and can straddle preset borders. **Parameter jumps**
  colors patches by the setting they affect.
- **Enclosed domains** puts occasional irregular loops around areas where one setting changes.
  Outside the loops the biome and drift apply unchanged. **Domain chance** is the probability of
  placing each candidate loop, independently for each checked setting. **Max diameter** bounds each
  loop in tiles. Larger values also space the candidates farther apart, so coverage stays roughly
  constant. Loops for different settings can overlap. Loops for the same setting stay separate.
  The **Parameter jumps** overlay tints the interiors and lists the active changes at the pointer.
- **Domain walls** gives each checked setting its own smooth noise field. Crossing its zero contour
  changes that setting from a lower level to a higher one or vice versa. The offset persists until
  the next crossing of that color. Other colors can cross independently. Some contours close into
  loops and others extend well beyond the view. **Contour scale** controls the typical size of the
  features. Increasing it tends to space the crossings farther apart.
- **Jump strength** sets the full difference between sides. At 100% the corridor median shifts by
  22 tiles inside an enclosed domain or a local patch. Domain walls split that change between the
  two sides, 11 tiles below or above the local value. Slider limits can reduce the change.
  The **Parameter jumps** overlay traces the contours and shows each offset at the pointer. To see
  a single effect, leave only **Length** checked and switch between this overlay and **Corridor median**.
- The individual setting overlays use blue for low values and gold for high values. The hover
  readout gives the local values and the effect of any jump. At overview zoom nearby tiles share
  color samples. Hover still samples the exact tile.

The example uses **Domain walls**. Switch to **Enclosed domains** to compare local loops.
Choose the **Parameter jumps** overlay to inspect the contours.
Click **Overview** to follow the boundaries across regions. These lines affect the settings where
pieces start growing. They add no physical barriers.

Each region draws a preferred room theme unless the preset specifies one. Near a blended border,
neighboring themes compete according to the blend. **Favor regional theme** controls how often a room
uses that preference. At zero every room gets the usual shuffled card. At 100% every room uses a
regional choice. Changing themes keeps the same room footprints, though matching rooms may now merge
differently. **Favored room theme** shows the regional preferences. Use **Floor plan** with
**Room types** enabled to see the actual rooms.

### Section layouts and inspection layers

For comparison, **Mixed layouts** and the individual section methods run the C# generator in WebAssembly.
**Sections** shows boundaries and the actual method used, including partition fallbacks. **Settings**
provides the layout fields for YAML. These modes use the game's room cells and the index of each room
in the layout's deck. **Diffusion · sections** is the original fixed-footprint generator.

Toggle room colors, corridors, doors, windows, furniture and loot independently or use **Walls only**.
Hover over a tile for its room, area and contents. In all modes, doors, windows and furnishings are
estimates. The Lab defaults to [individual fixtures](#continuous-furniture-and-worktop-finds).
The game fits complete arrangements, keeps aisles between bays and replaces some furniture with
powered equipment. These differences move worktops and their loot. Room Lab omits storage contents
and detour rewards.

The arrangement preview tries layouts from the preset, keeps approaches open and checks the remaining
floor for connectivity. Each amber diamond represents a sample item on an eligible worktop. This
preview aims for roughly 17% coverage of the original room floor. Larger rooms can
roll aligned banks of a preset arrangement or a [larger themed layout](../Tools/_Moshpit/RoomLab/large-layouts.yml).
Hover over an object to see the arrangement. The continuous modes distribute furniture throughout
the drawn part of each room, reserving clear routes between work areas. Occupancy checks run locally
so a huge proposal does not require scanning its full footprint. Try seed `2596` in **Continuous
diffusion** with the default settings to inspect a large crew dining area at the origin.

To rebuild the file from this checkout, install PyYAML and run the following from the repository root.
The packager uses the .NET SDK and the compiled server libraries. The first build downloads the browser
runtime from NuGet. Only the resulting HTML file is needed to explore layouts.

```sh
dotnet build Content.Moshpit.Server -c Release
python3 Tools/_Moshpit/RoomLab/build.py ~/Documents/Moshpit-Room-Lab.html
```

## Using the generator in another mode

1. Define a `structureLayout` prototype with a `wall`, `window` and `passage` tile.
   Give it odd dimensions including the perimeter, minimum interior
   room span of at least three, a preferred maximum span, and a list of compartments. Leave `layoutWeights`
   unset to partition a fixed site. For mixed hulls, set `targetRooms` and give each method a relative
   integer weight. A single positive weight selects one method. The wreck methods use a three-tile
   minimum bay. `minRoom` and `maxRoom` control partitioning and accretion.
2. Supply each compartment's `floor`, optional `trim` around its edges, `accent` under furniture,
   `layouts` and `fixtures`. Layouts rotate whole groups of furniture. Fixtures are individual pieces
   of furniture drawn without replacement along the walls. Keep loot and storage in `stock`.
   Set `workshops` to the number of machines and stocked containers. Give each pool enough distinct
   entries to cover this count after accounting for the mode's other loot.
   `recess` allows outside walls on a partitioned site to step back. Keep `impacts` at zero for intact buildings or increase
   it to breach walls. `damageTileChance` controls how often a surviving tile in the blast area is replaced.
   List replacements in `damagedTiles`, repeating a tile to give it more weight. `exteriorWall` replaces exposed walls, including recessed
   sections. `reinforcedWindow` applies to exterior windows and half the interior banks. `interiorDoor`
   uses `doorChance` at internal openings with two surviving jambs. Exterior entrances stay open.
3. Call `StructureGenerator.Generate(preset, seed)` on the server. It returns a disposable plan with tile
   offsets relative to the center, fixtures, rotations, worktop items, container contents, room interiors
   and entrances. The same preset and seed reproduce the layout. Fixture prototypes run their own
   normal initialization on spawn.
4. For ground buildings, call `StructurePlacementSystem.TryPlace(grid, center, plan)`. The caller selects
   terrain suitable for replacement. Placement checks every planned tile for existing ground and occupants
   before applying floors and spawning fixtures. It leaves space outside the footprint untouched. Choose a
   different site if the check fails. For a new space grid, apply the plan directly, as SpaceBlock does.

[StructurePrototype](../Content.Moshpit.Shared/Structures/StructurePrototype.cs) and
[RoomArrangementPrototype](../Content.Moshpit.Shared/Structures/RoomArrangementPrototype.cs) are shared so clients can
read the YAML. [StructureGenerator](../Content.Moshpit.Server/Structures/StructureGenerator.cs) looks up furniture
in the prototype manager without spawning entities. The [placement system](../Content.Moshpit.Server/Structures/StructurePlacementSystem.cs)
and [preview command](../Content.Moshpit.Server/Structures/StructurePreviewCommand.cs) are separate adapters.
A port can bring over the schema, generator and chosen layouts, then adapt placement to its engine version.
Check local tile and entity IDs, particularly machinery and furniture, before enabling the presets.

## Mixing wreck layouts

The seed selects a method once per wreck using the weights on its preset. All methods use the same
[builder](../Content.Moshpit.Server/Structures/StructureGenerator.Hulls.cs) for boarding approaches,
walls, furnishing, damage and access checks. The three grid generators label room interiors with
positive IDs, leave zeroes for hull or space and mark passages and doorways separately. Accretion
adds rooms directly to the plan.

| Preset | Target rooms | Graph | Accretion | WFC | Diffusion |
| --- | ---: | ---: | ---: | ---: | ---: |
| Compact | 4 | 70 | 15 | 10 | 5 |
| Large | 10 | 50 | 22 | 18 | 10 |
| Flagship | 40 | 45 | 25 | 18 | 12 |

[Graph](../Content.Moshpit.Server/Structures/Layouts/GraphLayout.cs) builds a network of cabins by adding
leaves, forks and alternate paths around existing links. It folds that network onto a grid. Adjacent
rooms share a doorway. A longer link reserves the intervening bay for a bridge, which can run parallel
to other bridges. Some narrow bridges turn across the bay to reach an offset door.

A graph hull draws a single hallway weight `min(64, 1 / (1 - U))` for uniform `U` in `[0, 1)`.
This capped Pareto distribution has median 2 and gives one graph in 64 the maximum weight. It multiplies
the odds of trying a longer link at each fold. A bridge still needs space. Shorter links can fit when
a longer link would block another room. The choice of whether the ship has any halls emerges from these folds.

[Wave function collapse](../Content.Moshpit.Server/Structures/Layouts/WaveFunctionLayout.cs) picks a bay with
the fewest possible patterns, then propagates the chosen openings to neighboring bays. Each occupied
bay outside the core has a link toward the center. Passage bays can turn, branch or form loops and each
connected group of passage tiles has at least two doors to rooms.

[Diffusion](../Content.Moshpit.Server/Structures/Layouts/DiffusionLayout.cs) smooths four noise fields together.
One guides the width of the central spine and positions of side aisles, another shapes the hull, and
the other two determine which bays merge. It prioritizes direct doors to passages. The spine always
covers the scanner target. The [Python experiment](../Tools/_Moshpit/diffusion.py) remains available for
geometry studies with NumPy via `python3 Tools/_Moshpit/diffusion.py 41 33 4`. The C# port uses a different
noise sampler and fewer smoothing passes, so matching seeds produce different layouts.

[Accretion](../Content.Moshpit.Server/Structures/Layouts/StructureGenerator.Accretion.cs) starts with one cabin
covering the scanner target. Each step picks an exposed wall and fits a new cabin through a doorway.
The room can slide along the wall or shrink to `minRoom`. With probability `annexChance` a cabin with
at least two tiles to spare along each axis loses a far corner. Both arms keep their minimum width.
The size in the prototype bounds growth. Open space between wings can remain empty.

While at least three more cabins are wanted, each eligible wall has a one-in-five chance to try a
hallway. A passage must fit a cabin on one flank before either is built. Later growth favors hall
walls, and additional openings can connect branches where they meet. This gives a compact wreck with
a target of four rooms few chances for a hall. Large wrecks and flagships aim for ten and forty
rooms respectively. Boarding entrances need a clear line out to space and favor distant approaches.

Accretion can finish with at least two thirds of the target room count and 12 cabin tiles per requested
room. Across the four methods, a passage can gain a perpendicular branch where the hull has room for a
link to another passage or cabin. `HallwayTiles` describes the walkable network. `Hallways` records the
straight runs that make it up. Each tile belongs to exactly one run.

The builder checks storage positions after furnishing and fitting windows. SpaceBlock also reserves
clear floor for loose supplies, cargo, large bundles and any guards that will actually spawn. A redraw keeps the chosen method
and graph weight. The eighth and last attempt uses partitioning as a fallback. Equipment rolls and stock
counts are independent of method choice.

## Partitioning a site

The ground outpost uses a fixed footprint. A split needs room for two minimum spans and a one-tile
wall. A room can exceed the preferred maximum if it cannot split.

At each [split](../Content.Moshpit.Server/Structures/StructureGenerator.cs), the generator chooses among
all the bulkhead and hallway positions that fit the section. Each ordinary wall position has weight
three. Each [hallway](../Content.Moshpit.Server/Structures/Layouts/StructureGenerator.Wings.cs) position has
weight one for each width that fits, from one to three floor tiles plus two walls. Each side needs
space for at least two suites along the hall and a depth of at least four tiles or `minRoom`, whichever
is greater.

Each suite has a doorway to its hall and can contain several connected rooms. Exposed hall ends get
priority for entrances. Interior ends can open onto the next section when there is floor on both sides
of the divider. One lane carries the passage tile or the site's stripe and lines up with both end
openings. In a two-tile hall either lane can carry the stripe. `hallwayTrim` covers the remaining
lanes. Hallways stay clear of furniture, cargo and guard spawns.

`annexChance` applies to each room at least seven tiles across in both directions. A corner can become a
small side room if both arms of the remaining L stay at least three tiles wide and the partition misses
existing doorways. A quarter of eligible oversized spans draw a higher split threshold from a Pareto
distribution capped at 2.5 times `maxRoom`.

## Furnishing the layout

Use `room.Cells` for the actual floor area. The bounding rectangle can include walls, open space
or a different room.

Define a `roomArrangement` in [arrangements.yml](../Resources/Prototypes/_Moshpit/arrangements.yml) and
add its ID to a compartment's `layouts`. Each entry in `props` specifies an `entity`, a unique nonnegative
`offset` from the lower left and an optional `facing` in quarter turns from south (0–3). Prototype loading
checks the group and computes its size. The [generator](../Content.Moshpit.Server/Structures/Furnishing/StructureGenerator.Furniture.cs)
rotates the offsets and facings together.

The generator shuffles supporting room types and favors the least used arrangements. A room can borrow
a candidate from the structure's `borrowLayouts` with probability `(1 - themeBias) / 2`.
Large rooms can try additional groups from the supporting rooms. If no group fits, the generator tries
one random arrangement from `nooks`. Leave either pool empty to skip that pass. Keep the order of both
lists stable to reproduce existing seeds.

Some arrangements come from [Snowy Labs](../Resources/Maps/Dungeon/snowy_labs.yml). The
[room definitions](../Resources/Prototypes/Procedural/Themes/snowylabs.yml) give the atlas coordinates.
The prototypes store only the furniture, so generation doesn't load the dungeon map, its spawners or its
loot tables.

| Arrangement | Source room | Contents |
| --- | --- | --- |
| Mess | `SnowyLab17x5c` | Three chairs around a table |
| Games | `SnowyLab5x5b` | Folding chairs at a glass table |
| Console | `SnowyLab7x5f` | Wraparound desk with an office chair |
| Booth | `SnowyLab13x3a` | Two facing chairs and a carpeted table |
| Dispatch | `SnowyLab7x5e` | Shared T-shaped desk with two seats |
| Parts | `SnowyLab3x5b` | Mirrored racks and benches with crossing aisles |
| Sorting | `SnowyLab11x3b` | Racks across from wooden tables |
| Waiting | `SnowyLab7x3a` | Two chairs flanking a fixed plant variant |

Before accepting a group, the generator checks that the remaining floor connects and every fitting
has a reachable side, counting reserved cargo positions as blocked. After impacts, each window bank
needs two or three clear views and solid end posts. Its sightlines stay clear of bulky cargo.
The [stock pass](../Content.Moshpit.Server/Structures/Furnishing/StructureGenerator.Stock.cs) pairs machines
with unlocked storage, alternating `stock.locker` and a draw from `stock.crates`. List eligible table and
rack entity IDs in `stock.worktops` for tools and smaller finds. Items without a free worktop go in
storage. The preview includes this stock.

Set `theme` alongside the compartment's floor and furniture. The stock pass draws all equipment first,
then uses `stock.preferences` to match items to room themes. `themeBias` controls how often placement
tries for a match. A machine needs a safe slot and preferably space for a store in the same room.
If no matching room fits, the generator places the item elsewhere. Items can suit several departments.

| Preset | Accretion or partition corner change | Door per intact opening | Theme preference |
| --- | ---: | ---: | ---: |
| Compact | 50% | 55% | 20% |
| Large | 35% | 70% | 60% |
| Flagship | 30% | 85% | 90% |
| Ground outpost | 30% | 80% | 85% |

## SpaceBlock policy

[SpaceBlockWreckPlan](../Content.Moshpit.Server/SpaceBlock/Wrecks/SpaceBlockWreckPlan.cs) alternates each site's
primary room with utility rooms. Keep the scanner target clear and reserve safe wall positions for
bulky cargo before dealing loose equipment and guard posts around successive rooms. Treat doors as
passable for connectivity checks. Salvagers can pry unpowered wreck airlocks open by hand or use a
crowbar to work faster.

Keep individual bundle contents disjoint within each site's weighted table. The entity table excludes
items already drawn. Single items and bundle members with hard fixtures that block crew get wall positions.
Damage may change the flooring but must leave a physical deck tile.
Set `chance` on a cargo entry to roll it before placing the hull. Hull `extraCargo` supplements the site
profile. Only loose deck piles can renew. Materials inside containers are finite.

The extra supply draw uses a shared pool and a shorter list for each profile. The selection draws on the
[base salvage tables](../Resources/Prototypes/Entities/Markers/Spawners/Random/Salvage/tables_loot.yml),
including emergency supplies seen in [Goob](https://github.com/Goob-Station/Goob-Station/blob/ba5f781d76b/Resources/Prototypes/Entities/Markers/Spawners/Random/Salvage/tables_loot.yml)
and crayons seen in [Monolith](https://github.com/Monolith-Station/Monolith/blob/b6d3a1ad4b9/Resources/Prototypes/Entities/Markers/Spawners/Random/Salvage/tables_loot.yml).
Use local item IDs and fixed fills so unvisited sites can regenerate the same loot. Each group of six
supplies adds four items to a stocked locker or crate and two to the deck. Workshop draws exclude the
site cargo, bundles and special finds. The supply draw then excludes all of those and the workshop
items. This checks exact prototype IDs across the wreck. Variants and the contents of prefilled kits
are separate. The rare, jackpot and gas rolls are independent of this draw.

The game rule's `SpaceBlockWrecksComponent` owns per-site state and layout selections. The grid's
`SpaceBlockWreckResourcesComponent` tracks renewable piles after placement. Geometry and actual items
belong to the grid and its entities. The generator keeps no live registry of structures.
