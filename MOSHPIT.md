# Moshpit maintenance notes

See the [README](README.md) for the project overview, game modes and local setup.

## Repository documentation

`README.md` replaces the upstream project introduction, community links, contribution policies and clone
instructions with Moshpit's mode index and local launch commands. This directs readers to the fork's own
projects and configuration. The README links [private hosting](docs/playtesting.md) separately from loopback
play and the Button Race override. Both workflows use `Resources/ConfigPresets/Moshpit.toml` to keep gameplay
defaults in one place. Local commands pass it directly with loopback overrides. Hosts select it through
`config.presets` in the server's own `bin/Content.Server/server_config.toml`, keeping network settings and
access control local. When merging WizDen, check for changes to setup requirements, attribution and licensing.
Keep the upstream credits and license notices current.

The SpaceBlock objective in `README.md` follows the first hub loss countdown in the `MoshpitSpaceBlockRule`
prototype. Keep it synchronized with `lastStand` when tuning the time defenders have to counterattack.

Keep mode-specific design, playtest values and verification steps in [docs/gamemodes](docs/gamemodes/).
Link each mode from the [game mode index](README.md#game-modes) and update its status as it becomes playable.

## Working with upstream

**Every downstream commit that changes an upstream file must add or update `MOSHPIT.md` in that file's directory
or an ancestor directory.** Apply this to each affected path, including changes to prototypes and build files.

- Explain what Moshpit changes, why it needs the change, and how the change works. Name the affected files or symbols
  so someone resolving a future merge can find them.
- Keep the note close to the change. One note in a common parent can cover several related files. This root file
  can also hold notes for changes at the repository root or across projects.
- Update the explanation in the same commit, even if a note already exists. When reverting a patch, record what
  was removed and why. Git already keeps the history.
- Changes confined to Moshpit-owned files need no upstream note. When merging WizDen, document any downstream
  adaptations we make during the merge. Changes taken unchanged from WizDen need no explanation.

For example, a patch to `Content.Server/Voting/Managers/VoteManager.DefaultVotes.cs` could be documented in
`Content.Server/Voting/MOSHPIT.md`. A possible entry would read as follows.

> `VoteManager.GetGamePresets` filters the vote list through the server's allowed modes. This keeps station presets
> out of arcade votes while preserving upstream's player-count checks. Recheck the filter if WizDen changes how
> the vote list is built.

## Foundation

- **Content.** Fork WizDen and merge upstream periodically. Keep its tracking branch clean. Starting from Monolith
  would bring in substantial changes to unrelated systems. Evaluate individual ports for quality, dependencies,
  maintenance cost, and licensing.
- **Engine.** Target [Monolith's RobustToolbox](https://github.com/Monolith-Station/RobustToolbox) on the server for
  its work on networking, spawning, and grid collisions. Players use the stock engine from WizDen's CDN. We can
  change both client and server Content. Keep stock server builds possible for comparison and fallback.
- **Validation.** Before adopting a server engine revision, check the advertised client version, run a packaged
  stock client through a match and restart, and compare performance under representative load. The expected
  performance benefits are unmeasured for Moshpit.

## Game modes and code organization

Use SS14's lobby, game presets, map pools, game rules, and round cleanup. Keep voting disabled until a second
full mode exists. Run the mode vote during the lobby, before map loading, and limit choices to playable Moshpit
modes. Button Race stays available for tests only.

Each mode owns its player setup, objectives, win conditions, and results. Extract shared features when multiple
modes need them. Keep match state on the server and make its lifetime explicit, including disconnects, respawns,
and round cleanup. Store authoritative gameplay state on the component whose lifetime it follows. Systems can
keep service dependencies, caches and transient presentation state. Keep the game rule responsible for match
policy and coordinate entity behavior through the systems that own it.

For example, `SpaceBlockRuleComponent` keeps the roster, objectives and outcome. `SpaceBlockWrecksComponent`
shares the rule entity's lifetime and keeps sector history and loot settings. A hub owns its stock and timer,
a builder owns pending construction, and a member keeps their edge guard setting across lives.
Replicate personal status only to the attached player. Team access and movement prediction still need
shared player state.

Follow the useful part of [Goobstation's module design](https://github.com/Goob-Station/Goob-Station).
Keep fork gameplay in downstream client, shared, and server code. Put contracts needed by both upstream and
fork code in a small common layer when the first such contract is needed. Keep mode-specific decisions out of
upstream systems.

`SpaceStation14.slnx` groups `Content.Moshpit.Client`, `Content.Moshpit.Shared`, and `Content.Moshpit.Server`
under Moshpit so the IDE and solution builds see all three assemblies. Each references the corresponding WizDen
project. Client and server also reference Moshpit Shared. The dependency direction lets us add rules without
editing upstream gameplay. Development builds reuse the upstream `Program.cs` entry points and output directories
so Robust discovers both sets of assemblies. Full release builds produce libraries for the engine to load.
See the [packaging](Content.Packaging/MOSHPIT.md), [unit test](Content.Tests/MOSHPIT.md), and
[integration test](Content.IntegrationTests/MOSHPIT.md) notes for hosts that list assemblies explicitly.

Use existing events, component composition, and prototype inheritance where they fit. When a system lacks an
extension point, prefer a small general-purpose hook with the behavior implemented downstream. A partial class
can help when compiled into the same assembly. If adapting a subsystem would be harder to maintain than owning
a simpler replacement, give the mode its own system or prototype. Review upstream examples for correctness,
performance, and lifecycle assumptions before reusing them.

## Round results

`Content.Client/RoundEnd/RoundEndSummaryUIController.cs` closes the previous summary when entering gameplay
or replacing it with a new result. Short lobbies can leave it covering the next match. Keep the summary
available in the lobby and through the hotkey. Button Race and SpaceBlock no longer search the window tree
on each player attachment, so respawning or changing cameras leaves a manually opened scoreboard alone.

## Spectator cameras

`SpectatorCameraSystem.Watch` takes a mind and a server-selected position. Use a grid for a fixed
viewpoint or a body for a moving one. Calling it again moves the same camera. Transfer the mind to
another entity to end spectating. `MindRemovedMessage` cleans up the camera. The hidden camera in
`Resources/Prototypes/_Moshpit/spectator.yml` has an eye and a mind container. It blocks ghost attempts
locally so the mind keeps its own policy. Ordinary ghosts can warp and followers can break away on input.

SS14's mind owns the current body, spectator camera or ghost. SpaceBlock stores team membership,
the living body and the next respawn time. For a member without a body, `SpaceBlockSpectatorSystem`
checks `OwnedEntity` so a temporary admin visit leaves the underlying view alone. Use a locked camera
while the hub stands. After hub loss, reuse a valid ghost or spawn one for a connected player.
This avoids a second registry of views that could go stale on disconnect or mind wipe.

SpaceBlock treats `/ghost` like `/suicide` for players controlling their own body. Keep `PreventGhosting`
off the mind so Succumb and Say Last Words can pass their eligibility check and issue `/ghost`.
`Content.Server/Ghost/GhostSystem.cs` forwards `viaCommand` and `forced` to `GhostAttemptHandleEvent`
so `SpaceBlockRuleSystem.OnGhostAttempt` can route player commands to `SuicideSystem`, block automatic
attempts and leave forced admin commands alone. `OnGiveUp` handles `SuicideGhostEvent` before damage
so the normal death rules decide between a respawn camera and a free ghost. The console help in
`Resources/Locale/en-US/chat/commands/ghost-command.ftl` warns about this mode's lethal outcome
alongside the usual catatonia behavior.

Dedicated spectators keep the ticker's ordinary ghost. Place it once near a player or at the red hub
if everyone is down. Grid or map coordinates let the spectator fly freely and choose whom to follow.
Refresh their match snapshot on attachment and hub changes. `SpaceBlockStatusSystem` publishes the same
owner-only match information to bodies, locked cameras and ghosts.

The admin `respawn` command wipes the player's mind. `SpaceBlockRuleSystem.OnJoinedLobby` removes the
roster entry, cancelling any team respawn and updating the balance bonus. With the lobby disabled,
`OnLateJoin` handles the wiped mind directly. Joining again uses normal team balancing. Ordinary
reconnects keep the mind and team. `SpaceBlockTest.Observers.cs` exercises the console commands and
checks that the gameplay viewport uses the new body's eye.

## SpaceBlock team preferences

The [character editor](Content.Client/Lobby/UI/MOSHPIT.md) uses the same priority controls for teams
and jobs. `SpaceBlockRed` and `SpaceBlockBlue` store their own priority in a hidden loadout group.
This keeps the two teams out of the station job pool and lets each character save a High team and a
High job. The existing preference-unavailable field controls whether Never excludes a team completely.
With no lobby, players can join either team.

Keep the original `SpaceBlock` role and `TeamPreference` field for existing profiles. An unsaved side
starts from the old outfit. A legacy preference becomes High for that team and Low for the other.
Characters with no preference start at Medium on both sides. `Content.Shared/Preferences/HumanoidCharacterProfile.cs`
and the SQLite and PostgreSQL `profile.team_preference` columns still round-trip the legacy values.

`SpaceBlockRuleSystem.OnStartSpawning` shuffles ties, sorts by the difference in priorities and pairs
players from opposite ends. Exclusive choices sort beyond flexible ones. One extra player can join
before the sides would differ by two. Late joins fill the smaller roster first. A player who refuses
the available side can change priorities and retry. `Content.Shared/GameTicking/PlayerBeforeSpawnEvent.cs`
carries `StayInLobby` to the [server ticker](Content.Server/GameTicking/MOSHPIT.md) for this case.
The match roster keeps the assigned team through respawns and reconnects.

## SpaceBlock loadouts and team paint

`spaceblock_loadouts.yml` shares the wardrobe catalogue across roles. Each saves its own shade and
single-slot choices. `SpaceBlockLoadoutSystem` validates choices against their groups, fills required
defaults and dresses the preview and each spawned body. Cosmetic coats use plain clothing without
armor, storage or supplies. Starting gear supplies the pinpointer and advanced scanner. The wardrobe
marker excludes free items from appraisal so filling more slots cannot win a sudden-death tiebreaker.

The SpaceBlock autolathe pack offers a zero-material team paint sprayer only while the rule is active.
`SpaceBlockPaintSystem` intercepts a reachable interaction before the target can accept the sprayer
as cargo. The server checks the active hand and derives the color from the current holder's team.
The sprayer stores a shade or removal mode. `ItemTintComponent` stores removable paint separately
from an issued color. The client restores the original layer color on removal, copies shared hand
layers before tinting and leaves other layers such as trim and lights intact. `paint.swsl` uses a
weighted average of the sprite's linear RGB channels, lifts dark values and blends the tint with
18% of the original color. This keeps materials recognizable under paint. Each team retains a
vivid Bright shade alongside four softer choices.

`Resources/Maps/_Moshpit/spaceblock.yml` frames both hubs and marks the entrances and corners with
team tiles. Gray spawn tiles keep players visible. All these tiles inherit the same indestructible,
wire-accessible deck. The two muted shuttle tile recolors in `Textures/_Moshpit/Tiles` keep these
changes local to SpaceBlock. Each hub has a matching permanent tint and a softer light so nearby
equipment keeps its own colors.

## SpaceBlock visibility

`SpaceBlockRuleSystem.SpawnMember` links the first pocket's pinpointer to the opposing hub and turns it
on. A moving platform carries the signal with it. Once the hub is gone, replacement devices start without
a target. `Content.Server/Pinpointer/PinpointerSystem.cs` routes a missing or deleted target through the
normal distance-change check so the visualizer receives `Unknown` and clears the old arrow. Check both
the distance state and the client appearance when merging upstream changes.

`Resources/ConfigPresets/Moshpit.toml` disables `accessibility.vacuum_overlay` on the server. Most Moshpit
decks are open to space, so the vacuum shader washes out team colors throughout play. The preset leaves
personal overlay intensity settings and the simulation of vacuum unchanged.

`Resources/Maps/_Moshpit/spaceblock.yml` sets `RadarRangeLimit` to keep radar local even while
a pinpointer tracks a distant hub. The optional networked component in `Content.Shared/Shuttles/Components` lets
`Content.Client/Shuttles/Systems/ShuttleSystem.Console.cs` measure range to the nearest point of a
nonempty tile. A long hull can enter range well before its center. Transform the sensor into grid axes,
reject distant bounds and check occupied tiles in the search area so gaps and empty corners stay clear.
`Content.Client/Shuttles/UI/ShuttleNavControl.xaml.cs` uses that distance on IFF labels while keeping
coordinates centered. `Content.Shared/Shuttles/Systems/SharedShuttleSystem.cs` skips the minimum mass
on range-limited maps so a single tile registers. Explicit IFF hiding still applies.

`RadarConsoleBoundUserInterface` passes the scanner entity through `RadarConsoleWindow` to
`ShuttleNavControl`. A handheld scanner and a powered console can share a grid-relative origin.
`GetRadarRange` uses the device to pick the map's optional `handheldRange` (60 m here) for cell-powered
scanners and lift the cap on anchored, powered radar computers. Ghost and admin ghost viewers also use
the stock range. Shuttle navigation, docking and pings retain the map's 35 m limit for players. Filter
before drawing IFF edge labels and remove lost contacts as grids move. This limits the displays only.
The engine still replicates grid terrain to clients.

## Player chat

The Moshpit preset disables `chat.chat_sanitizer_enabled` so players can type casual messages as written.
`ChatSystem.Utility.cs` checks the switch before IC word substitution, automatic emotes, capitalization and
punctuation. `SharedChatSystem.cs` also checks it when processing radio prefixes. `CCVars.Chat.cs` replicates
the switch because the client parses those prefixes too. Keep channel selection, escaping, rate limits and
explicit emotes independent of these formatting rules.

## Controls

Avoid requiring repeated clicks for routine actions across Moshpit modes. For continuous work, let players
hold a control or select a quantity. Keep a single click precise and stop on release or item changes.
For layered construction, one drag applies at most one layer to each tile it crosses.

## SpaceBlock layout

`Resources/Prototypes/_Moshpit/spaceblock.yml` sets hub separation to 80% of the original ranges
for all three player counts. `SpaceBlockRuleSystem.RollHubPlacement` keeps the original random bearing
in 15% of rounds. In the other 85%, pick one of four cardinal directions and mirror whole-tile offsets
around the armory's center tile. Each hub sits at most two tiles off the bridge line so crews can build
straight across both gaps. Account for that lateral offset when bounding the hub-to-hub distance.

Keep the four local wreck positions per team and the shared armory. The armory is a guaranteed
flagship at the midpoint. `SpaceBlockWreckField` rolls one candidate per
33 m sector and favours larger wrecks near that midpoint. The rule reads hull sizes from the
[structure layouts](docs/structures.md) and reserves a three-tile margin per side even after rotation.
Keep the one-grid-per-tick limit and allow the field to finish loading in travel tests.

The wreck field stores the original midpoint and hub separation as the arena center and radius.
`SpaceBlockWreckField.Survey` rejects sites with outlying corners. `PlaceFlanks` leaves room for the
outer wrecks in short duels. `SpaceBlockRuleSystem.Boundary` checks physical grid centers and the
roster ten times a second. Correct overshoot and redirect outward motion so holding thrust cannot
escape. Only the warning flag goes to the attached player. Test long-distance sector unloading with
an enlarged radius while keeping normal rounds bounded.

## SpaceBlock hub and shop

`SpaceBlockMember` stores a personal SHOP marker deadline set at join. Each body receives that same
deadline and its home hub through the owner-only `SpaceBlockStatusComponent`. This gives late arrivals
a full 30 seconds without resetting on respawns or reconnects. `SpaceBlockHudSystem` reveals the hidden
`shopSign` layer on that client, then fades it over two seconds. Its 22 px offset and 0.15 s pulse
match the overhead KILL marker. Keep the RTG first for `ItemTint`.
The shop displays points to distinguish the shared balance from physical steel sheets. The existing
`Steel` field still holds that balance. `SpaceBlockHubSystem.OnDeposit` checks the same team, reach and
match restrictions as purchases and spends only whole refined diamonds that fit at 30 points each.
`Telecrystal1` and `BaseUplinkRadio` use the stock currency and empty store.

`SpaceBlockRuleSystem.Cleanup` checks direct children of the two home grids every five seconds.
A spent cartridge owns its expiry, reset on parent change. Removing only blood from solutions keeps
mixed spills intact. Check `IsBlood` when adding species with a new blood reagent.

## SpaceBlock wreck materials

`SpaceBlockWreckSystem.PlaceWreck` records the local tile, stack type and starting count of each
`renewableMaterials` drop on the wreck's `SpaceBlockWreckResourcesComponent`. Keep renewable stacks
out of optional bundles to avoid creating extra income. Keeping the record on the grid lets a captured ship resupply its crew and lets deleting or
unloading the wreck discard its timer. The original sector still follows the normal exploration rules.

The survey checks one deadline per wreck because its piles spawn together. Every `restockInterval`
(300 seconds), `RestockPile` adds one unit to each depleted spawn so a crew can harvest several
materials at once. Two spawns of the same material refill independently. Count matching loose stacks
on each original tile toward its starting cap so splitting stacks cannot boost production. Skip missing
tiles and carried items. Full piles bank no credit.

## SpaceBlock airlocks

Team-built airlocks need the same power and access rules as the four starter doors, even on a captured grid.
`Content.Server/Construction/ConstructionSystem.Graph.cs` passes the user who finished the transition to
`AfterConstructionChangeEntityEvent` after moving the installed board. This covers manual work and Quickbuild.
RCDs spawn objects directly, so `Content.Shared/RCD/Systems/RCDSystem.cs` raises `RCDObjectBuiltEvent`
from `Content.Shared/RCD/RCDEvents.cs` on the new object with the operator as its user.

`SpaceBlockAirlockSystem` sets the APC load to zero, disables the grid power requirement and programs
the installed reader once on completion. `Content.Shared/Access/Systems/AccessReaderSystem.cs` provides
`SetInitialAccesses` to replace previous permissions and record the finishing player's team as the original
access shown on examination. Otherwise a salvaged board could still show the enemy team. Later changes
still use ordinary access checks, wiring and dismantling. Keep the final assembly steps in the Airlock and
AirlockShuttle graphs distinct from security plating changes.

`SpaceBlockWreckSystem.PlaceWreck` directly spawns ordinary airlocks with their APC receivers intact.
It keeps `PryUnpoweredComponent` so salvagers can open an unpowered airlock by hand when they lack a
crowbar. Normal door activation starts the slower pry. Power, bolts and welds still prevent hand prying.
Rebuilding the door assigns team access through the normal construction events.

## SpaceBlock team radio

`SpawnMember` installs a permanent team implant on each life. `spaceblock_radio.yml` gives the wearer
`TelecomExempt` so team and Common messages work without base power or a telecomms server. Access stays
with the body and cannot be looted. `SpaceBlockRadioSystem` selects the team for `:h` and prevents a
second headset from swallowing or duplicating Common. `TeamRadioImplantsWorkWithoutTelecomms` checks
both channels, optional equipment and respawn.

## SpaceBlock movement in vacuum

`Resources/Maps/_Moshpit/spaceblock.yml` marks the arena map with `InherentGridGravity`.
`InherentGridGravitySystem` enables inherent gravity at grid startup, after `SharedGravitySystem` adds
`GravityComponent` and before a grid split transfers its occupants. This covers bases, wrecks, newly
built grids and detached pieces. Setting `Gravity` on the map itself would also affect open space and
prevent weightless jumps. `PlayerBuiltGridHasGravity` uses metal rods in open space to create a separate
grid and checks the builder's weight on both server and client. `SplitBridgeKeepsGravity` cuts a lattice
bridge under a player and checks both the fragment and the gap.

`SpaceBlockRuleSystem.SpawnMember` removes `TemperatureSpeedComponent` on each life. Players cool down
on exposed decks, and setting the cold injury threshold to zero alone still lets cold slow them by 30%.
Keep temperature simulation, heat damage and equipment modifiers active. Distance traveled in vacuum
causes no injury. Drifting critical players can be rescued just like those on deck.
`ColdDeckPreservesMovementSpeed` checks a chilled player with and without a duffel bag.

## Edge guard

Add `EdgeGuardComponent` to a moving body to give it the guard and its toggle action. The component
owns the enabled state, safe distance and popup cooldown. A zero distance requires continuous support.
SpaceBlock sets a 12 m landing range in `SpawnMember` and remembers `EdgeGuardToggledEvent`
for the next life. Other modes can set their own range without adding SpaceBlock components.

`EdgeGuardSystem` runs after the mover on both simulation hosts. At an unsupported step it uses the
same `TileRay` traversal as the directional scanner to find the launch edge and check the projected path
for another occupied tile, including lattice on either grid. Measure from takeoff in map metres and use
relative motion in each grid's axes. This projects current velocities. Steering, acceleration or impacts
can change the landing. The server sends a private popup only when the guard actually clips movement,
at most once every five seconds. Recheck support every tick so building a bridge still works while the
popup is on cooldown.

## NPC laser aim

`Content.Server/NPC/Systems/NPCCombatSystem.Ranged.cs` checks the current battery or basic ammo prototype
for `HitscanAmmoComponent` before leading a moving target. The SpaceBlock sentry uses the stock energy turret
AI with instant red beams. Predicting projectile travel aimed those beams past moving players and outside
the checked line of fire. Travelling projectiles retain the upstream lead calculation.

## SpaceBlock guidebook

The SpaceBlock guide now uses the standard Guidebook so its close button stays in the title bar and both
hands start free. Removed the illustration list, tabs and tab labels from `PaperVisualsComponent.cs`,
`PaperWindow.xaml.cs` and `paper-component.ftl`, restoring upstream paper behavior. `GuideImage` uses the
Guidebook's `IDocumentTag` extension point. `SpaceBlockHudSystem` opens the SpaceBlock entry on the first
playable spawn and records it in the local client configuration so spectators and returning players can
open it on demand. `SpaceBlockFeatures` links the mode-specific feature list from the quick start and
field guide. Keep the first page short for players spawning into a live round.

## Recycler construction

`Resources/Prototypes/Recipes/Lathes/Packs/cargo.yml` adds `RecyclerMachineCircuitboard` to
`CargoBoardsStatic` so every circuit imprinter can print it without research. The board and recipe in
`Resources/Prototypes/_Moshpit/recycler.yml` use the ore processor's material and stock part costs.
`Resources/Prototypes/Entities/Structures/Machines/recycler.yml` gives `Recycler` the `ConstructibleMachine`
parent and points `Machine.board` back to the new board. This lets the standard frame graph build and
recover the machine's parts. Keep the industrial reagent grinder's own board override when merging.

## Lathe search

`Content.Shared/Research/Prototypes/LatheRecipePrototype.cs` provides an optional localized `searchAlias`.
`Content.Client/Lathe/UI/LatheMenu.xaml.cs` matches it alongside the recipe name. The SpaceBlock weapons
lathe uses the standard Mk 58 name in its list and queue while still accepting `pistol` and `mk58`.
Only the team shop uses the “Loaded Mk 58 pistol” label.

## Floor placement

`Content.Shared/Tiles/FloorTileSystem.cs` exposes `CanPlaceOn` so Moshpit's drag controls can check the same
base turf and whitelist rules as a single click. The regular interaction still handles placement, permission,
obstructions and stack consumption. Keep the two paths on the same rules when merging tile changes.

`Resources/Prototypes/Entities/Objects/Tools/cable_coils.yml` gives `CableStack` the existing
`CablePlacer.overTile` option so players can wire finished floors without prying them up first. LV, MV
and HV coils inherit it across modes. Set `overTile: false` on a coil to require exposed subfloor.
The placer still checks reach, sturdy support and duplicate cables, and the floor still hides the wire.
SpaceBlock's permanent starting deck has no removable cover, so it counts as exposed subfloor.

## Engine selection

Moshpit pins `RobustToolbox` to `2daba33e957859dea8e2971c97b8f962414de7ac`, the engine revision used by
Monolith `87f9cc7b07d15944d4f8a7a14a5b5019d7e4e1de`. Its collision queries account for fixtures extending
past a grid's tiles, including during projectile sweeps. Grid root retention remains opt-in. The server
still targets stock WizDen `299.3.2`. Two packaged stock clients stayed connected through a SpaceBlock
round restart and spawned on the new decks. Recheck visibility on leaving and returning to a platform.

The [publishing tools](Tools/MOSHPIT.md) read the client version from the engine's project metadata.
`.gitmodules` sets the repository URL and names `main` for explicit `--remote` updates. Ordinary submodule
updates check out the recorded commit.

Use `git submodule update --init --recursive` on a fresh clone. Existing clones switching upstream URLs can run
`git submodule sync -- RobustToolbox` first. Keep the Moshpit pin when merging WizDen unless deliberately
upgrading the engine. For an upgrade, verify the client version and a real connection, then commit the updated
`RobustToolbox` pointer and this note together.

The initial WizDen Content base is `18dc4e6fcb98a0a516689f82f49cdce027152806`. Its stock engine for comparison is
`a97a4da1e194aa801ae52b93830e48af80f16306` (300.0.0). With a clean submodule, use
`git -C RobustToolbox switch --detach <commit>` to select an available revision. Build individual projects for
the comparison because `BuildChecker` can reset the engine during a solution build. Restore the Moshpit pin
with `git submodule update --init --recursive -- RobustToolbox`. A stock server needs its matching stock client.

## Lobby

`Content.Client/Lobby/LobbyState.cs` and `Content.Client/Lobby/UI/LobbyGui.xaml` omit the automatic daily
playtime reminder under the ready button. Players can still check their playtime on demand. Leave the
tracking manager, character statistics and round clock intact when merging lobby changes.

## Sound playback

`Content.Client/Audio/ContentAudioSystem.LobbyMusic.cs` retains the playlist even if the player joins with
music disabled. On playback add only the slider gain to the base volume so the initial level matches a
live slider update. The restart cue and `Content.Shared/Movement/Systems/SharedMoverController.cs` footsteps
also apply their base volume once. Recheck the distinction between `AddVolume` and `WithVolume` on merge.

`Content.Shared/Tools/Systems/SharedToolSystem.cs` plays zero-delay tool completions on the server for
all nearby listeners. The builder would otherwise miss the sound because instant actions never enter the
replicated do-after list. Timed actions still predict locally and exclude the builder from the server copy.

Welds lasting at least 2.5 seconds also play a quieter cue on successful start. Shorter actions already
finish within about one welding clip. In `Content.Shared/Sound/SharedEmitSoundSystem.cs`, check for an
empty grid tile when deciding whether to suppress a landing sound. The atmospheric space flag also covers
solid lattice where impacts should be audible.

The tool, toolbox, stock part and signaller prototypes under `Resources/Prototypes/Entities/Objects` use
WizDen's pickup and drop events. Keep thrown impacts separate and preserve the original landing clips.
The [sound audit](docs/sound-audit.md) records the source and license for the additional handling effects.
SpaceBlock's hub, scanner and starter machines use their own prototypes to control local ambience,
private confirmations and fabrication sounds. Keep each lathe's inherited material filters and recipes.

`Content.Client/Audio/AmbientSoundSystem.cs` raises `GetAmbientVolumeEvent` before starting a local
loop and when applying slider changes. Only sources that request updates get the event on subsequent
ambient checks. `Content.Moshpit.Client/Audio/AmbientFadeSystem.cs` uses it for the SpaceBlock hubs.
Track listening time on each client's copy of the source. Reduce the fan volume over 20 seconds and
recover over 30 seconds away or muted. Keep the regular distance falloff and purchase sound independent.

`Resources/Prototypes/Entities/Objects/base_item.yml` supplies ordinary hand drops through
`EmitSoundOnDrop`. The five generic effects are in `Resources/Prototypes/_Moshpit/audio.yml`.
Metal rods in `Objects/Materials/parts.yml` inherit these clips as they do in Goob and Monolith.
The metal impact cue sounded like a hit when setting rods down. Building lattice still uses the
separate tile placement sound. Backpacks, paper, metal sheets, steel tiles and circuit boards keep
their specific drop sounds.

Keep playback out of `Content.Client/Lathe/UI/LatheBoundUserInterface.cs` and
`SpaceBlockHubBoundUserInterface`. The client can recreate a window several times while reconciling
a predicted close. `Content.Moshpit.Server/Audio/MachineUiSoundSystem.cs` listens for confirmed
hub and lathe opens and sends one `MachineUiOpenedEvent` to the opener. The client calls
`UserInterfaceManager.ClickSound()` so it follows the same settings as menu buttons. This replaces
the machine beep. The close button already plays the standard click.

WizDen's space music condition excludes grids, including open-air platforms. In
`Content.Client/Audio/ContentAudioSystem.AmbientMusic.cs`, `GetScheduledMusicEvent` lets a mode
supply a song and start time for the listener. `SpaceBlockAudioSystem` reads the shared selection
from the owner-only `SpaceBlockStatusComponent`. The same client player handles ambient volume, seeks to the game
clock on late arrival and stops on the scoreboard. A driver's initial playing flag and gain can both
be zero. `Content.Client/Audio/ContentAudioSystem.cs` uses the requested volume in `Params` for fades.
Measure fades from their start on the game clock. First-time prediction can skip ticks, which made a
ten-second fade take nearly forty seconds on a slow client. Moving the slider cancels the pending
fade-in so mute takes effect immediately. `SpaceBlockMusic.Recording` converts measured amplitude
decibels into Robust volume units before the client applies the slider. Recheck that conversion if
`SharedAudioSystem.VolumeToGain` changes.

`SpaceBlockMusicSystem` owns scheduling on a separate `SpaceBlockMusicComponent` on the rule entity.
Read the hub state and deadline after the rule resolves both losses. Synchronize attached listeners on a
song change and send the current selection on status creation or reattachment, including returning ghosts.
Sample opposing players only when choosing the next song. Keep distances, identities and the roll on the server. A single shared
random choice limits what listeners can infer about an approach. A threshold crossing must never
cause a track change. Each hub loss schedules a finale using the recording length and the new
absolute deadline. The second loss supersedes the first song even if it is already playing.

## Automatic construction

All modes share the G catalogue, Quickbuild and the recent builds wheel. See the [menu notes](Content.Client/Construction/UI/MOSHPIT.md)
for the controls. `Content.Client/Construction/ConstructionSystem.cs` forwards both key states, sends a request
for each new placement or craft when Quickbuild is enabled and withdraws pending ghosts when erased. The
messages in `Content.Shared/Construction/QuickBuildEvents.cs` carry the recipe and placement to the server
and identify the builder's accepted recipes for local history. Load the wheel from client user data after
warming the recipe cache in `ConstructionSystem.Initialize` so missing recipes can be skipped on join.
The legacy `ConstructionSystem.Initial.cs` path still handles manual construction and sends recipe
acknowledgements to the builder alone. Quickbuild records a structure when the first physical stage
replaces the ghost, so a partially built frame stays in the recent builds wheel after supplies run out.
Items enter the wheel on completion.

`Content.Shared/Interaction/SharedInteractionSystem.cs` raises `AltInteractFallbackEvent` only after
collecting all alternative verbs and finding none. `AutoBuildSystem` marks interrupted projects that
still have a path to the original construction goal. It checks access, hands, interaction and the goal
again before restarting on Alt-click. Keep the existing context menu action available even when
another verb owns Alt-click. Interruption popups name that action when a project can be resumed.

The Ripley, H.A.M.T.R. and H.O.N.K. harnesses in `mech_construction.yml` declare a `defaultTarget`
like Vim so the same resume verb works on a fresh harness. When manual work has progressed along an
edge without a goal, Quickbuild can finish that edge without choosing the next branch. For mechs and
cyborgs, insert one missing part at a time through `Content.Shared/Construction/PartAssemblySystem.cs`.
Only set the assembly and signal success after the container accepts the part. Construction processes
the last insertion event to advance the step, so Quickbuild reads the graph again on its next update.

`BuildInventorySystem` searches carried supplies first, then loose items within the same two metres
as manual crafting. Both use `ConstructionSystem.Initial.cs`’s `SupplyRange`. Require
unobstructed access and pickup permission and exclude anchored items, other players' gear and the contents
of nearby containers. Recheck selected items after waits and merge stacks only when committing so a
cancelled build leaves floor stock in place. Return floor tools through the normal hand drop path.

`Content.Moshpit.Server/Construction/AutoBuildComponent` holds the active step, pending jobs and part choice
on the builder. `AutoBuildSystem` releases borrowed tools and cancels outstanding actions on shutdown.
Erasing a ghost withdraws matching placements and leaves other work queued. A failed attempt to start
dismantling preserves the previous construction goal until the replacement step can commit.
The part picker groups machine boards by board prototype, displayed name and resulting machine. Keep
one confirmation even for a single type. The server rechecks the original copies in inventory order when
the builder chooses, so a moved board can be replaced by an accessible duplicate. Other parts stay
individual because their contents or condition can differ.
Only send status for waits, part choices and queued work. A single instant craft never opens the panel.
`AutoBuildSystem` reads existing construction graphs and rechecks the current step, inventory and placement before committing.
The ordinary graph actions and node changes remain in the upstream system. `ConstructionSystem.Interactions.cs`
exposes `CompleteStep` so a successful automated action and a manual interaction advance through the same
transitions. During automatic dismantling, `PerformActions` gives `GivePrototype` no recipient so the
materials land at the worksite and the next tool still has a free hand. Other actions retain the actor.
`Content.Server/Construction/MachineFrameSystem.cs` shares `TryInsertPart` between manual use and Quickbuild.
Return success only after insertion so a rejected transfer cannot advance automation. Let the container system
validate the destination before removing an item from its source. Split only the required part of a larger
stack and merge it back if the frame refuses it.
`MachineFrameSystem.MissingParts` gives `Conditions/MachineFrameComplete.cs`, insertion and Quickbuild
one source for remaining quantities and part matching. Examine now shows the remaining number of tagged
and component parts after a partial fill. `ConstructionSystem.Graph.cs` previews the next edge without
retargeting a project, including the board removal loop before dismantling a frame. Use the same query
when committing after a delay. `SharedToolSystem.Welder.cs` accounts for ignition fuel before borrowing
a welder. Actual use still goes through the tool system's normal checks.
`AnchorableSystem.TryToggleAnchor` returns the started action ID so cancellation also stops wrench work.
`Content.Shared/Wires/SharedWiresSystem.cs` shares the maintenance panel interaction and its cancellable
action with the queue. Keep ordinary tool, access, anchoring and machine checks in those systems when merging.

`Content.Shared/Hands/EntitySystems/SharedHandsSystem.Pickup.cs` checks unequipping a slot against its wearer.
Passing the item as the inventory owner denied pickup of pocket tools. The shared check lets `BuildInventorySystem`
borrow and return a tool through ordinary hand events while respecting slot restrictions and occupied hands.

## Ballistic prediction

`ProjectileComponent.PredictFlight` opts straight, disposable rounds into local flight and Monolith server
sweeps. The pistol, magnum, rifle, light rifle, heavy rifle, caseless rifle and shotgun YAML files in
`Resources/Prototypes/Entities/Objects/Weapons/Guns/Projectiles/Bullets` set it on selected rounds.
Check inherited projectiles when adding triggers, penetration or other behavior. Special ammunition,
hitscan and thrown items retain their existing server launch paths.

`SharedGunSystem.Flight` shares the launch frame, inherited velocity, recoil and pellet fan between the
client and server `Weapons/Ranged/Systems/GunSystem` implementations. It draws once per eligible volley
from a deterministic stream on `GunComponent`. Network the stream, last fire time and current angle together
so rollback restores the next shot. `SharedGunSystem.OnShootRequest` rejects zero shooter-relative aim
before taking ammo to avoid normalizing a zero vector. The server still validates fire and owns casing ejection, ammo events,
impacts and damage. Keep the pellet fan centered on the original aim and apply the gun's spread modifier.

The local shooter uses predicted spawns for unacknowledged volleys. Robust deletes them on prediction reset
and replays pending requests. `Content.Moshpit.Client/Weapons/BulletPredictionSystem` advances the server's
replacement on the same timeline and predicts removal on hard contact. Refresh prediction after network
state changes, including reflection. `SharedProjectileSystem` and server sweeps share the shooter immunity
check on `ProjectileComponent`. Network its deadline so confirmed rounds retain the same grace period.

`Content.Moshpit.Server.csproj` includes `BulletSweepSystem` when the engine provides `SweptCollision<T>`.
It clips fast rounds before the next discrete contact, leaving hit processing in the existing projectile
system. `RequireProjectileTargetSystem.ShouldPassThrough` keeps untargeted prone bodies and similar blockers
consistent between sweeps and contacts. Stock builds retain discrete collision. When updating Robust,
recheck predicted spawn cleanup, event ordering, fixture filters and the sweep helper's availability.

## Hand switching

`SharedHandsSystem` derives the active hand bit from the registered network fields. Server `HandsSystem`
compares the entire modified mask with that bit so an isolated switch avoids copying and sending hand
lists and displacement data. Robust already includes unclassified changes in the mask. Keep full states
for those changes and for new hands. `HandsComponentActiveHandDeltaState.CreateNewFullState` uses the incoming
hand ID when reconstructing a snapshot so replay and in-place updates agree.

## Stock client protocol

Monolith now ships the compatibility fixes in the pinned engine. Full fixture states keep serializer IDs
aligned with WizDen 299.3.2. Actor changes send viewer-filtered UI states, empty ticks use regular game
states and visibility removals use fixed-width fields. We removed `MSBuild/stock-client.patch` and
`MSBuild/StockClient.targets` to avoid applying the same changes twice. Development and packaged servers
now use the same engine sources. Keep the launcher engine unchanged.
