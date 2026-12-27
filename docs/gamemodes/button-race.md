# Button Race

Button Race exercises the [Moshpit](../../README.md) match lifecycle before [SpaceBlock](spaceblock.md).
Follow the [local launch instructions](../../README.md#run-a-local-match) with the server command below.

## Playing on Switchback

Ready up as a Passenger during the 15-second lobby. From the checkered start at the south end of the course,
follow the gaps in the walls and activate the lit button at the north end. The first valid press wins. If nobody
reaches the button in 60 seconds, the race ends without a winner. Results appear during the five-second restart
and remain available through the lobby. The next spawn closes the previous results window.

## Local configuration

Override the default preset and map pool together for this test.

```sh
dotnet run --project Content.Moshpit.Server -- --config-file "$PWD/Resources/ConfigPresets/Moshpit.toml" \
  --cvar net.bindto=127.0.0.1 --cvar status.enabled=false \
  --cvar game.defaultpreset=MoshpitButtonRace --cvar game.map_pool=MoshpitRacePool
```

The command binds to loopback and disables the status endpoint. The [Moshpit preset](../../Resources/ConfigPresets/Moshpit.toml)
disables preset voting and clears the development map override so Button Race can select Switchback.
It also disables dungeon and shuttle preloading. The packaged server would otherwise load thousands of unused
entities each round. The development client uses the local engine. To check player compatibility, load the packaged client Content with the matching stock engine from
WizDen.

The preset, map pool, rule and button are in `Resources/Prototypes/_Moshpit/button_race.yml`. The map lives in
`Resources/Maps/_Moshpit/` and the messages in `Resources/Locale/en-US/_Moshpit/`. `ButtonRaceRuleSystem` marks
runners at spawn, validates the round and deadline on interaction, and ends the match via `RoundEndSystem`.
The round clock and rule entity own the timing and result. The client uses the replicated runner marker to show
instructions and close the previous results on spawn.

## Verification

Run the focused checks from the repository root.

```sh
dotnet test Content.IntegrationTests --filter 'FullyQualifiedName~ButtonRaceTest|FullyQualifiedName~Utility.SandboxTest|FullyQualifiedName~PrototypesHaveKnownComponents|FullyQualifiedName~MoshpitButtonRace'
dotnet run --project Content.YAMLLinter -c Release
```

Release matches WizDen's YAML check. At the initial base, Debug reports the same `TimeOffsetSerializer`
assertion with both the original WizDen build and Moshpit. `TextScreenRow.NextScroll` starts at
`TimeSpan.MaxValue` in the upstream screen and timer prototypes. Recheck on the next upstream merge.
