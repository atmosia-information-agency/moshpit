# Procedural structures

Use `structurepreview 42` in the admin console with Mapping permission to inspect a generated 43 × 33
ground outpost. The command creates a separate paused map with grass around the building. As an admin ghost,
use the printed `tp` command to visit it. Return to the game map before using the printed `rmmap` command.
`zoom 2.8` is useful for an overview. Use `zoom 1` to reset it.

The optional second argument selects a [layout](../Resources/Prototypes/_Moshpit/structures.yml).
For example, `structurepreview 17 MoshpitWreckLarge` shows a damaged hull on the preview terrain.
The preview uses the layout's own rooms. SpaceBlock adds its themed rooms, guards and cargo during a match.

## Using the generator in another mode

1. Define a `structureLayout` prototype. Give it odd dimensions including the perimeter, minimum interior
   room span of at least three, a preferred maximum span, and a list of compartments. A split needs room
   for two minimum spans and a one-tile wall. A room can exceed the preferred maximum if it cannot split.
2. Supply each room's floor and fixture pool. `islands` supplies props for rows in the middle of larger
   rooms. These leave a walkable ring. `recess` allows outside walls to step back. Keep `impacts` at zero
   for intact buildings or increase it to breach walls and scatter damage across the deck.
   `exteriorWall` replaces exposed walls, including recessed sections. `reinforcedWindow` applies to
   exterior windows and half the interior windows. Windows require clear space on opposite sides after
   furnishing. `interiorDoor` fits a door in some surviving internal openings. Entrances stay open.
3. Call `StructureGenerator.Generate(preset, seed)` on the server. It returns a disposable plan with tile
   offsets relative to the center, fixtures, room interiors, entrances and furniture positions. The same
   preset and seed reproduce the layout. Fixture prototypes run their own normal initialization on spawn.
4. For ground buildings, call `StructurePlacementSystem.TryPlace(grid, center, plan)`. The caller selects
   terrain suitable for replacement. Placement checks every planned tile for existing ground and occupants
   before applying floors and spawning fixtures. It leaves space outside the footprint untouched. Choose a
   different site if the check fails. For a new space grid, apply the plan directly, as SpaceBlock does.

[StructurePrototype](../Content.Moshpit.Shared/Structures/StructurePrototype.cs) is shared so clients can
read the YAML. [StructureGenerator](../Content.Moshpit.Server/Structures/StructureGenerator.cs) only needs
that schema, tile and entity IDs, and integer coordinates. The [placement system](../Content.Moshpit.Server/Structures/StructurePlacementSystem.cs)
and [preview command](../Content.Moshpit.Server/Structures/StructurePreviewCommand.cs) are separate adapters.
A port can bring over the schema, generator and chosen layouts, then adapt placement to its engine version.
Check local tile and entity IDs, particularly machinery and furniture, before enabling the presets.

## SpaceBlock policy

[SpaceBlockWreckPlan](../Content.Moshpit.Server/SpaceBlock/SpaceBlockWreckPlan.cs) alternates each site's
primary room with utility rooms. Keep the scanner target clear and reserve safe wall positions for
bulky cargo before dealing loose equipment and guard posts around successive rooms. Treat doors as
passable for connectivity checks. Wreck airlocks require a prying tool or a breach.

Keep individual bundle contents disjoint within each site's weighted table. The entity table excludes
items already drawn. Keep bulky machines in single-item entries so they receive a wall position.
Only guaranteed cargo should include renewing materials.

The extra supply draw uses a shared pool and a shorter list for each profile. The selection draws on the
[base salvage tables](../Resources/Prototypes/Entities/Markers/Spawners/Random/Salvage/tables_loot.yml),
including emergency supplies seen in [Goob](https://github.com/Goob-Station/Goob-Station/blob/ba5f781d76b/Resources/Prototypes/Entities/Markers/Spawners/Random/Salvage/tables_loot.yml)
and crayons seen in [Monolith](https://github.com/Monolith-Station/Monolith/blob/b6d3a1ad4b9/Resources/Prototypes/Entities/Markers/Spawners/Random/Salvage/tables_loot.yml).
Use local item IDs and fixed fills so unvisited sectors can regenerate the same loot. Each group of six
supplies puts four items in a locker or crate and two on the deck. If no safe storage position remains,
the rest go on the deck. The rare, jackpot and gas rolls are independent of this draw.

The game rule's `SpaceBlockWrecksComponent` owns sector state and layout selections. The grid's
`SpaceBlockWreckResourcesComponent` tracks renewable piles after placement. Geometry and actual items
belong to the grid and its entities. The generator keeps no live registry of structures.
