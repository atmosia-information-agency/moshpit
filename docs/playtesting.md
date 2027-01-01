# Hosting a private SpaceBlock playtest

Use `bin/Content.Server/server_config.toml` and run the server executable beside it. Players only need a
signed-in SS14 launcher. For a fresh checkout, install Git and the .NET 10 SDK, then build both sides from
the repository root. Skip this step if both builds are current.

```sh
git submodule update --init --recursive
dotnet build Content.Moshpit.Client -c Release
dotnet build Content.Moshpit.Server -c Release
```

Edit the supplied `bin/Content.Server/server_config.toml`. Under `[config]`, set `presets = "Moshpit"` to
load the [gameplay defaults](../Resources/ConfigPresets/Moshpit.toml). Add missing sections and edit existing
keys in place. Explicit settings in this file take priority over the preset.

| Section | Settings for a private playtest |
| --- | --- |
| `[game]` | `hostname = "Moshpit"` and `lobbyduration = 90` to give players time to connect |
| `[auth]` | `mode = 1` and `allowlocal = false` to require SS14 accounts |
| `[console]` | `loginlocal = false` to disable automatic localhost admin |
| `[whitelist]` | `enabled = true` to admit invited accounts |
| `[build]` | `fork_id = "moshpit"` for the launcher cache |

The first player starts the lobby countdown. Each populated lobby opens a SpaceBlock or Long March
vote for up to 60 seconds (`vote.timerpreset`), leaving at least five seconds for setup. With the
90-second lobby above, players have 30 seconds after voting to ready up. Pausing the lobby leaves
the vote timer running. To host only the selected mode, set `lobby_preset_pool = ""` under `[vote]`.

Leave `status.enabled` on and `hub.advertise` off. Start the server from the checkout with

```sh
cd bin/Content.Server
./Content.Moshpit.Server
```

On Windows, run `Content.Moshpit.Server.exe`. The default port is **1212 for TCP and UDP**. To change both
ports, set `port` under `[net]` and leave `status.bind` unset. Anyone who can reach the TCP port can read
status and download Content. The whitelist controls who can join the game. Back up your config and the
`data` directory containing the SQLite database before cleaning build output.

## Tune the next round

The server reads these overrides when the mode starts. Set them in the lobby or during the previous
round. The current match keeps its settings. Each value below defaults to `-1`, which uses the
selected rule’s YAML value. For example, enter `cvar longmarch.day_seconds 300` for five-minute days
and `cvar longmarch.day_seconds -1` to return to the preset. The console shows the override, so
`-1` is normal even when the game clock shows ten minutes.

For persistent changes, merge the relevant sections into `server_config.toml`. This example gives
Long March a short route and faster clock, shortens SpaceBlock respawns and extends Button Race.

```toml
[longmarch]
day_seconds = 300
night_seconds = 90
charge_seconds = 60
extraction_distance = 250
ramp_distance = 50

[spaceblock]
respawn_delay_seconds = 6
max_roster_bonus = 0.25

[buttonrace]
time_limit_seconds = 90
```

Use whole numbers for seconds, tiles and sections. Write factors with a decimal point in TOML.
The server logs invalid values and keeps the preset for the affected setting. The tables show the
current presets, which can vary with the selected rule.

### Long March

| `[longmarch]` key | Preset | Effect |
| --- | ---: | --- |
| `day_seconds` | 600 | Daylight per cycle. Skip warnings that would fall at or before dawn. |
| `night_seconds` | 180 | Night length. Attack times and spacing scale with the night. |
| `charge_seconds` | 120 | Time spent defending the beacon. Extraction attacks scale with this clock. |
| `extraction_distance` | 1500 | Initial distance to the beacon in tiles. Must exceed the charge radius and `ramp_distance`. Maximum 4,194,304 tiles. |
| `reconnect_grace_seconds` | 30 | How long a disconnected explorer can keep the team alive. Zero removes the grace period. |
| `safe_sections` | 1 | Radius in sections of the square around spawn without local hunters. Zero protects the starting section. |
| `ramp_distance` | 300 | Tiles from spawn to reach base encounter odds. Zero starts at base odds outside the safe area. |
| `encounter_multiplier_at_extraction` | 3.0 | Local encounter odds at the beacon relative to base odds. Must be at least 1 and keep the combined probability at or below 100%. |

Day, night and charge durations must be positive. Warnings keep their preset lead times. With the
example above, the main attack starts 30 seconds into the night and the closing attack starts at
60 seconds. Local encounters are separate from scheduled attacks. Set both distances together for
short routes. If the ramp reaches or passes the beacon, both distances revert to the preset.

### SpaceBlock and Button Race

| `[spaceblock]` key | Preset | Effect |
| --- | ---: | --- |
| `respawn_delay_seconds` | 12 | Base wait before returning while the hub stands. Zero allows immediate respawns. |
| `reconnect_grace_seconds` | 30 | How long disconnected survivors count after hub loss. Zero removes the grace period. |
| `last_stand_seconds` | 120 | Time to counterattack after one hub falls. Must be positive. |
| `sudden_death_seconds` | 300 | New countdown when both hubs are gone. Must be positive. |
| `roster_gap_compensation` | 0.5 | Multiply the player gap divided by the smaller team’s size by this factor. |
| `max_roster_bonus` | 0.5 | Cap the resulting bonus. A value of `0.5` allows up to 50% faster income and respawns. |

Both factors must be nonnegative. Setting either to zero disables the bonus. With the preset
values, a team of two against three receives a 25% bonus, reducing a 12-second wait to 9.6 seconds.

Button Race uses `[buttonrace]` `time_limit_seconds` for the race deadline. The preset is 60 seconds.
Use a positive value.

## Bring the group in

1. In the **server console**, run `whitelistadd AccountName` once per SS14 account, including your own.
   Use account names, even when character names differ. Check the confirmation for each. To revoke access,
   use `whitelistremove AccountName` and `kicknonwhitelisted` to disconnect any players now excluded.
2. Give the group the public address, for example `ss14://play.example.org:1212/`. Use **Direct Connect**
   in the launcher. The first `/info` request builds the client manifest. The server supplies the matching
   client files automatically. Restart after changing resources. Rebuild both sides after code changes.
3. For [3v3 or 4v4](gamemodes/spaceblock.md#local-playtest), enter `delaystart` in the lobby to pause while
   people download. Enter it again to resume, or use `startround` once everyone is ready. Starting
   early cancels an open ballot and uses the selected mode. `restartround`
   ends a live round and returns everyone to the lobby. Use `shutdown` when finished.

## Proxy and public listing

A proxy can accept both protocols on the same public host and port. Forward UDP for gameplay and TCP for
HTTP status and downloads. An HTTP proxy must pass `/status`, `/info` with its query string, `/manifest.txt`
and `/download` including POST bodies and the `X-Robust-Download-*` headers. Use `ss14s://` if the proxy
terminates HTTPS. Leave `status.connectaddress` empty when the public UDP endpoint matches the public
status endpoint. The launcher infers it from the address the player used. For a separate game endpoint,
set `status.connectaddress` to its public `udp://host:port` in the server configuration.

Check the HTTP side from outside the hosting network, substituting your public URL and scheme.

```sh
curl -fsS http://play.example.org:1212/status
curl -fsS http://play.example.org:1212/info
```

Look for `SpaceBlock`, auth mode `Required`, `acz` set to `true` and fork ID `moshpit`. A remote player
joining the lobby checks UDP as well. If the manifest serves stale files, check for `Content.Client.zip`
beside the server executable. The engine prefers that archive over the development build.

Direct connections work without advertising. For a **public listing**, first review the
[hub rules](https://docs.spacestation14.com/en/community/space-wizards-hub-rules.html). Set `advertise = true` and
`server_url = "ss14://play.example.org:1212/"` under `[hub]` using your actual public URL, then restart.
An explicit `server_url` skips outbound IP detection behind CGNAT. The whitelist stays enabled.
The [hub](https://github.com/space-wizards/SS14.Web/blob/master/SS14.ServerHub/Controllers/ServerListController.cs)
checks `/status` and `/info?can_skip_build=1` at that URL and applies a separate limit to the sender's IP.
Check the server console for the hub response. `hub_advertise_now` retries on an advertising server.
