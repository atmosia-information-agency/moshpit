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
