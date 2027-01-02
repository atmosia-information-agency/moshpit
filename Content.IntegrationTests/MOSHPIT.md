# Moshpit integration tests

`Content.IntegrationTests.csproj` references the Moshpit client and server projects to build the complete project
graph. `PoolManager.Startup` adds the corresponding assemblies to each host and Moshpit Shared to both. This
keeps the integration hosts and YAML linter aware of downstream components when loading prototypes.

`Tests/Utility/SandboxTest.cs` loads and checks every client and shared assembly in its list so restrictions
apply to the same Moshpit code the stock client receives. Keep `Content.Tests/MoshpitAssemblies.cs` in sync.

`Pair/TestPair.Recycle.cs` clears the next round's preset before restarting a reused server. The ticker
normally retains that selection between rounds. Without the reset, a station test following a SpaceBlock
test can start the arena instead of its requested station. Clear it while the ticker is active because
the dummy ticker ignores preset changes.

`Tests/_Moshpit/LobbyPresetVoteTest.cs` uses a test pool to exercise the boundary between the vote
manager and the ticker. Send a client vote during the preload window, then restart to check cancellation.
Resolve ballots with and without a vote and check the actual round preset. The vote deadline uses real
time, so keep simulation ticks stopped until it elapses. Make both deadlines due on one update to
check the tally wins the race with automatic start. Explicit preset selection and `startround` cancel it.

`Tests/_Moshpit/InfiniteBuildingTest.cs` checks that independently generated sections have connected
floor and matching crossings on both axes. It compares the unfurnished and finished walls, checks for solid
2×2 blocks across joins, and checks glazing, door clearance and supplies using rectangular test layouts.
Moving a viewer away from the origin and back verifies eviction and reproducible fixture placement.

`Tests/_Moshpit/LongMarchTest.cs` uses a controlled room use, floor accent, lighting and guaranteed
two-item find. Compare staged growth with a direct request, including lights and furniture, with
and without contour jumps. For mixed previews compare the same sections with the origin loaded
first and last, including power runs and worktop contents. Force alternative and jackpot rolls on
a separate fixture and verify that both use the same winning surface, including repeated items.
Resolve every room use's floors through the live tile manager. Check that each arrangement has
room for every fixture to be approached, including rotated storage offsets. A blocked group would
otherwise fail every placement and disappear from the generator without an error.
Request windows wherever eligible and check mounting directions against the actual neighboring walls, even
across section boundaries. Put glass partitions among the worktops to catch lamps behind windows.
Force parallel halls with ordinary loops and merging disabled. Compare plans with and without
lateral crossings, and check the same doors after growing a distant section first. Force hallway
closets and check adjacent sections for one- and two-lane bypasses and display spacing. Compare a regional blackout with constant lighting on the same plan. On a paused map,
check the initial door state against access, collision, airflow, occlusion and the client sprite.
Connect a dead end to a parallel hall to verify that the detour bonus disappears once the shortcut opens.
Check that posts have empty floor, then exercise the lighting on a paused map. A return trip should
preserve removed supplies and new construction while unedited neighbors unload and regenerate.
Check for a nearby spawn map and compare placements with a distant section requested first.
Check that the starting display covers spawn and other surveys sample the disk by area. Compare every
tile of a remote survey with independently generated sections, including doors and windows. Check the
blank corners, then grow farther and check that drawing a chart left the same fixtures.
Force stocked crates and wired circuits on a test layout. Carry a tablet away before opening it, check its original survey point, and verify that
unloading and rebuilding a power network reconnects its monitor. A test monitor uses one generator's
full output while working. Check that nearby doors get continuous LV runs, additional generators
reach substations on HV and reversed section requests produce identical wiring and equipment.

`LongMarchTest.LocalHuntersRespectOccupantsAndStayCleared` forces a local hunter outside the safe
area and replays the seed with a body on the first spawn tile. Check that the hunter avoids the
body and beacon and that clearing the section survives a return trip. Paused previews stay empty.
`EncounterRampUsesDistanceThenProgress` separates the radial ramp from the approach to extraction
with a test destination, including a detour in the opposite direction.

`Tests/_Moshpit/MarchHunterTest.cs` builds small floor grids for sight, pursuit and obstacle tests.
Keep the claw speed, barrier durability and detour geometry controlled. Changing only prior damage
must be able to reverse a route choice. Check that the hunter can navigate a newly placed obstacle,
breach a blocked corridor and pursue beyond sight through an airlock in wave mode. Test a locker
that resists all of the ordinary slash damage. Dispatch and pursuit must agree on whether a
hunter can break it. Check damage to the locker before damage to its occupant and verify that a
roamer cannot acquire a hidden target. Vary route weights, ally count and removal on identical
floor. Test both sharing a breach and splitting around opposite open flanks. Surround an explorer
with expensive breakable walls on a wide floor and check that a wave hunter starts moving while
a search from the hunter alone would still be exploring the exterior.

`Tests/_Moshpit/LockerAtmosphereTest.cs` checks sealed and leaky storage at spawn, after closing
around an occupant and on reopening. Use different mixtures for a simulated tile and planetary air
to catch loss of tile priority or omission of the map fallback. Check oxygen as well as pressure.

`Tests/Power/StationPowerTests.cs` drops the per-map assertion against the removed APC overload
threshold. Retain the station battery endurance check. `Tests/_Moshpit/ApcBreakerTest.cs` instead
puts a controlled sustained load on a charged APC, then opens the breaker and checks the receiver.

`Tests/_Moshpit/ButtonRaceTest.cs` runs a win, a timeout and another win on one connected pair. It checks reach,
replication, result windows and round cleanup. The test moves the runner next to the button for a winning press
and shortens the deadline for the timeout. Walking the actual course remains a playtest.

`Tests/GameRules/AllGamePresetsStartTest.cs` requires a station and derives the expected CentCom
count from the loaded station prototypes. A preset can replace the fixture station with an arena
without evacuation. Keep the start and spawn assertions independent of the names in the rotation.

`LongMarchRoundTest` runs two explorers through death and a shared dawn. Check the locked ghost,
the new body and team extraction, then the case where the last survivor dies on the dawn tick.
Move the beacon to a nearby ungenerated section to exercise streaming and anchoring at test scale.
Check that arrival alone does nothing, activation replicates the marked floor, withdrawal pauses
charge and a different explorer can finish. Override the clock and drive a controlled night through the
main attack. Check that group spacing and attack times scale together. A mid-round day override
must leave the following day unchanged. Check that surviving hunters lose relentless pursuit at
dawn. Check cleanup after both outcomes.
Exercise joins on either side of reconnect grace expiry in the same tick to catch a late spawn
reviving a wiped team. Pause the rule and check the remaining time on resume. Remove the mode from
a live rule to check action, ghost, streamer and beacon cleanup. With PVS enabled, verify the local
client sees its own HUD state and the nearby teammate without that teammate’s private status.

Exercise the mental map through the client action while alive and spectating. Check explored markers,
private navigation across death and dawn, the preferred pad and fallback when it disappears. Exercise
pocket pinpointer binding and cleanup independently of the map selection. Check Common without
telecomms, with an extra headset and across the transition to spectator and back.
`MarchPortalTest` covers placement, timers, breakage and two-way crossings with cargo and hunters.

`MarchHunterTest` checks approach eligibility, rider and bag targeting, intercepts and the switch
back to roaming. The defense fixtures exercise real light attacks, client heavy selection at extended
range, server obstruction checks,
projectile travel, gate clearance, interrupted salvage, trap release and sentry targeting. Change fixture inputs to test behavior independently of playtest tuning.
`LongMarchMachineKitTest` round-trips the configured machines through a backpack and checks the
original entities, contents and power connections. Also try adding an occupant during a fold and
removing the component from a packed kit. The machine must resume simulation. Test hard collision masks
separately from loose clutter.

`Tests/_Moshpit` groups construction and interaction checks separately from SpaceBlock. Keep the fixture
names stable so test filters survive moves. `RuleCompositionTest` starts and ends test-only recipe and cartridge
rules independently. It checks pack eligibility, live material acceptance and menu filters, one cleanup
budget per grid, and the client view of a cartridge after its rule ends. `DisableFovRuleTest` checks
server and client eyes across CVar changes, overlapping rules and transfers to another body. It also
checks lighting and preserves eyes with FOV already disabled. Remove and reattach both the recipe
and FOV modifiers on running rules, including overlapping removals in a single tick.

`SpectatorSystemTest` exercises the shared observer lock outside SpaceBlock, including retargeting,
release and mind transfer. `SpaceBlockTest.Observers.cs` checks normal Ghost Warp choices and denied
requests, movement on both hosts, loss of a target and the return from a fixed hub view. Issue
`ghost` during an admin visit and check that the original ghost survives. `SpaceBlockTest.Radio.cs`
checks the client's actual speech, radio and whisper history while locked, visiting and released.

`SpaceBlock/SpaceBlockTest.cs` and its Arena, Bases and Players partials exercise body and ghost transitions, deadlines,
results and cleanup across successive rounds. It shortens timers and uses actual hub damage as well as forced
deletions for simultaneous events. The Teams and Loadouts partials cover saved team priorities, declined
seats and retries, independent outfits, respawn and client visuals. The Paint partial supplies the selected recipe's
materials, prints a sprayer and checks trim, paint removal and live removal of the tint component.
`MappedTeamVariants` records each grid's original tiles and marker transforms, then checks the configured
substitutions and the connection of every mapped sentry. Firing tests add their own unobstructed strip
at the edge of a base so the map designer can move or remove any sentry.
`SpaceBlockDefense` checks target acquisition separately from sustained fire. The turret starts on a
variable planning cycle, so timing both from exposure could leave a healthy target at 98 damage.
The edge guard tests use `ClearJumpLane` to pause field loading and clear the measured gap, including
possible landing sites along the diagonal impulse. A random wreck there legitimately allows the step.
`HubAcceptsOnlyWholeAffordableUnitsFromTeammates` exercises real item interactions, including a partial
stack, an enemy, an unmarked item, a custom value, repeated use before deletion and a hub without income.
The arena, wreck and furnishing checks exercise the configured population tiers, midpoint stock, encounter
odds and room arrangements. `ExplorationSpacing` checks the hull clearance and individual slot history
of packed sectors. Movement fixtures enable mobile bases for travel and boundary tests. Hull cargo tests
exercise optional piles, supply exclusions and invalid stack capacities with controlled profiles.
`SavedSpaceBlockLoadoutIds` checks compatibility with saved character choices.

`Construction/RecentBuildsTest` checks eviction with a fixed test graph and one more recipe than the
wheel can hold. It restores the history file before returning the client to the pool so that pinned slots
do not affect `WallAndRods` or `CatalogueAndWheel`. `Construction/InitialConstructionTest` sends requests
directly to the server, changes the site or permissions during a delay and retries with the same part.
It also checks terminal recipes with a shared output, hidden mirrors, queue limits and withdrawal of stale
jobs after reload. `Interaction/FloorDragTest` uses a protected grid to reject a pass, then verifies that
only a new drag retries the tile.

`Tests/_Moshpit/Interaction/BulletPredictionTest.cs` drives client shooting requests through replay, acceptance and
rejection. A test shell sets the volley size. Counted rounds exercise priority and fallback after a rule
change with PVS enabled. The fast sweep uses a test projectile with a known damage
type so unrelated damage on a bystander cannot be mistaken for an impact. It also checks close impacts
before acknowledgment.
`Content.IntegrationTests.csproj` defines `MOSHPIT_STOCK_SERVER` only for `-p:MoshpitStockServer=true`.
Use this for the stock comparison. A missing Monolith helper must fail the default build.
`Tests/_Moshpit/Interaction/HandDeltaTest.cs` checks when the server can send an active hand delta and verifies both
ways of applying that delta to a full snapshot.

The YAML linter checks static `ProtoId` fields against the shipped definitions. Keep references that
exist only inside `[TestPrototypes]` local to their fixtures, using typed properties or method locals.
The client and server serialization tests also validate these definitions, including localization keys.
