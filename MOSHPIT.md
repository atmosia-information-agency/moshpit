# Moshpit

Moshpit is an NRP fork of Space Station 14 for simple, standalone game modes. Roleplay is neither expected nor
enforced. Each server runs one match at a time. SpaceBlock is the pilot mode. Its detailed rules are still open.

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

Use SS14's lobby, game presets, map pools, game rules, and round cleanup. Each mode owns its player setup,
objectives, win conditions, and results. Extract shared features when multiple modes need them. Keep match state
on the server and make its lifetime explicit, including disconnects, respawns, and round cleanup.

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

### SpaceBlock example

SpaceBlock players must be able to survive without breathing or ambient pressure. WizDen handles these through
`RespiratorComponent` and `BarotraumaComponent`. Evaluate omitting them from a dedicated player prototype or
removing them during player setup. Check initialization side effects and test both first spawn and respawn in
vacuum. Temperature damage, pressure-driven movement, and world atmosphere simulation are separate decisions.

## Engine selection

Moshpit pins `RobustToolbox` to Monolith commit `8679d43701862d379c4ea7fde4670f90a5a9d875` in the parent
repository. Its stock client version is `299.3.2`. The [publishing tools](Tools/MOSHPIT.md) read that version
from the engine's project metadata. `.gitmodules` sets the repository URL and names `main` for explicit
`--remote` updates. Ordinary submodule updates check out the recorded commit.

Use `git submodule update --init --recursive` on a fresh clone. Existing clones switching upstream URLs can run
`git submodule sync -- RobustToolbox` first. Keep the Moshpit pin when merging WizDen unless deliberately
upgrading the engine. For an upgrade, verify the client version and a real connection, then commit the updated
`RobustToolbox` pointer and this note together.

The initial WizDen Content base is `18dc4e6fcb98a0a516689f82f49cdce027152806`. Its stock engine for comparison is
`a97a4da1e194aa801ae52b93830e48af80f16306` (300.0.0). With a clean submodule, use
`git -C RobustToolbox switch --detach <commit>` to select an available revision. Build individual projects for
the comparison because `BuildChecker` can reset the engine during a solution build. Restore the Moshpit pin
with `git submodule update --init --recursive -- RobustToolbox`. A stock server needs its matching stock client.

## Run Button Race locally

Button Race checks the match lifecycle before SpaceBlock. Switchback is an enclosed course with a checkered start
at the south end. Ready up as a Passenger, follow the gaps in the walls and activate the lit button at the north
end. The first valid press wins. After 60 seconds without a winner, the round ends in a timeout. The lobby lasts
15 seconds and the results screen appears for the five-second restart and remains available through the lobby.

Use the .NET 10 SDK and initialize the engine as described above. From the repository root, run these commands
in separate terminals.

```sh
dotnet run --project Content.Moshpit.Server -- --config-file "$PWD/moshpit.toml"
dotnet run --project Content.Moshpit.Client -- --connect --connect-address 127.0.0.1:1212
```

`moshpit.toml` binds to loopback, disables the status endpoint and preset voting, and clears the development map
override so the preset can select Switchback. It also disables dungeon and shuttle preloading. The packaged
server would otherwise load thousands of unused entities each round. The development client uses the local
engine. To check player compatibility, load the packaged client Content with the matching stock engine from
WizDen.

The preset, map pool, rule and button are in `Resources/Prototypes/_Moshpit/button_race.yml`. The map lives in
`Resources/Maps/_Moshpit/` and the messages in `Resources/Locale/en-US/_Moshpit/`. `ButtonRaceRuleSystem` marks
runners at spawn, validates the round and deadline on interaction, and ends the match via `RoundEndSystem`.
The round clock and rule entity own the timing and result. The client uses the replicated runner marker to show
instructions and close the previous results on spawn.

Run the focused checks from the repository root.

```sh
dotnet test Content.IntegrationTests --filter 'FullyQualifiedName~ButtonRaceTest|FullyQualifiedName~Utility.SandboxTest|FullyQualifiedName~PrototypesHaveKnownComponents|FullyQualifiedName~MoshpitButtonRace'
dotnet run --project Content.YAMLLinter -c Release
```

Release matches WizDen's YAML check. At the initial base, Debug reports the same `TimeOffsetSerializer`
assertion with both the original WizDen build and Moshpit. `TextScreenRow.NextScroll` starts at
`TimeSpan.MaxValue` in the upstream screen and timer prototypes. Recheck on the next upstream merge.
