# Moshpit maintenance notes

See the [README](README.md) for the project overview, game modes and local setup.
The [coding guidelines](docs/coding-guidelines.md) cover implementation, testing and collaboration.

## Repository documentation

`README.md` replaces the upstream project introduction, community links, contribution policies and clone
instructions with Moshpit's mode index and local launch commands. This directs readers to the fork's own
projects and configuration. The README links [private hosting](docs/playtesting.md) separately from loopback
play and the Button Race override. Both workflows use `Resources/ConfigPresets/Moshpit.toml` to keep gameplay
defaults in one place. Local commands pass it directly with loopback overrides. Hosts select it through
`config.presets` in the server's own `bin/Content.Server/server_config.toml`, keeping network settings and
access control local. When merging WizDen, check for changes to setup requirements, attribution and licensing.
Keep the upstream credits and license notices current.

`README.md` links the coding guidelines from Development and `AGENTS.md` directs agents to the same file.
Keep project rules and the maintainer's workflow there so developers and subagents can work from a fresh
checkout without access to another session's memory.

The SpaceBlock objective in `README.md` follows the first hub loss countdown in the `MoshpitSpaceBlockRule`
prototype. Keep it synchronized with `lastStand` when tuning the time defenders have to counterattack.

Keep mode-specific design, playtest values and verification steps in [docs/gamemodes](docs/gamemodes/).
Link each mode from the [game mode index](README.md#game-modes) and update its status as it becomes playable.
[Long March](docs/gamemodes/long-march.md) documents the playable night attacks, machine kits and
beacon charge. The fold-out room and object tracking remain proposals. Compare doorway defense and open
hall kiting against the same mixed group to see how much the approach matters. Keep the launch
instructions and README objective aligned with the playable version until the mode changes.
The Room Lab comparison documents the regional variation already present with Half-Cauchy sizes.
Keep the seed, settings and view coordinates with the image so later generator experiments can be
compared with the original layouts.

## Working with upstream

[Make upstream changes visible](docs/coding-guidelines.md#make-upstream-changes-visible). Edit an existing
prototype in place when changing it. Avoid partial prototypes and other overrides that can silently lose
their target. A conflict gives us a chance to reconsider the integration when upstream changes it.

Drive-by fixes are permitted for clear upstream correctness bugs encountered along the way. Check the
contract or reproduce the failure, verify the fix and document it here or nearer the change. Preserve
surprising behavior when the evidence leaves room for an intentional design choice.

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

Use SS14's lobby, game presets, map pools, game rules, and round cleanup. `Resources/ConfigPresets/Moshpit.toml`
selects the `lobbyPresetVote` pool in `Resources/Prototypes/_Moshpit/lobby.yml` and sets `vote.timerpreset`
to 60 seconds. `LobbyVoteSystem` reserves five seconds at the end of short lobbies (`vote.lobby_reserve`).
An empty `vote.lobby_preset_pool` or a selected preset outside the pool leaves the lobby alone, so hosts
can still run Button Race separately. `Content.Client/Entry/EntryPoint.cs` ignores the server-only pool
alongside `gamePreset`. The client gets localized options through the existing voting protocol.

[Round overrides](docs/playtesting.md#tune-the-next-round) are server-only. Read them in each rule’s
`Started` handler before spawning or scheduling, so a console edit affects the next match. `RoundOverrides`
reserves `-1` for the YAML value. Keep effective settings on the rule entity. Long March schedules each
pack using its assault’s ratio of configured to preset duration. Shorter assaults also shorten retries.
Skip warnings outside daylight on every dawn. Keep the preset attack tables intact. SpaceBlock’s guide
and announcements refer to the HUD countdown so they stay accurate when hosts change either deadline.

`Content.Server/Voting/Managers/IVoteManager.cs` and `VoteManager.DefaultVotes.cs` expose the standard
preset ballot for a supplied pool and duration. Use pool membership in place of `showInVote` for this
ballot so station modes stay out and the two arcade presets can stay hidden from unrestricted votes.
Keep the player-count checks, vote eligibility, random tiebreak and winner announcement shared. An empty
automatic vote leaves the selection intact. Player-called preset votes remain disabled in Moshpit.
See [the ticker notes](Content.Server/GameTicking/MOSHPIT.md) for preload and cancellation.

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
extension point, prefer a small general-purpose hook with the behavior implemented downstream. A C# `partial`
class can help when compiled into the same assembly. If adapting a subsystem would be harder to maintain than owning
a simpler replacement, give the mode its own system or prototype. Review upstream examples for correctness,
performance, and lifecycle assumptions before reusing them.

Keep behavior on the entity that supplies it. Choose [component boundaries](docs/coding-guidelines.md#let-content-choose-behavior)
that minimize implementation and maintenance complexity. Configure values, prototype IDs and resources
through the owning component's YAML or a typed prototype it references. Systems handle events, read the supplied
data and perform the operation. Use CVars for operator or user settings. Keep implementation details such
as numerical tolerances, work budgets and service state in code. Document any resource or gameplay value
that genuinely needs to be fixed in a system, including the performance or ownership constraint.
[Tests exercise behavior](docs/coding-guidelines.md#test-behavior-independently-of-content-choices) with
controlled inputs. A valid change to a designer's choice of value, item or resource must leave them green.

## Composing a preset

The [SpaceBlock preset](Resources/Prototypes/_Moshpit/SpaceBlock/preset.yml) starts four game rules.
Only `MoshpitSpaceBlockRule` requires two bases. Other presets can list any of the three
[modifiers](Resources/Prototypes/_Moshpit/game_rules.yml) independently. Keep their settings on their own
rule entities so ending one leaves the other rules alone.

| Feature | How to opt in | Scope |
| --- | --- | --- |
| Reduced launcher damage | Add `MoshpitLowDamageGrenades` | `CartridgeProjectilesRule` substitutes the projectile once when a matching cartridge initializes. Ending the rule affects future cartridges. |
| Directional scanners | Add `MoshpitScannerRecipes` or issue a `DirectionalScanner` item | `ExtraLatheRecipesRule` adds packs at recipe lookup on machines with the required static pack. The item controls range, cooldown, hit pitch and arc persistence. |
| Deck cleanup | Add `MoshpitDeckCleanup` and mark each eligible grid `CleanupDeck` | Only loose items and spills on marked grids participate. |
| Fixed machinery | Add `FixedStarterMachine` to a self-powered machine | Removes construction, anchoring, panel and extension cable interactions at map init. Power and damage settings stay on the prototype. |
| Unlocked recipes | Add `UnlockedLathe` to one lathe or `UnlockLatheRecipesRule` to a game rule | Both request the machine's research and emag packs before `LatheSystem` handles `LatheGetRecipesEvent`. Only the machine component supplies optional extra packs. Material costs still apply. |
| Open-deck survival | Add any of `VacuumSurvival`, `ColdSurvival`, `NoHunger`, `SpawnSprintSpeed` and `EyeProtection` to a fresh body | The first four make one-time changes on map init. `SpawnSprintSpeed.speed` leaves walking speed alone. |
| Guard AI | Use `WreckGuard` and its [HTN task](Resources/Prototypes/_Moshpit/wreck_guard.yml) | The guard sets its sight, leash, pursuit, melee and detour settings. Hostility follows NPC factions. A potential target can veto `WreckGuardTargetAttemptEvent`. |

Within `Content.Moshpit.Server/SpaceBlock`, `Match` owns the roster and victory, `Arena` places bases
and sets the boundary, `Bases` holds equipment attached to those grids, `Players` handles lives and
observers, and `Wrecks` handles exploration. Keep both hub losses, respawns and the survivor count in
one ordered update. A second loss on the deadline tick can change the result. Music needs that deadline
and both rosters. Wrecks and the boundary need the original geometry and current player bodies. These
systems run on components of the match rule. Team paint, access, radio, shop permissions and spectator
targets still depend on team or life state. The underlying item tint, spectator lock, edge guard, grid gravity
and structure generation systems are already available to other modes.

`SpaceBlockRuleSystem` adds the preset's `playerComponents` on every life without replacing an existing
component. It raises `SpaceBlockSpawnEvent` on the team member before transferring the mind. The equipment
system reads starting gear and the optional implant from the same side's settings that supply the
sentry faction, access and map replacements. The rule also supplies the optional `guide` entry.
Keep disconnected players' saved outfits usable without a session.

Generated event subscriptions depend on the `Robust.Shared.Analyzers` global import and a private
`JetBrains.Annotations` reference in the downstream projects. The generated source uses both namespaces.

## Round results

`Content.Client/RoundEnd/RoundEndSummaryUIController.cs` closes the previous summary when entering gameplay
or replacing it with a new result. Short lobbies can leave it covering the next match. Keep the summary
available in the lobby and through the hotkey. Button Race and SpaceBlock no longer search the window tree
on each player attachment, so respawning or changing views leaves a manually opened scoreboard alone.

## Locked observers

Call `SpectatorSystem.Watch(mind, fallback, allowed)` each active tick after resolving deaths and respawns.
Pass living bodies in preferred order. A valid choice survives roster changes. With no targets the normal,
non-returnable observer stays at `fallback`. SpaceBlock supplies the team's hub coordinates and uses the
same survivors as the victory check, preferring connected players. Losing a hub cancels respawns but never
unlocks scouting. The old camera prototype and rule setting are no longer needed.

`SpectatorLockSystem` snapshots network IDs for the owner, including targets outside view, and vetoes
`UpdateCanMoveEvent` on both hosts. `Content.Shared/Follower/FollowerSystem.cs` queries
`GetFollowTargetsEvent` before offering the follow verb, changing target or breaking away on input.
Null permits free movement. An empty list means no targets. When flushing a map, let it delete followers
with their parents instead of trying to attach them to the terminating map.

Keep the same check in `SharedGhostSystem` for chat and `SharedPortalSystem` for the traversal verb.
`Content.Server/Ghost/GhostSystem.cs` filters the normal player list and random selection, omits locations,
disables global Ghostnado choices and routes direct requests through follow validation, even for forged
location IDs. `WarpCommand` and `GhostRoleSystem` must not bypass the lock through a direct teleport or
role takeover. None of these restrictions apply to ordinary observers or admin ghosts.

`Content.Server/Chat/Systems/ChatSystem.cs` and `ChatSystem.Utility.cs` check the follow restriction
before granting map-wide hearing or clear whispers. `GhostSystem.OnGhostHearingAction` ignores the switch
while locked so releasing the view restores the original hearing preference. Keep both checks on the
server. The stock observer also receives every radio channel across maps. `SpectatorSystem` vetoes
`RadioReceiveAttemptEvent` unless the channel reaches the observer's map and the mode grants access via
`CanSpectatorHearRadioEvent`. SpaceBlock grants the home team's configured implant channels, even when
no teammate is alive to follow. Recheck both the radio message and its local whisper when merging.

`Watch` checks `OwnedEntity`, not the current visit. `AGhostCommand` visits from a locked ghost and
`GhostSystem` keeps it on player detach so reconnecting or returning from an admin visit restores the
same view. `SpectatorSystem` rejects non-forced ghost attempts during that visit before the stock path
can replace the owned ghost and disrupt respawn. Mind removal still deletes the ghost on respawn or wipe.
Use `SpectatorSystem.Release` on the owned ghost when ending a rule mid-round. Postround releases all
locks automatically.

SpaceBlock and Long March treat `/ghost` like `/suicide` for players controlling their own body. Keep `PreventGhosting`
off the mind so Succumb and Say Last Words can pass their eligibility check and issue `/ghost`.
`Content.Server/Ghost/GhostSystem.cs` forwards `viaCommand` and `forced` to `GhostAttemptHandleEvent`
so `SpaceBlockSpectatorSystem` and `LongMarchRuleSystem` can route player commands to `SuicideSystem`,
block automatic attempts and leave forced admin commands alone. `OnGiveUp` handles `SuicideGhostEvent` before damage
so the normal death rules can assign the locked ghost and schedule any respawn. The console help in
`Resources/Locale/en-US/chat/commands/ghost-command.ftl` warns about both modes' lethal outcome
alongside the usual catatonia behavior.

Dedicated spectators keep the ticker's ordinary ghost. Place it once near a player or at the red hub
if everyone is down. Grid or map coordinates let the spectator fly freely and choose whom to follow.
Refresh their match snapshot on attachment and hub changes. `SpaceBlockStatusSystem` publishes the same
owner-only match information to bodies and both kinds of observers.

The admin `respawn` command raises `PlayerRespawnResetEvent` after wiping the mind and before deciding
where to send the player. Drop roster membership and any pending team respawn there. After a hub loss,
a server without a lobby can send a player directly to observation. Ordinary reconnects keep the mind and
team. Admin erase also removes membership, including for disconnected players. Ending a rule during play
releases locked observers, disables sentries and removes the match HUD. Existing bodies keep
`SpaceBlockPlayer` so `GetAccessTagsEvent` still supplies the team tag to ordinary access readers.
The match's ghost and suicide handling ends with the rule. Late joining still respects the operator setting.
Restart already handles mind and entity cleanup. See the [ticker notes](Content.Server/GameTicking/MOSHPIT.md).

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

The single `spaceBlockLoadout` prototype in `SpaceBlock/loadouts.yml` maps team roles, legacy profiles,
priority choices and paired shades by their saved IDs. The lobby needs this catalogue before a rule exists.
The Jobs tab tints a shared badge with the saved team shade and draws a white R or B over it.
Keep the dark border and transparent corners of the standard job sprites. Tinting only the badge
keeps the letters readable as the player changes shades.
The client and server invalidate their cached reference on prototype reload. Each role saves its own shade and
single-slot choices. `SpaceBlockLoadoutSystem` validates choices against their groups, fills required
defaults and dresses the preview and each spawned body. Cosmetic coats use plain clothing without
armor, storage or supplies. Starting gear supplies the pinpointer and advanced scanner. The wardrobe
marker excludes free items from appraisal so filling more slots cannot win a sudden-death tiebreaker.

The SpaceBlock autolathe pack offers a zero-material team paint sprayer only while the rule is active.
`SpaceBlockPaintSystem` intercepts a reachable interaction before the target can accept the sprayer
as cargo. The sprayer's `whitelist` and `blacklist` in `SpaceBlock/paint.yml` select eligible targets,
including crates and lathes, while excluding bodies even if they can be picked up. The server checks the active hand and derives the color from the current holder's team.
The sprayer supplies the starting shade, shader, mist and cooldown. `ItemTintComponent` stores removable
paint and its shader separately from an issued color and shader. The client restores the original layer color on removal, copies shared hand
layers before tinting and leaves other layers such as trim and lights intact. `paint.swsl` uses a
weighted average of the sprite's linear RGB channels, lifts dark values and blends the tint with
18% of the original color. This keeps materials recognizable under paint. Each team retains a
vivid Bright shade alongside four softer choices.

`Resources/Maps/_Moshpit/spaceblock.yml` frames both hubs and marks the entrances and corners with
team tiles. Gray spawn tiles keep players visible. All these tiles inherit the same indestructible,
wire-accessible deck. The two muted shuttle tile recolors in `Textures/_Moshpit/Tiles` keep these
changes local to SpaceBlock. Each hub has a matching permanent tint and a softer light so nearby
equipment keeps its own colors.

Removing `ItemTintComponent` from a live item restores its original sprite layer color and removes only
the shader applied by the tint. Refresh held and worn layers while the component is stopping.

## SpaceBlock visibility

SpaceBlock opts into `MoshpitDisableFov` so players can see past walls while lighting and cover still
matter. `DisableFovRuleSystem` uses the stock `SharedEyeSystem.SetDrawFov` on player attachment and
when the active rules or `moshpit.disable_fov` change. This server CVar defaults to `true`. Setting
it to `false` restores the usual mask immediately. The override marker on each affected body restores
its eye on detach or when the last override ends. Skip ghosts and eyes that already have FOV off.

`SpaceBlockHudSystem` adds the assigned team's dot to `GetStatusIconsEvent` for living and critical
SpaceBlock bodies. Use the replicated team so exchanging clothes cannot change the indicator. The
`teamDots` entries in `SpaceBlock/loadouts.yml` use the humanoid status bounds to center the dots above
both teams. Keep the dots shaded and subject to normal container and stealth checks, including for
spectators. `visibleToGhosts: false` disables the stock ghost bypass of those checks.

`SpaceBlockEquipmentSystem` configures pocket devices marked `HubPinpointer` in `SpaceBlock/gear.yml`.
`targetHome` selects the friendly hub and `activate` turns the device on. The issued device tracks the opponent.
A moving platform carries the signal with it. Once the hub is gone, replacement devices start without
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
`ShuttleSystem.GetRadarRange` raises `GetRadarRangeEvent` on the viewer and then the device. This keeps
power sources and ghost policy out of shuttle display code. `Content.Moshpit.Client/Scanning/RadarRangeSystem.cs`
lets ghosts use stock range. It applies the map's optional `handheldRange` (60 m here) to cell-powered
scanners. Setting `unlimitedPoweredConsoles` on the map exempts anchored,
powered radar computers. Shuttle navigation, docking and pings retain the map's 35 m limit for players. Filter
before drawing IFF edge labels and remove lost contacts as grids move. This limits the displays only.
The engine still replicates grid terrain to clients.

## Player chat

The Moshpit preset disables `chat.chat_sanitizer_enabled` so players can type casual messages as written.
`ChatSystem.Utility.cs` checks the switch before IC word substitution, automatic emotes, capitalization and
punctuation. `SharedChatSystem.cs` also checks it when processing radio prefixes. `CCVars.Chat.cs` replicates
the switch because the client parses those prefixes too. Keep channel selection, escaping, rate limits and
explicit emotes independent of these formatting rules.

### Animated emotes

Use **Y → General** for Spin, Flip and Jump. Emote chat (Shift+Apostrophe) and the `me` command
also accept `spin`, `flip`, `does a flip`, `jump` and `bounce`. The standard `bind` command can
invoke `me spin`, `me flip` or `me jump`. Leave Flip Object on its own binding.

`Content.Shared/Chat/Prototypes/EmotePrototype.cs` gives emotes an optional `animation` so every
input path uses the same approval checks and motion settings. `Resources/Prototypes/_Moshpit/emotes.yml`
sets durations in seconds, whole turns and jump height in tiles. The server sends a one-shot event
to players in visual range after an accepted `EmoteEvent`. Never store the last emote on the networked
entity. A late viewer would replay it. The client tracks active motions on `EmotePlaybackComponent`.
Spin cycles the sprite's facing independently of a flip or jump. Preserve the actual transform for
movement and aiming. Leave a new rotation from falling alone and apply jump height relative to the
current offset. Check that the sprite settles when the speaker leaves view and returns.

The behavior follows [Monolith's wheel and triggers](https://github.com/Monolith-Station/Monolith/blob/d4d08d59654fbea62d247b5f71d963f9c33390b9/Resources/Prototypes/_Goobstation/Actions/emotes.yml)
and [Goob's animation timing](https://github.com/Goob-Station/Goob-Station/blob/ba5f781d76b6ba4490ad1821f9770007e43bb4a5/Content.Goobstation.Client/Emoting/AnimatedEmotesSystem.cs).
Moshpit uses its own implementation and original icons in `_Moshpit/emotes.rsi`.

## Controls

`ContentKeyFunctions.EquipSuitStorage` moves the entire tank-slot item between suit storage and the
active hand. Keep the human context in `ContentContexts.cs`, the `KeyRebindTab.xaml.cs` entry,
`options-menu.ftl` and the controls guide in sync. `Resources/keybinds.yml` assigns F to this action
and Alt+F to Flip Object so drawing equipment cannot flip the object under the cursor. Shift+H keeps
smart equip. Both actions use the predicted checks in `SmartEquipSystem.cs`. Direct equip skips
storage and item-slot contents and leaves two occupied slots alone. Only pick up an unequipped item
when removal succeeds so a pending clothing delay or a cancelled removal cannot be bypassed.

Avoid requiring repeated clicks for routine actions across Moshpit modes. For continuous work, let players
hold a control or select a quantity. Keep a single click precise and stop on release or item changes.
For layered construction, one drag applies at most one layer to each tile it crosses.

`HeldUseSystem` sends `HeldUseStartEvent` and `HeldUseRepeatEvent` to the active item. A handler
requests another pulse by setting the delay. The normal interaction owns the first click. The input
system owns release, hand swaps and prediction checks. `FloorDragInputSystem` remembers every attempted
grid cell until the next press. An interaction can spend material even when the turf stays unchanged.
The server still checks the original base tile for delayed samples. `DirectionalScanSystem` requests scans.
Paused scanners and sprayers reject use so resuming cannot add the pause to a newly started cooldown.
The edge guard popup timer also follows the entity's pause. Edge guard toggles and restoration use the same
setter. The server verifies the active hand, interaction and cooldown.
`SpaceBlockSpectatorSystem` vetoes `RepeatScanAttemptEvent` for watchers, so scanning needs no roster.

## Mob pushing

`Resources/ConfigPresets/Build/development.toml` and `Resources/ConfigPresets/Moshpit.toml` keep
`movement.mob_pushing` off in every mode. The upstream development preset enabled it in Tools builds.
Disabling pushing mid-contact used to freeze the speed penalty because both hosts stop ticking the
collision buffer. `Content.Shared/Movement/Systems/SharedMobCollisionSystem.cs` clears pending pushes
and refreshes movement speed on disable. Ignore late push messages while disabled. Check the squared
length and speed for finite values before caching either input, since even a finite vector can overflow
when squared. A zero push clears the modifier even with a zero minimum. When merging,
check that switching off during contact restores normal movement with unrelated modifiers intact.

## APC breakers

All Moshpit modes allow sustained loads on an APC. A Long March circuit can draw more than 20 kW
from several RTGs. The former three-second trip timer shut down the whole circuit even with adequate
power. `Content.Server/Power/EntitySystems/ServerApcSystem.cs` still handles manual switching, EMPs,
UI and charge state. Leave actual generation, storage and distribution limits to the power solver.

`Content.Shared/APC/ApcComponent.cs` and `ApcSystem.cs` no longer store or clear overload state.
The shared UI refresh delay is read-only so one world cannot change it for another.
Keep the state enums and UI message in `SharedApc.cs` in sync with `Content.Client/Power/APC/`
`ApcVisualsComponent.cs` and `UI/ApcMenu.xaml.cs`. The sprite tables omit tripped states and
`Resources/Locale/en-US/ui/power-apc.ftl` shows delivered watts without a breaker threshold.
Check the sustained-load and manual breaker test when merging upstream power changes.

## Door prying

To keep a power outage from slowing travel across every room, `PryUnpoweredComponent` defaults
hand prying to the door's base time (1.5 seconds on standard airlocks and windoors). Firelocks keep
their own hand speed and hazard penalty. `PryingSystem` tells `GetPryTimeModifierEvent` when the
user has a separate prying tool. `SharedAirlockSystem` removes the tool delay only while unpowered
and unbolted. `SharedFirelockSystem` removes it even during an alarm and still warns about pressure
or heat. Keep the zero-duration action on the normal pry path so permission checks, sounds, door
animations and the firelock cooldown still apply in every mode.

`Content.Shared/Prying/Components/PryingComponent.cs` defines `PryAttemptEvent`. Raise it in
`PryingSystem.StartPry` for the firelock warning. Hunters also query pry duration during pathfinding,
so keep `GetPryTimeModifierEvent` free of popups. Recheck that the original tool still supports
prying when the action finishes. A disabled or removed tool must cancel the action.

## Infinite building preview

`infinitebuilding <seed>` tests continuous generation on a separate paused planet. See the
[preview instructions](docs/structures.md#endless-building-preview). The mapping command leaves live
modes unchanged. `StructureGenerator.GenerateSection` uses intact wreck hulls. Each pair of neighboring
sections leaves complementary lengths of their perimeter open, with a two-tile crossing where they meet.
Collapse any remaining parallel walls onto the side with more connections. Fill setbacks with indoor
floor and connect open areas before furnishing, so furniture cannot determine how walls are cut.

New openings reserve clear approaches. Fit doors between solid jambs, then place banks of glass with
solid posts and two clear tiles on both sides of each pane. Each eligible room gets one small find on a
worktop from the layout's `supplies`.

[Room Lab](docs/structures.md#room-lab) packages the section generator in a standalone HTML file. It
reads room footprints, deck indices and corridors after the walls are joined. To compare floor plans
without section boundaries, the lab also grows a single connected plan from exposed walls in seed order.
The browser experiment compares bounded sizes with uncapped Lomax and half-Cauchy proposals. Reserving
rectangles and drawing nearby tiles on demand keeps extreme samples affordable. A subset of branches
can advance early and corridors can run along their parent wall to reduce the bias toward radial layouts.
A shared merge chance lets adjacent corridors or matching rooms sometimes keep a dividing wall and
its usual doorways. The seed and original pair of room IDs give the same roll along the entire wall,
including deferred edges and cleanup, without changing the footprints or consuming shortcut draws.
An independent roll can widen an existing corridor passage across the shared part of a short end.
The chance scales with elongation so long parallel walls stay intact. The opening tiles preserve
separate corridor identities. The preview can omit doors and windows facing corridors on both sides
without removing entrances or changing room fixtures. Wall thinning returns floor to its owner even
with merging off. Newly exposed edges are
checked until no redundant wall strips or tips remain inside the joined space.

Room Lab's continuous diffusion mode uses locally smoothed world-coordinate fields to repeat bay
proportions and align corridors across the building. Its optional [biomes](docs/structures.md#room-lab-biomes)
let Long March experiments vary architecture and room themes without section boundaries. `biomes.js`
blends weighted presets around seeded region centers, then adds independent smooth drift and jumps.
The original patch model keeps saved layouts reproducible. The domain wall experiment uses the sign
of a cubic B-spline noise field per setting. Sampling each channel independently lets the boundaries
cross without depending on traversal order. To preserve each biome's baseline across most of the
map, enclosed domains confine a step to one irregular loop. Periodic spline noise varies the radius
of a rotated ellipse. The diameter limit and spacing prevent same-setting loops from joining into
unbounded chains. Independently positioned loops for other settings can still overlap. The preview
traces both models' boundaries with marching squares.
Choose settings at the proposal anchor so even very long halls stay intact. Shared
walls average both pieces' chances. Deal the usual shuffled card before a regional theme override to
keep the deck in sync. The overlays sample world coordinates independently of growth. At overview zoom,
intermediate frames use one pixel per tile to keep redraws affordable while exploring several regions.
The original section diffusion remains available for comparison. The preview places furniture in
proportion to floor area, including themed arrangements for larger rooms. It keeps aisles between
work areas so connectivity checks stay local. Fixtures and worktop loot are estimates. Toggle the
overlays independently to inspect the underlying layout.

`InfiniteBuildingComponent` on the map grid owns the seed, layout and generated fixture IDs. A server
system loads the nearest missing section and retires at most one distant section per tick. The view
bounds include all attached players and a capped allowance for zoom. The preview supplies planetary air
and gravity directly so biome streaming cannot replace its floors. Distant edits expire with the section.

## Long March matches

`MoshpitLongMarch` uses an empty station grid on the ticker's map. `LoadingMapsEvent` selects that
arena even with a development map override. `InfiniteBuildingSystem.StartMarch` prepares the origin
before map initialization. Growing the whole plan out to extraction at startup would stall the server.
The pocket pinpointer tracks the unanchored beacon at the seeded target while the building streams. When its
section loads, anchor it to the nearest free tile there, excluding furniture and anchored fixtures.
Only an anchored beacon can trigger extraction. The game rule owns the seed, beacon, roster, profiles,
clocks, pending groups, dispatched hunters, charge progress and result. Keep tuning, sounds and
hunter prototypes in `long_march_preset.yml`.
`LongMarchStatusComponent` sends phase deadlines, nights survived, waiting state and charge
to the owner. Replicate the reachable tiles separately on `MarchBeaconComponent` for nearby clients. `longmarch.seed`
selects a repeatable route for the next round. Zero requests a new seed.

Keep the shared `MarchAtlas` on the rule and each
`MarchNavigator` on the roster entry so teammates keep tracking the same person across death and
dawn. Store the last known position on death. Trace sight only from connected, conscious explorers
outside containers. Stop at occluders and share lookups across overlapping
sightlines. Remember terrain separately from the streamed building. Only open maps receive changed
16×16 pages in bounded batches, nearest first. Resume a partial batch on reopen and reset it on
disconnect. The client caches pages across lives and uses the grid identity to separate rounds.
When an expedition member finishes reading a station map, `MarchChartReadEvent` imports its
original architecture into empty cells on that grid's atlas. `MarchMapChunk` reserves the high bit
for charted cells. Keep zero for unknown terrain. Sight replaces a chart even when the terrain type
matches, so the client brightens the tile and removes the charted label. An overlapping chart must
never overwrite an observation. Include charted cells in waypoint and marker checks and all known
pages in Overview so disconnected plans can be found. Apply the tint before averaging zoomed-out tiles.
Keep navigation on the map. Send the private target or waypoint only while viewing. Use the local
predicted transform each frame for the live pin and follow camera, leaving the death site fixed for
spectators. Dragging or framing the overview suspends follow. Scale icons, labels and hit areas with
zoom. Reduce distant pages in powers of two to fit the same texture and skip unexplored samples.
At small window sizes, put the bearing in the title, shorten pin labels and show the target list
and key on demand. Overlay the controls on hover so they never move the camera. Keep the same
chart across layout switches to preserve pan, zoom and cached pages. Remember closed minimap bounds
and zoom locally until the grid changes or the round restarts. Beacon linking opens separately so it
cannot overwrite the explorer’s preferred minimap placement.
Classify observed floor using the existing plan and survey room palette without growing the plan
or exposing unseen tiles. Live structures take priority. Show the dawn preference only when set.
Use roster IDs and world positions for distant contacts so navigation never requires their entities
in PVS. Validate membership, explored ground, marker ownership and live portal state on the server.
Pause phase and survey deadlines with the rule. Reconnect grace follows server time.

`LongMarchEquipmentSystem` binds each starting pocket pinpointer to extraction, independent of the
map selection. Clear pointers by target at teardown so dropped units lose the bearing too. It adds
the permanent Common implant from the loadout catalog to every
new body, including late arrivals and dawn replacements. Its independent radio channel works
without telecomms or an equipment slot. Waiting ghosts receive only the map and spectator actions.

`MoshpitMarchPortalRecipes` adds the burst beacon to autolathes for this preset. Deploy and fold
the same entity to retain damage, label and cooldown. Check reach again when linking. Both anchored
endpoints own their timers and reciprocal links. Move a pull chain together and suppress return
until arrivals leave the pad. Include hunters and cargo. Closing either end starts recovery on both.
The folded case and deployed pad share a shaded metal palette. Keep the lower panel clear for the
countdown over the active vortex and recovery indicators.
The map offers deployed pads for dawn even during recovery. Revalidate at dawn and use cardinal
walkable floor or the usual survivor rally if the selected pad is gone or blocked.

Check for a wipe before the final charge tick and resolve extraction before dawn respawns.
Activation starts a separate schedule based on defended time. After a successful solo run with a
light final fight, `waves.extraction` schedules six waves 20 seconds apart during the same two
minutes. Repeat each size twice, including a runner in each middle wave and splitting each final
wave across two groups. Leave the night schedule independent. Flood cardinally from the anchored
beacon every `waves.surveyInterval`, ignoring creatures and respecting hard collisions. Use the same cells
for the green overlay and the eligibility check. Recheck the winning tile before ending the round.
Only connected survivors on that floor advance the charge. While advancing, discard ordinary
night arrivals. Withdrawal pauses extraction and leaves future night groups on their usual clock.
Dawn resets only the night attackers. Keep extraction pursuit and progress through the transition.

Disconnected bodies count during the reconnect grace period. Prefer connected players as rally
points and follow targets.
Use the same eligibility check for late joins, even between a death and the next tick. Once the
team has started, send a joiner with no viable rally point to observation. Preserve the selected
Explorer outfit when late-join character randomization replaces the profile.
Dead explorers use the same locked ghosts as SpaceBlock with the full survivor list. Preserve the
usual lobby observer and admin paths. `LongMarchLoadoutUiSystem` adds Explorer to the Jobs tab via
`PopulateRoleLoadoutsEvent`. Its catalogue supplies the compass icon. Explorer has no priority
choice, so its Loadout button occupies the usual priority column. The server validates the selected
outfit each life.

`long_march_loadout.yml` combines the existing Explorer choices, visible Passenger options and the
uniform printer's wearable results that cost no durathread. Review the normal and emag recipe packs
when updating the list. Include the plain winter coat through Passenger. Reuse whole groups where
possible and inherit groups that need Explorer labels. Keep the tank harness ahead of outerwear and
the fallback breath tool after the mask, as in Passenger. A Vox needs the harness for suit storage.
The hidden `LongMarchRation` group follows the backpack and uses species restrictions to issue one edible snack.
Include new playable species in a compatible ration loadout. Scavenged food uses ordinary digestion.
Keep the starter gauze in `long_march_loadout.yml` next to the crowbar so new explorers, late
joiners and dawn replacements receive the same first aid.

`Content.Server/Storage/EntitySystems/EntityStorageSystem.cs` uses `GetEntryMixture` to take and
release gas at the storage entrance, including its offset. Pass both the grid and the map to
`GetTileMixture`. A simulated station tile takes priority. A grid using planetary air needs the
map fallback, otherwise closed lockers start with vacuum even on breathable floor. Pass the resolved
storage entity and its component together so both paths transform the same local offset. Keep the
airtight check on both operations so leaky storage still uses the surrounding atmosphere.

`Content.Shared/Nutrition/EntitySystems/IngestionSystem.API.cs` checks whether a consumer can ingest
an item before computing hydration. Delegate to the hydration overload here. The old call to
`TotalNutrition` reported zero for drinkable water and counted calories as hydration.

The live grid keeps all visited sections until round cleanup. Power, moving items and player edits
make the paused eviction checks unsuitable for a running map. Watch entity count on long detours.
Stream missing player sections before observer views so a distant ghost cannot stall the team.
Remove the streamer and extraction beacon when the rule ends or postround begins.

### Long March equipment and defenses

`long_march_machine_kit.yml` lists single-tile machines that can travel. A completed fold checks
access, occupants, jobs and generator state again. Inserting the machine into the named kit's
slot unanchors it and disconnects power. Declare the slot on the kit prototype for map saves.
Close interfaces, mute ambience and pause the machine until removal. Unfold on clear sturdy floor,
preserving orientation. Use shared defense clearance for both tile clicks and clicks on unhandled
clutter. Check the packed machine’s hard fixtures against live collision layers and masks. Keep
gates, occupants, doors and reserved tiles clear while allowing cables, puddles and casings.
If a live kit loses its component, eject the machine
while the container removal handler can still restore its pause and sound state.
Check board and inventory identity, network disconnection and reconnection when adding a machine.
`MarchEngineeringSupplies` rolls for insulated gloves in addition to the general spare parts table.

Low sections block movement and ordinary interaction while leaving visibility and bullets clear.
Gates change fixture hardness in place so damage persists. They have no door logic for a hunter to
open or pry. Check the tile again before raising one. Barricade salvage reads the construction
step, aborts on a hit and refunds less when damaged. Traps keep their ingredients and use step
triggers. A second snare cannot refresh the first snare's status effect. Keep the beacon clear
with the Unstackable tag and the shared defense placement check. Apply that check to traps too.
Repeated fold or reset inputs preserve the original action. Only the matching reset completion can
arm a snare, after rechecking the operator and access.

`Content.Shared/Weapons/Melee/SharedMeleeWeaponSystem.cs` raises `GetMeleeReachEvent` so a
weapon can request center-to-center reach for light and heavy attacks. Apply the result to the
lunge, the client’s click and arc selection in `Content.Client/Weapons/Melee/MeleeWeaponSystem.cs`
and the debug arc in `Content.Client/Weapons/Melee/MeleeArcOverlay.cs`. `ClientHeavyAttack` is
internal so integration tests can exercise predicted selection. Use the lag-compensated coordinates
from `Content.Server/Weapons/Melee/MeleeWeaponSystem.cs` to reject hits beyond the center limit,
including a ray that only clips the edge of a target. Both hosts include the exact endpoint. Check
the target center even if the click fell on the far edge of its sprite, and drop out-of-range heavy
hits before they can consume a target slot. Preserve ordinary range checks on other weapons.

`Resources/Prototypes/Entities/Objects/Weapons/Melee/spear.yml` opts the base spear into
`MarchSpear`. Only a wielded spear used by a Long March explorer has this reach. Only a light
thrust may filter one low section out of the obstruction ray. Keep normal heavy attack obstruction
checks on both hosts. Recheck windows, two adjacent sections and attacks outside this mode after
upstream melee changes.

`ExtraLatheRecipesRule` adds the portable sentry to security techfabs during Long March. The
stock turret mount loses its HTN controller on map initialization. Scan for hunters in the previewed
arc and use a real removable pistol magazine and ordinary projectiles so allies can intercept shots.
Match the world overlay by viewport eye. World passes can lack a viewport control.
Disarm on ejection or empty. Destruction drops the magazine and leaves passable scrap.

`LongMarchMachineKitSystem` deploys fresh and folded sentries using the same placement check as the
blue preview. A deployed `MarchSentryComponent` records its kit prototype for the return trip. A
successful fold disarms the mount and stores the actual paused entity with its damage and magazine.
The blue kit shares its 2×2 footprint and machine slot with the green kit. Redeployment uses the
preview direction while ordinary machines retain their previous orientation. Only kit deployments
opt in, leaving fixed base defenses in place.

### Long March hunters

The live rule requires `MarchEncounters`. `StartMarch` keeps the beacon, original destination
and encounter settings together on the building. A preview has none of them. At round start,
reject relentless hunters in the map pool and sight-based hunters in the wave schedule. Only
scheduled hunters have a pursuit lifetime managed by the rule. End pursuit when freeing a dead
hunter’s slot, since the dawn sweep no longer visits it if it revives.

When a live section finishes, anchor its beacon first, then roll the section once using its own
seed. The safe area uses section coordinates. Scale from zero to base odds by radial distance
from spawn up to `rampDistance`. Then use the reduction in remaining distance to the original
destination, clamping detours to base odds. Keep the ramp shorter than the trip. Skip furniture and
use `MarchHunterSystem.CanSpawnAt` to exclude occupants, anchored entities and loose obstacles.
Only incoming packs need visibility and approach checks. Live sections stay loaded, so a kill or
an empty roll is final. Local hunters live on the map independently of dawn and wave limits.

`long_march_hunters.yml` inherits xeno bodies and weapons. `MarchHunterSystem` removes inherited
HTN and takeover components during component initialization, before startup. Keep perception,
movement and obstacle decisions in `Content.Moshpit.Server/NPC/Hunting`. The component owns the
remembered position, route, pending search and door action. Only a new sighting updates a roaming
hunter’s destination. Both variants use the explorer marker, excluding ghosts and incapacitated
bodies. Resolve riders at grid-relative mover coordinates so a rolling chair leaves the rider exposed.
Check nearby interceptors between scans and choose the nearest reachable explorer when claws recover.
Keep the incumbent on ties. Both variants open visible occupied bags identified by `bodyBagTag` in
unobstructed claw range. Other closed storage conceals occupants from roamers. Relentless hunters
track the outermost container and strike its exterior until destruction releases the occupant.
Recheck containment before attacking because a locker may close between scans.

The night schedule counts survivors once at nightfall. At dispatch, center on the densest group
or on the beacon for extraction. `TryWaveEntry` runs a bounded reverse flood through loaded floor,
checks candidate routes with the configured drone's abilities and prefers covered hall entries.
Revalidate clearance and visibility per pack member. Skip excess attackers if the pack cannot fit
or the living cap is reached. End night pursuit at dawn by clearing tracking and search state,
leaving surviving bodies in the world. Keep preplaced encounters independent of both schedules.

`HuntSearch` alternates A* expansions from the hunter and the target within the same tick budget.
From inside a fortified room the search sees the unavoidable breach early, saving a scan of cheap
floor outside. Both directions share tile samples. Price work and crowding on the tile the hunter
enters and forbid diagonal entry into an obstacle even when tracing the edge backwards. Keep the
cheapest meeting until either queue rules out a cheaper route. Follow both chains to build the
usual reversed route. Rotate the first hunter served and never generate extra sections for a route.
Price destruction from the next destruction threshold, current damage, claw damage after material
resistance and attack rate. Recheck the next tile before moving. A replacement structure can still
block the way. Movement uses the regular input mover, doors use opening and pry actions, and all
attacks use the melee system. Recheck input timing, door permissions and light attack damage when
updating upstream. Other modes keep their existing NPC controllers.

`minimumBreachDamage` sets a floor after material resistance so even a runner can eventually
break a reinforced wall. Apply it in `DamageModifyEvent` only during a hunter’s melee call on
its targeted destructible obstacle. Exclude mobs and respect global damage modifiers. Use the
same floor for dispatch and A*. Leave indestructible obstacles impassable. Skip the constant
cost of breaking into the destination locker after checking that it can be destroyed. Replan
when a wall turns into a girder or a player replaces a section. Check the configured hunter’s hard
fixtures when testing routes from wave entry points. Cache failed destinations separately by tile
until their retry deadlines so two isolated explorers cannot starve a reachable third. Pause memory
and retry deadlines with the hunter. After a search or pry, compare the actual route goal to the last
known position using `repathRatio`.

`breachHelp` and `routeCrowding` are per-hunter weights. Count committed routes from active
hunters when planning, adding each new route immediately. Count a wide obstacle once per route.
For `h` other routes through a structure and `n` through a tile, multiply solo breach time by
`1 / (1 + breachHelp × h) + routeCrowding × n²`. Walking and door operation pay only the
crowding surcharge. Keep that cost separate from collision so diagonal steps remain available
on busy floor. A search spanning ticks may refresh once if other hunters changed the cost of
its path. No route count makes a viable path impassable. See the [defense calculations](docs/gamemodes/long-march-defenses.md#how-hunters-share-a-breach).

## Long March preview

`longmarch <seed>` uses the same paused planet and viewer tracking as `infinitebuilding`. The
[preview instructions](docs/structures.md#long-march-preview) cover travel, loot and cleanup.
`structurePreview.longMarch` selects a typed `longMarchPreview` prototype. The referenced layout
supplies the room deck, aisle floors, walls, windows, doors and worktop types. Long March owns its
room uses, lighting and survival bundles separately from wreck stock and `infinitebuilding`.

`InfiniteBuildingComponent` owns one `MarchPlan` per map. `MarchFields` and `MarchGrowth` implement
Room Lab's continuous diffusion with half-Cauchy proposals and regional themes. Preserve the order
of random draws and the numbering of original pieces when changing either implementation. Reserve
entire rectangles for collision checks but draw only the advancing band. Register rooms in the
spatial index as they are built. Query overlapping rectangles and sort their
projections by distance so fitting never needs a full scan of the building. `MarchTiles` stores
owners in 64 × 64 blocks to avoid rehashing millions of individual tiles as the front grows.
The million-tile span limit protects integer geometry against extreme samples. After the initial
section, check the growth budget every 128 faces so distant teleports can yield to other server work. Section boundaries only determine
what to spawn. Finish the surrounding bays before placing fixtures, and roll supplies over the whole
bay so a worktop on a section edge gets the same result from either side.

Use `contourSpan` for Room Lab's domain walls or `domainSize` and `jumpChance` for enclosed loops.
For contours, `MarchFields` samples a separate cubic B-spline field per channel and adds half a jump
on one side of zero and subtracts it on the other. The playtest allows unrestricted parallel branches
so that hall districts stay recognizable. `MarchGrowth` cuts crossings where
the long sides of unmerged halls overlap. Use world coordinates for the shared crossing position
and the original rectangle ends for clearance so a deferred edge gives the same answer.
`MarchPartitions` applies the junction door chance separately from department doors.
Keep `WindowChance` ninth in `MarchParameter`. Append new fields in the same order in
`biomes.js` to preserve the existing noise. Each proposal carries the sampled chance into
`MarchConnection`. Both window panes use the same draw and the average across adjacent floors.

[Mixed architecture](docs/structures.md#long-march-and-mixed-generators) uses the same
`long_march.yml` settings in matches, paused previews and Room Lab. Without `architecture.mix`,
custom layouts keep the earlier nine fields and clamp before adding jumps. With it, sample all
20 channels, combine drift and jumps before applying physical constraints, and draw a site's
style after its theme and jitter. Scale the five pattern weights by the preset's corridor chance.
This preserves deep department blocks. Keep the growth, theme and shortcut streams independent.
`MarchFields.Patterns.cs` proposes one piece at a time. Give preferred branches a head start
in the regular queue so changing the streaming budget cannot change which proposal fits first.

`MarchGrowth.Districts.cs` fits an odd rectangle for streets or walled districts. Its host reserves
space in the obstacle index and owns the outer aisle. `GenerateSection` supplies the inside walls
and room shapes. Restore room fronts opened for section joining, keeping one of the original
approaches. Reject an unrequested Partition fallback before dealing room cards. Keep the raster
until the growth front finishes drawing it. Treat imported room bounds as envelopes. Furniture,
APCs and light posts must check actual floor ownership. Skip hallway closets in the irregular
street host because its width cannot guarantee a bypass. Compare department rasters with the
[atlas sampler](Tools/_Moshpit/RoomLab/Atlas/sample.cjs), including the deferred edge near
(−107, −303) on seed 42. Flood the furnished floor to check entrances and fixture access.

`MarchFurniture` picks a room use for each bay. Four spatially blended preferences affect the
weights, so neighboring offices can share a purpose. The use sets its own density, floors,
arrangements, loose fixtures and fabrication. Blending entire fixture inventories erased the
shapes of departments and the separate density field could empty neighboring rooms. Keep that
experiment in Room Lab's `furniture.yml`. The game uses the [station-inspired groups](docs/gamemodes/long-march-generation.md#how-stations-make-repeated-rooms-recognizable)
in `long_march_furniture.yml` and the matching `furnishing.uses` in `long_march.yml`.

Try a large layout first. If none fits, an optional `centerpiece` gets one turn before banks,
ordinary groups and loose fixtures. This lets a chapel repeat pews while keeping one altar.
Reserve the aisles and door approaches. Test the connected floor and every fixture after each
placement, including earlier fixtures that could lose their last open side. Rotate the storage
component's `EnteringOffset` with the group so a morgue tray can extend. Leave posts clear of
neighboring fixtures. `MarchPlan` caches a bounded set of completed bays for neighboring lights
and wiring. Never cache spawned entities there.

Roll `finds` only for a successful regular worktop. The alternative replaces the department
bundle, and a jackpot adds a second bundle. Keep both coordinate streams separate from furniture
and detour rolls. Preserve repeated items in a bundle. The [route survey](Tools/_Moshpit/RoomLab/Routes/README.md)
uses the same tables with the Lab's individual placement model. Its counts exclude in-game
arrangements, power replacements, detour rewards and storage. Classify new items in the Lab's
`furniture.yml` so the offline comparison still builds.

[The standalone biome atlas](Tools/_Moshpit/RoomLab/Atlas/README.md) compares both modes by
sampling the same packaged Room Lab file. Export only player-visible structure to the measurement
pass. Keep both versions of each seed together in validation and reserve seed 42 for inspection.
Rebuild the survey after geometry changes. Check representative floor plans before assigning
names. Use original feature distances for scoring, since UMAP can distort density and separation.

Only Long March leaves the ambient light black. `MarchLights` divides each original rectangle into
lighting areas and considers neighboring sections when spacing corridor tubes. Use the same window
and furniture queries as the plan. Check both sides of the mounting edge. A solid backing wall can
still have a glass partition in front of it. Only a configured worktop can share the tube's floor
tile. Use the stock `LightPostSmall` on empty interior tiles without a suitable wall, keeping posts
away from entrances and the spawn tile. A solid post in a furnished room must leave its open sides
connected around the surrounding eight tiles. Track lights separately for rotation and eviction.
Blend four seeded samples of the blackout profile in world coordinates. Thin the chosen fittings
before testing for crowding, then compare each piece's shared circuit roll and each fitting's
individual roll with the local failure rates. This lets a long corridor cross several lighting
regions without a seam at a streaming boundary. Exempt the starting piece. Use fixtures that work
before map initialization. The custom variants live in `long_march_lighting.yml`.

`MarchPartitions` selects the door style from either neighboring department or the utility pool.
Roll the initial state independently of the style. `InfiniteBuildingSystem` removes access checks
on generated doors and uses the door system's partial-open and final-open steps together.
This updates collision, occlusion, airflow and sprites immediately because a paused animation would
never reach the passable phase. Cancel any pending auto-close.

`MarchStockSystem` samples the normal `EntityTableContainerFill` of a typed source prototype,
combines distinct choices with optional extras and inserts only a few real items. Use a loose-item
source for a nested kit. Finish the main draw before using spare space for `common` items so
mundane contents never reduce the odds of a useful find. A material `cache` preserves the stack's
original size. The `bonus` table supplies boards, machine parts and a separate roll for one rare
material. Keep that draw after the board selection to preserve the same seeded boards. Include
worktop bundles, clothing caches and existing catalogue finds when tuning the overall ratio of rare
to basic stacks. Draw each fixture’s `supplement` after its usual contents, including fixed
hall closets, to avoid displacing gear or changing the seeded map roll. `preserveStacks` keeps
the specified five-use medical supplies above the ordinary stack cap. Keep basic worktop finds
and the starter stack in sync through `long_march_medical.yml`. See [scavenging and power](docs/structures.md#scavenging-and-power).

Derive a sorted clothing pool from the printer's normal and emag recipe packs plus extra
wearables. Deduplicate by result, weight premium materials separately and discard this cache on
prototype reload. The `contents` table fills
hallway closets independently of room area. This lets safety equipment keep its normal size and
stack count. Use loose supplies for emergency kits that would need map initialization to fill.

`extraChanceMultiplier` increases each room extra's probability of appearing at least once, capped
at 100%. For handheld maps, count distinct candidates passing the size limit, including the map.
The ordinary probability is the expected number of successful draws capped by pool size, divided
by that size. To double a probability `p`, add a map on `p / (1 - p)` of misses. Include containers
with zero successful draws and use a separate random stream so other loot keeps its original rolls.
Maintenance closets use their own single weighted draw instead.

`MarchRoutes` compares the walk through a find with the walk between the farthest local
exits. It uses the original floor plan so rearranging furniture or loading a neighboring section
cannot change the reward. Boost the main draws and add a separate worktop roll where the route
forces a return trip. See `long_march_stock.yml` and the
[detour calculation](docs/gamemodes/long-march-generation.md#rewarding-a-side-room).
Remove department locks on these generated containers so an explorer without an ID can open them.
Track stock by original parent as well as entity, so unloading an untouched crate can delete its
contents recursively while removing one item preserves the section.

`MarchPower` substitutes intact consoles and industrial equipment on reserved fixture sites before
worktop selection. Draw surviving consoles without replacement per bay to break up rows of the
same computer. Each room use can reserve one remaining accessible site for a stock lathe or
techfab. Select candidates from the original furniture and remove each occupied site as equipment is
installed so a fabricator cannot replace a circuit terminal. The whole bay routes HV through the RTG,
substation and monitor, MV from the substation to the APC and LV from the APC to the monitor and
any lathe.

`MarchWiring` extends these circuits to individual APC receivers within `wiringRange` cardinal steps.
Use the closest APC, breaking ties by X then Y. Keep dedicated local terminals on their original feed.
Budget the largest of the nominal, idle and working draws against the generator's rated output. Add
HV-connected generators on spare accessible footprints after reserving portable and fabrication sites.
When space runs out, leave the shortfall to the power solver. The stock extension providers can also
pick up incidental loads near cables. Planned demand describes the original equipment before edits.

Finish the growth front far enough for the source, device and competing APC before caching a route.
Survey just the engineering bays when looking for sources. Collect receivers from the same fixtures
and doors used for materialization. Never use spawned entities to choose a route. A section emits
only the cable tiles inside its bounds, deduplicated by position and voltage across circuits.
Stream before `NodeGroupSystem` so the power solver never sees stale battery references
when a section disappears. Ignore automatic cable appearance and monitor network updates during
eviction. A paused portable's normal UI has no simulation ticks, so read its fuel on open.

`MarchLights` searches the furnished start room up to `spawnRange` steps for the nearest solid
wall and reserves its approach before placing lights. Otherwise it leaves one shared handheld on
clear floor beside the team. Cache that choice on the plan so display spacing across section edges
is independent of load order. `MarchLights` ranks other walls by seeded rolls. `MarchHallways` uses
the same wall scan for occasional storage along straight hall walls. Reserve display faces and
lighting first. Keep one lane clear in two-tile halls and two lanes in wider halls. Pick the closet
type independently of the rank that determines spacing. Each generated `MarchMapComponent` keeps
its original grid and a fixed survey center. Reserve the starting chart for tile zero. Sample other
centers uniformly by rejecting offsets outside the `maxOffset` disk. Seed a separate stream from
the building seed and original placement so carrying or regenerating a tablet cannot reroll its plan.

`MarchMapSystem` draws a chart on first use and caches it as UI state. `MarchSurvey` advances the
same growth front as section requests in small batches while the chart is open. Leave survey reach
out of ordinary section preparation. Include the furnishing bays that determine clear approaches for
`MarchPartitions` so the entire `radius` disk agrees with later section generation. Never load a remote
section to draw a map. Leave cells beyond the disk unknown. Removing the map component closes the UI
and drops the pending survey and cached chart. A preview reader can inspect a plan without joining an
expedition. Only a successful import marks it shared.

`Content.Client/Pinpointer/UI/StationMapWindow.xaml` and `StationMapWindow.xaml.cs` hide map content
while the Long March chart loads. `NavMapControl.cs` fits an optional `INavMapChart` below its toolbar and passes
the view bounds for the player arrow. Ordinary station maps retain search, beacon navigation, default
zoom and footer. `MarchMapBoundUserInterface` supplies the chart caption, center coordinates and a key
for departments on the plan. `MarchMapChart` batches horizontal runs of known floor under the wall
outlines. The department toggle replaces room colors with passage color. Keep unknown cells blank in
both views. Check swatches after engine updates because the flat primitive path converts colors twice.
Recenter on the survey. Show a cyan dot for the player or an arrow toward an offscreen player.

For this preview, compare the section's original floors and generated entities before eviction.
A changed tile, missing or modified fixture, occupied object or new anchored entity keeps the section
loaded until map deletion. This preserves construction and depleted supplies without running a live
simulation or requiring a save format. Recheck unloading when changing map initialization or fixture
behavior. The planner's memory grows with explored area, even after distant entities have unloaded.

## SpaceBlock layout

`Resources/Prototypes/_Moshpit/SpaceBlock/preset.yml` selects the first `layouts` entry whose inclusive
`maxPlayers` covers all connected players at setup, including people still in the lobby. The last entry
has no limit. Each entry supplies separation, hub health and a list of items with offsets
from each hub.

`spaceblock.fixed_bases` now defaults to `true` to keep both objectives where the arena put them.
`SpaceBlockArenaSystem` disables the two starting shuttles during setup. Set the CVar to `false` before
starting a round to allow mobile bases. Wrecks and newly built ships remain mobile in either case.

Edit the fixed platforms in `Resources/Maps/_Moshpit/spaceblock.yml`. Place ordinary walls and sentries
directly. For a team-specific fixture, place a prototype with `SpaceBlockTeamMarker` and add a `markers`
entry for it to each side of the preset. For a colored floor, paint the same accent tile on both grids
and supply the replacement under `tiles`. Before collecting spawns, `SpaceBlockArenaSystem` applies the
hub team's mappings once in grid coordinates. It preserves marker orientation and leaves ordinary mapped
entities and their links intact. A marker without a replacement fails setup with the marker and hub names.

`SpaceBlockSentrySystem` assigns every mapped sentry on a hub grid to that hub and its faction. The
ordinary NPC aims and fires. Keep the shot-time checks for intervening allies, the mount and hub power.
`Content.Server/NPC/NPCBlackboard.cs` exposes the range keys used by its defaults so acquisition and the
beam check use the same configured range and a key rename reaches both callers.

`placement` controls the center spread, alignment chance and maximum lateral offset.
`SpaceBlockArenaSystem.RollHubPlacement` keeps the original random bearing in 15% of rounds. In the other 85%, pick one of four cardinal directions and mirror whole-tile offsets
around the armory's center tile. Each hub sits at most two tiles off the bridge line so crews can build
straight across both gaps. Sample only lateral offsets with a whole-tile solution for the full distance.
Reject an impossible aligned range before choosing between random and aligned placement.

`SpaceBlockWrecks.midpoint` selects the shared armory, the only guaranteed wreck. The old paired
starter wrecks reserved most of the space near the hubs, especially in duels. Both bases now draw
from the same random field as the rest of the arena. `field` sets geometry, load and unload radii,
hull distribution and encounters by size. `loot` supplies bonus rolls and workshop pools.

`SpaceBlockWreckField.SitesFor` packs a 40 m square with one large hull or up to four compact ones.
This roughly doubles the density of the original 33 m single-site sectors over the same usable area.
Correct the large-sector probability for the four compact slots so the configured share describes
wrecks. Try compact slots when a large hull would overlap the flagship or cross the arena rim. Inset each
candidate by half its width plus half of `gridClearance` so adjacent hulls can load in either order.
Roll the geometry from the round seed and sector coordinates before filtering by viewers, live grids
or visited slots. A large hull occupies the whole sector even after it leaves. Each compact slot has
its own history. Read hull dimensions from the [structure layouts](docs/structures.md).
Keep the one-grid-per-tick limit and allow the field to finish loading in travel tests.

`SpaceBlockArenaSystem` raises `SpaceBlockArenaReadyEvent` on the rule after positioning both bases.
The wreck field and boundary independently take the original midpoint and hub separation as center and radius.
`SpaceBlockWreckField.SitesFor` rejects sites with outlying corners. The approach circle covers the whole
deck even at zero extra range. At setup, check the midpoint fits in the arena and clears existing grids.
During play, test the actual grids at each site. Recheck live player positions before constructing a
queued wreck because a player can drift into the hull between surveys. Skip blocked sites until the
next survey so a bridge or base spanning several slots cannot stall construction elsewhere. The boundary
has its own check interval, warning distance and return settings.
`SpaceBlockBoundarySystem` checks physical grid centers and the roster ten times a second.
Correct overshoot and redirect outward motion so holding thrust cannot
escape. Only the warning flag goes to the attached player. Test long-distance sector unloading with
both radii enlarged. Geometry tests that only move ships can enlarge just the boundary.

## SpaceBlock hub and shop

`SpaceBlockMember` stores a personal SHOP marker deadline set at join. Each body receives that same
deadline and its home hub through the owner-only `SpaceBlockStatusComponent`. This gives late arrivals
a full 30 seconds without resetting on respawns or reconnects. `SpaceBlockHudSystem` reveals the hidden
`shopSign` layer on that client, then fades it over two seconds. Its 22 px offset and 0.15 s pulse
match the overhead KILL marker. Keep the RTG first for `ItemTint`.

`SpaceBlockHub` owns `points`, `capacity` and the product list. Optional `HubIncome` grants one point per
interval. `rosterGapCompensation` and `maxRosterBonus` adjust the smaller team's income and respawn rate
while preserving progress toward the next grant and pending respawns. Use `SpaceBlockHubSystem.SetPoints`
and `SetRate` to update open shop windows. `SetRate` rescales the remaining grant time and pausing the
hub pauses its timer. Initialize and rescale grants against the hub's paused clock so lobby preload time
is counted only once. Adding or removing income also updates open shops, including at capacity.
Validate each product on map initialization and again before charging. A positive cost must fit the hub
capacity and any stack count must fit the item.

The shared catalogue in `SpaceBlock/bases.yml` sells a filled advanced first aid kit for 40 points.
Keep its count unset so the normal item spawn supplies the contents. Steel sheets remain available
for construction. The medical techfab covers individual gauze and bruise packs.

`Resources/Prototypes/Entities/Objects/Materials/materials.yml` adds `HubPointValue` to `MaterialDiamond`
so its stack variants inherit the same 30 points per unit. To accept another item, give it this component
and set `points`. `SpaceBlockHubSystem.OnDeposit` handles `InteractUsingEvent` on the hub and checks the
active item, team, reach and match. It consumes only whole units that fit, counts a non-stackable item
once and rejects unlimited stacks. The optional `depositExample` only supplies a shop hint. Its value
comes from the advertised item.
`Telecrystal1` and `BaseUplinkRadio` use the stock currency and empty store.

`DeckCleanupRuleSystem` raises `DeckCleanupEvent` on direct children of the two marked grids every five
seconds. A deck keeps its first cleanup owner until that rule ends so a second rule cannot reset deadlines
or evaporate a spill twice. A spent cartridge owns its expiry, reset on parent or rule change. The puddle handler removes
only configured reagents at the rule's `evaporationPerSecond` rate. Use `evaporateWithDna` for blood
ingredients that also occur in ordinary spills.

## SpaceBlock wreck materials

The 61 × 49 midpoint armory targets 40 rooms, 14 workshops, 12 caches and 15 guards. All armories
draw combat gear from `MoshpitSpaceBlockArmoryExtras` without replacement. Six gun bundles and three
vests among 19 options put the midpoint near four guns with bonus rolls and two vests. Smaller hulls
use the same table with fewer draws. Keep the shared and profile supply lists large enough for 84
distinct draws after excluding selected items.

`WreckHull.extraCargo` adds material piles to the ordinary armory cargo only at the midpoint. Each
`WreckCargo.chance` defaults to one. Roll it from the loot seed before reserving deck space or excluding
items from workshop stock. The optional loose diamond pile can replenish if it spawns. A diamond in a
container stays finite.

Wreck `min` and `max` and shop `count` override stack size. Omission preserves the spawned prototype's
quantity. Explicit one means one unit, including on a full-stack prototype. Reject overrides on non-stacks,
unlimited resources and quantities above capacity. Roll loot bundles and guard presence before sizing a wreck.
Only guarded sites reserve guard positions. Singletons and items with hard fixtures that block crew use
wall alcoves. Keep loose bundle members together when they fit and distribute overflow across rooms.

`SpaceBlockWreckSystem.PlaceWreck` records the local tile, stack type and starting count of each
`renewableMaterials` drop on the wreck's `SpaceBlockWreckResourcesComponent`. Keep renewable stacks
out of optional bundles to avoid creating extra income. Keeping the record on the grid lets a captured ship resupply its crew and lets deleting or
unloading the wreck discard its timer. The original slot still follows the normal exploration rules.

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

`ProgramBuiltAirlocks` on the builder identifies `finishingNodes` by graph. `SpaceBlockAirlockSystem`
programs the installed reader once with the builder's assigned access on completion or RCD construction.
With `selfPowered` it sets the APC load to zero and disables the grid power requirement independently
of the reader or team assignment. The starting machines use `ApcPowerReceiver.needsPower: false` and
`FixedStarterMachine` removes the extension cable receiver to prevent inherited load from drawing grid power.
`Content.Shared/Access/Systems/AccessReaderSystem.cs` provides
`SetInitialAccesses` to replace previous permissions and record the finishing player's team as the original
access shown on examination. Otherwise a salvaged board could still show the enemy team. Later changes
still use ordinary access checks, wiring and dismantling. Keep the final assembly steps in the Airlock and
AirlockShuttle graphs distinct from security plating changes.

`SpaceBlockWreckSystem.PlaceWreck` directly spawns ordinary airlocks with their APC receivers intact.
It keeps `PryUnpoweredComponent` so salvagers can open an unpowered airlock by hand when they lack a
crowbar. Normal door activation uses the [shared pry timing](#door-prying). Power, bolts and welds
still prevent hand prying.
Rebuilding the door assigns team access through the normal construction events.

## SpaceBlock team radio

`SpaceBlockEquipmentSystem` installs a permanent team implant on each life. `SpaceBlock/radio.yml` gives the wearer
`TelecomExempt` so team and Common messages work without base power or a telecomms server. Access stays
with the body and cannot be looted. The implant supplies `PrimaryRadio.channel` for `:h`.
`PrimaryRadioSystem` prevents a second headset from swallowing or duplicating Common. `TeamRadioImplantsWorkWithoutTelecomms` checks
both channels, optional equipment and respawn.

## SpaceBlock movement in vacuum

`Resources/Maps/_Moshpit/spaceblock.yml` marks the arena map with `InherentGridGravity`.
`InherentGridGravitySystem` enables inherent gravity at grid startup, after `SharedGravitySystem` adds
`GravityComponent` and before a grid split transfers its occupants. This covers bases, wrecks, newly
built grids and detached pieces. Setting `Gravity` on the map itself would also affect open space and
prevent weightless jumps. `PlayerBuiltGridHasGravity` uses metal rods in open space to create a separate
grid and checks the builder's weight on both server and client. `SplitBridgeKeepsGravity` cuts a lattice
bridge under a player and checks both the fragment and the gap.

`ArenaSurvivalSystem` removes `TemperatureSpeedComponent` when `ColdSurvival` initializes. Players cool down
on exposed decks, and setting the cold injury threshold to zero alone still lets cold slow them by 30%.
Keep temperature simulation, heat damage and equipment modifiers active. Distance traveled in vacuum
causes no injury. Drifting critical players can be rescued just like those on deck.
`ColdDeckPreservesMovementSpeed` checks a chilled player with and without a duffel bag.

## Edge guard

Add `EdgeGuardComponent` to a moving body for a guard. Supply `toggleAction` to let the player turn it off.
The component owns the enabled state, safe distance and popup cooldown. A zero distance requires continuous support.
SpaceBlock sets `safeDistance` to 12 m, supplies `toggleAction` and remembers `EdgeGuardToggledEvent`
for the next life. Other modes can set their own range without adding SpaceBlock components.

`EdgeGuardSystem` runs after the mover on both simulation hosts. At an unsupported step it uses the
same `TileRay` traversal as the directional scanner to find the launch edge and check the projected path
for another occupied tile, including lattice on either grid. Measure from takeoff in map metres and use
relative motion in each grid's axes. This projects current velocities. Steering, acceleration or impacts
can change the landing. The server sends a private popup only when the guard actually clips movement,
at most once every five seconds. Recheck support every tick so building a bridge still works while the
popup is on cooldown.

## NPC laser aim

`Content.Server/NPC/Systems/NPCCombatSystem.Ranged.cs` raises `GetAmmoPrototypeEvent` on the gun
before leading a moving target. `SharedGunSystem.Battery.cs` and `SharedGunSystem.BasicEntity.cs` in
`Content.Shared/Weapons/Ranged/Systems` answer without consuming ammunition. Battery takes precedence.
This lets a provider describe its next shot without teaching the NPC about its components. Unknown
providers keep the projectile fallback. A `HitscanAmmoComponent` on the returned prototype skips lead.
The SpaceBlock sentry uses the stock energy turret AI with instant red beams. Predicting projectile travel aimed those beams past moving players and outside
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

Long March uses `UnlockLatheRecipesRule` so explorers can use the full catalogue of each machine they
find or build without setting up a research network. Check the active rule at recipe lookup so the
menu and the server's print checks agree, including for machines in newly streamed sections.
`ExtraLatheRecipesRuleSystem` refreshes open menus when a recipe rule starts or ends. Only extra packs
require a material filter refresh because the stock filter already includes locked recipes. Include
paused machines and recompute from all active rules so overlapping packs stay available. Adding or removing
a modifier on a live rule also requires a refresh. Exclude every stopping provider from the query,
including deferred removals still visible during the same tick. The FOV override follows the same rule.
See the [lathe UI notes](Content.Client/Lathe/UI/MOSHPIT.md) for selections after a category disappears.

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

`Content.Client/Audio/AmbientSoundSystem.cs` samples the preceding playback interval with
`AmbientPlaybackSampleEvent` before asking for volume through the pure `GetAmbientVolumeEvent`.
Sample the previous gain before applying slider changes and treat a gap in playback as silence. `Content.Moshpit.Client/Audio/AmbientFadeSystem.cs` uses it for the SpaceBlock hubs.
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
a predicted close. `Resources/Prototypes/Entities/Structures/Machines/lathe.yml` and
`Resources/Prototypes/Entities/Mobs/Player/mothershipcore.yml` opt their lathe interfaces into the same
`MachineUiSound` behavior as the SpaceBlock hub. `MachineUiSoundSystem` matches `key` on the confirmed
open event and sends one `MachineUiOpenedEvent` to the opener. The client calls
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
fade-in so mute takes effect immediately. `SpaceBlockSongPrototype.Volume` converts measured amplitude
decibels into Robust volume units before the client applies the slider. Recheck that conversion if
`SharedAudioSystem.VolumeToGain` changes.

`SpaceBlock/music.yml` supplies each recording's path, level and fade. `SpaceBlockMusicComponent` on
the rule supplies playlists, finale tracks, timing and distance-based probabilities. `SpaceBlockMusicSystem`
schedules playback from these settings.
Read the hub state and deadline after the rule resolves both losses. Synchronize attached listeners on a
song change and send the current selection on status creation or reattachment, including returning ghosts.
Sample opposing players only when choosing the next song. Keep distances, identities and the roll on the server. A single shared
random choice limits what listeners can infer about an approach. A threshold crossing must never
cause a track change. Each hub loss schedules a finale using the recording length and the new
absolute deadline. The second loss supersedes the first song even if it is already playing.

## Automatic construction

`Content.Shared/Construction/SharedConstructionSystem.cs` declares `construction.placement_range` and
checks it for both `Content.Client/Construction/ConstructionSystem.cs` and the server. The default is 20
tiles. Nonpositive values disable placement and the upper bound is the occlusion ray limit. The client
checks visibility separately because the examine API interprets zero as unlimited range. Actual work
still requires interaction range. The server limits each builder to
`quickbuild.queue_limit` jobs including the active one (64 by default). `quickbuild.placement_wait_seconds`
and `quickbuild.choice_timeout_seconds` default to 6 and 60. `BuildChoicePage` owns paging and its icons.

All modes share the G catalogue, Quickbuild and the recent builds wheel. See the [menu notes](Content.Client/Construction/UI/MOSHPIT.md)
for the controls. `Content.Client/Construction/ConstructionSystem.cs` forwards both key states, sends a request
for each new placement or craft when Quickbuild is enabled and withdraws pending ghosts when erased. The
messages in `Content.Shared/Construction/QuickBuildEvents.cs` carry the recipe and placement to the server
and identify the builder's accepted recipes for local history. Load the wheel from client user data after
warming the recipe cache in `ConstructionSystem.Initialize` so missing recipes can be skipped on join.
The [manual construction path](Content.Server/Construction/MOSHPIT.md) shares placement checks with Quickbuild and sends recipe
acknowledgements to the builder alone. Validate again at completion so another player building on the
tile during the delay cannot leave overlapping structures. Invalidate recipe metadata and guides when
either the recipe or its construction graph reloads. See the [recipe cache notes](Content.Client/Construction/MOSHPIT.md).
Quickbuild records a structure when the first physical stage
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
and component parts after a partial fill. `ConstructionSystem.Graph.cs` raises `GetNextConstructionEdgeEvent`
on the target during preview. `MachineFrameSystem` supplies the board removal loop that shortest paths skip.
The graph still rejects a different edge once work has started. Repeat the query when committing after a delay.
`GetBuildPrerequisiteEvent` asks the target for one tool action or part insertion.
`AutoBuildPrerequisiteSystem` handles anchor and wire panel conditions and starts their actions on
`StartBuildPrerequisiteEvent`. The queue retains the tool loan and cancellation handle and rechecks
the original condition before replanning. `AutoBuildMachineSystem` selects the next missing part and
handles `InsertBuildPartEvent` on the frame. It rechecks the installed board before merging any stacks.
`GetBuildPartChoiceEvent` lets each candidate specify a grouping key and request explicit confirmation.
`SharedToolSystem.Welder.cs` accounts for ignition fuel before borrowing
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

`Content.Shared/Weapons/Ranged/Components/AmmoComponent.cs` replicates the cartridge's resolved projectile.
`CartridgeProjectilesRuleSystem` resolves each original projectile once per rule change. Higher `priority`
wins, with lower rule network ID breaking ties. The public `CartridgeProjectilePredictionComponent` shares
only that mapping, including with late joiners. Counted ammunition becomes a cartridge when drawn, so both
hosts apply the mapping at that point. A physical cartridge keeps its resolved projectile through later rule
changes. The arena grenade prototypes use fixed damage values. Upstream balance changes do not rescale them.

`Content.Moshpit.Server.csproj` builds `BulletSweepSystem` against `SweptCollision<T>` by default.
Pass `-p:MoshpitStockServer=true` explicitly to stock comparison builds and tests. Only that profile
excludes the adapter and skips its integration test, so losing the Monolith API breaks the normal build.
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
