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
