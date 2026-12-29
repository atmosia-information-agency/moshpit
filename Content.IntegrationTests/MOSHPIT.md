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

`Tests/_Moshpit/ButtonRaceTest.cs` runs a win, a timeout and another win on one connected pair. It checks reach,
replication, result windows and round cleanup. The test moves the runner next to the button for a winning press
and shortens the deadline for the timeout. Walking the actual course remains a playtest.

`Tests/GameRules/AllGamePresetsStartTest.cs` expects zero `StationCentcommComponent` instances for SpaceBlock.
Its rule replaces the fixture station with two platforms on an arena map that has no evacuation. Keep all
start and spawn assertions and the single CentCom expectation for the other presets.

`Tests/_Moshpit/SpaceBlockTest.cs` exercises the arena, body and camera transitions, destruction, deadlines,
results and cleanup across successive rounds. It shortens timers and uses actual hub damage as well as forced
deletions for simultaneous events. The Teams and Loadouts partials cover saved team priorities, declined
seats and retries, independent outfits, respawn and client visuals. The Paint partial prints a sprayer
with no materials and checks that painting and stripping worn gear preserves the issued shade and trim.

`Tests/_Moshpit/BulletPredictionTest.cs` drives client shooting requests through replay, acceptance and
rejection. It also checks close impacts and Monolith's fast projectile sweep through a prone bystander.
`Tests/_Moshpit/HandDeltaTest.cs` checks when the server can send an active hand delta and verifies both
ways of applying that delta to a full snapshot.
