# Moshpit

Moshpit is a fork of [Space Station 14](https://github.com/space-wizards/space-station-14) for standalone,
round-based games. Each server runs one match at a time. Roleplay is neither expected nor enforced (NRP).

## Game modes

| Mode | Status | Objective |
| --- | --- | --- |
| [SpaceBlock](docs/gamemodes/spaceblock.md) | Default playtest | Follow the pinpointer, destroy the enemy hub and eliminate the survivors or hold your hub for two minutes. |
| [Button Race](docs/gamemodes/button-race.md) | Test mode | Race through Switchback and press the finish button before the 60-second timer expires. |
| [Long March](docs/gamemodes/long-march.md) | [Cooperative playtest](docs/gamemodes/long-march.md#local-playtest) | Pack machines, survive night attacks and defend the extraction beacon for two minutes to win together. |

When the lobby countdown starts, vote for **SpaceBlock** or **Long March** in the upper left.
You can join a vote already in progress. A tie is broken at random. If nobody votes, the server keeps
its selected mode, initially SpaceBlock. Button Race stays available separately for testing.

## Host a private playtest

For 3v3 or 4v4 with launcher users, follow the [hosting guide](docs/playtesting.md). The development server
serves matching client files directly. The guide covers account access, the whitelist and optional
public hub advertising.

## Run a local match

Install Git and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). From the root of a fresh
checkout, initialize the engine and start the Moshpit server.

```sh
git submodule update --init --recursive
dotnet run --project Content.Moshpit.Server -- --config-file "$PWD/Resources/ConfigPresets/Moshpit.toml" \
  --cvar net.bindto=127.0.0.1 --cvar status.enabled=false
```

Once the server is ready, open a second terminal in the same directory and connect the development client.

```sh
dotnet run --project Content.Moshpit.Client -- --connect --connect-address 127.0.0.1:1212
```

This quick start gives you 10 seconds to vote and 15 seconds total to ready up. For a full minute to
vote, append `--cvar game.lobbyduration=90` to the server command.

SpaceBlock assigns teams automatically. Try a second client with
`--username Player2` appended to the client command for an opponent. The command above accepts
connections from this machine only. Choose your character name in the editor. Digits, underscores
and mixed case are welcome.

See the [SpaceBlock playtest guide](docs/gamemodes/spaceblock.md#local-playtest) for equipment and objectives.
For cooperative exploration, use the [Long March server command](docs/gamemodes/long-march.md#local-playtest).
For a solo race, use the [Button Race server command](docs/gamemodes/button-race.md#local-configuration).

## Development

Moshpit tracks WizDen's SS14 Content and builds its own client, shared and server assemblies. The server uses
[Monolith's RobustToolbox](https://github.com/Monolith-Station/RobustToolbox). Packaged client Content runs on
the matching stock engine from WizDen. The development commands above build both sides against the local engine.

- Read the [Moshpit coding guidelines](docs/coding-guidelines.md) for design, implementation and testing.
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
