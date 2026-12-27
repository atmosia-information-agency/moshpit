# Moshpit

Moshpit is a fork of [Space Station 14](https://github.com/space-wizards/space-station-14) for standalone,
round-based games. Each server runs one match at a time. Roleplay is neither expected nor enforced (NRP).

## Game modes

| Mode | Status | Objective |
| --- | --- | --- |
| [Button Race](docs/gamemodes/button-race.md) | Playable locally | Race through Switchback and press the finish button before the 60-second timer expires. |
| [SpaceBlock](docs/gamemodes/spaceblock.md) | In design | Build a base, salvage wrecks and find the enemy team. Destroy their hub to stop respawns, then eliminate the survivors or defend your hub for five minutes. |

## Run a local match

Install Git and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). From the root of a fresh
checkout, initialize the engine and start the Button Race server.

```sh
git submodule update --init --recursive
dotnet run --project Content.Moshpit.Server -- --config-file "$PWD/moshpit.toml"
```

Once the server is ready, open a second terminal in the same directory and connect the development client.

```sh
dotnet run --project Content.Moshpit.Client -- --connect --connect-address 127.0.0.1:1212
```

Ready up as a Passenger. From the checkered start, head north through the gaps in the walls and press the
lit button. You can try it solo. The [local configuration](moshpit.toml) accepts connections from this machine
only. See the [Button Race guide](docs/gamemodes/button-race.md) for round timing and verification.

## Development

Moshpit tracks WizDen's SS14 Content and builds its own client, shared and server assemblies. The server uses
[Monolith's RobustToolbox](https://github.com/Monolith-Station/RobustToolbox). Packaged client Content runs on
the matching stock engine from WizDen. The development commands above build both sides against the local engine.

- Read [Moshpit maintenance notes](MOSHPIT.md) for the project layout, engine pin and upgrade procedure.
- Follow the [upstream change policy](MOSHPIT.md#working-with-upstream) when modifying inherited files.
- See the [SS14 developer documentation](https://docs.spacestation14.com/) for the underlying game and engine.

## License and attribution

The Content code is licensed under the [MIT license](LICENSE.TXT). The [engine submodule](RobustToolbox)
contains its own license files.

Most assets use [CC BY-SA 3.0](https://creativecommons.org/licenses/by-sa/3.0/). Check each asset's metadata
for its license and authors, as in the [crowbar example](Resources/Textures/Objects/Tools/crowbar.rsi/meta.json).
Some assets use [CC BY-NC-SA 3.0](https://creativecommons.org/licenses/by-nc-sa/3.0/) or other noncommercial
licenses. Remove or replace those assets before commercial use unless you have separate permission.

See the SS14 attribution guidance for [Robust Generic](https://docs.spacestation14.com/en/specifications/robust-generic-attribution.html)
and [Robust Station images](https://docs.spacestation14.com/en/specifications/robust-station-image.html).
