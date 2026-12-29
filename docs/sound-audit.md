# Sound in Moshpit

This comparison uses WizDen `18dc4e6fcb9`, Moshpit `7a554dcee56` before the audio changes,
[Goob Station](https://github.com/Goob-Station/Goob-Station/tree/ba5f781d76b6ba4490ad1821f9770007e43bb4a5)
and [Monolith](https://github.com/Monolith-Station/Monolith/tree/b6d3a1ad4b9). The tests observe which
sounds reach a headless client, when they start and what volume they request. Speaker output and the
balance between simultaneous sounds still need a listening test.

## Frequent actions

| Action | What we found | Moshpit behavior |
| --- | --- | --- |
| Pick up and drop | WizDen added event handlers in `4138fedca28`. Its entity prototypes have zero pickup and drop declarations. Goob has 58 of each and Monolith has 52 of each, including inherited defaults. | Metal rods inherit the five generic `BaseItem` drop clips used by both forks. Paper, bags, metal sheets, steel tiles and boards have their own cues. Keep the existing tool and device sounds. |
| Tool use | Instant construction steps finished on the server before the builder could predict them. A computer build produced two screwdriver sounds on the server and zero on the builder's client. | Send instant sounds to the builder and nearby players. Timed finishes retain prediction. Both forks also signal welding at the start. Long welds here use a quieter start and the normal finish on success. |
| Bridge building | Dragging rods and tiles already played `genhit.ogg` once per placement on the client. Thrown items landing on lattice lost their impact sound. | Keep the placement sound. Check for an empty tile when handling a landing. |
| Fabrication | Only the outfitter, circuit imprinter and cutter supplied production sounds. The forks also use occasional idle sounds that can take 5–15 minutes to trigger. | Retain those three cues. The other five starter lathes play a short motor sound. Successful material insertion into a starter machine or silo also plays a cue. |
| Hub and scanner | Both forks' `StoreComponent.BuySuccessSound` points to the same `kaching.ogg` already shipped here. | Hub and lathe windows use the standard menu click on open. A successful order plays once for its buyer. The scanner pitch rises smoothly from 1× at 90 metres to 1.5× at zero distance. A miss remains at 0.7×. Only the operator hears the pulse. |

## Ambience and vacuum

There is no general vacuum mute in the tested playback paths. Timed tools and footsteps reached the
client on SpaceBlock platforms. In 108 simulated seconds at a base the client started two general
ambient clips and no continuous machinery loop. WizDen removed continuous pipe and low- and
medium-voltage cable ambience in `f9355c61518` in January 2024. The hub now supplies one positional
fan loop within eight tiles. Each listener hears it fade by 10 dB over 20 seconds, leaving a faint
background hum. It stops out of range. The volume recovers gradually over 30 seconds away or muted,
so a short trip out and back keeps the hub quiet. The ambience slider still applies.

WizDen normally waits 40–100 seconds after entering play and between tracks. Its space playlist
requires open space with no grid within three tiles and excludes ghosts. Players on platforms, wrecks
and bridges rarely meet these conditions. Goob uses the same seven space entries and a separate
three-track selection for stargazing.

SpaceBlock starts music four seconds into a round. A song continues across grid changes, deaths
and respawns. Late listeners join at the current position. Use **Ambient music volume** for all
round tracks and **Ambience volume** for the fan. Other modes keep their own ambient conditions
and default timers.

Lattice exposes its occupants to map atmosphere. That flag also affects spills and construction
conditions such as `TileNotBlocked`. In free drift, gravity checks suppress footsteps and thrown-item
landings. Movement can require a surface to push off, and some timed actions stop on movement. Fire
still requires oxygen. These mechanics and SpaceBlock's drift damage and edge protection are unchanged.

## Lobby and in-round music

WizDen `b22d38f9c0d` switched volume handling to addition. The lobby applied its −5 dB base twice,
so the default initial stream was −13.01 dB and resetting the slider gave −8.01 dB. Both now give
−8.01 dB. The same correction applies to the restart cue and footstep modifiers. The client also
retains a playlist received while muted. SpaceBlock's short lobby can still end a track soon after it starts.

Moshpit uses the upstream 15-entry `LobbyMusic` collection. Monolith shuffles 13 entries in
[`MonoLobbyMusic`](https://github.com/Monolith-Station/Monolith/blob/b6d3a1ad4b9/Resources/Prototypes/_Mono/SoundCollections/lobby.yml).
Its [in-round definitions](https://github.com/Monolith-Station/Monolith/blob/b6d3a1ad4b9/Resources/Prototypes/_Crescent/Music/ambient_music.yml)
include biome, travel, expedition and combat collections. The client switches music by location and
combat mode. The default combat timers are three seconds in and thirty seconds out, with a fallback
for players outside the named factions. Jukeboxes and radio are separate systems.

The Monolith lobby credits include noncommercial and custom terms, including fair-use claims.
`Resources/Audio/_Crescent/attributions.txt` marks Kevin MacLeod's work CC BY 4.0 and lists other
game soundtracks without equivalent permission. No music, fork code or fork prototypes were imported.

### SpaceBlock track selection

The server opens with either *Endless Space* or *Voyage Neverending*. Normal songs fade in over
ten seconds, with a 10–20 second gap between them. The pair alternates unless the server picks
one of Goob's three calmer stargazing tracks. A calmer track always leads back to the main pair.

Before either hub falls, the server checks proximity once when choosing a successor to a main track.
The chance of a calmer song is 10% if any two living, connected opponents are less than 120 tiles
apart and 35% otherwise. Clients receive the same song and start time. A choice can hint at player
activity, especially in a duel. Crossing the threshold sends no update, and reconnecting gives no
extra rolls.

| Hubs lost | Countdown | Final track | Starts after loss |
| --- | ---: | --- | ---: |
| One | 2:00 | Sound Station 14 | 16.64 s |
| Both | 5:00 | Blatantly Nuclear | 103.71 s |

Normal music can continue until the final track starts. The server skips starting another normal
song for a window shorter than 20 seconds. Losing the second hub cancels the first finale and
returns to normal music until the new cue. Each finale fades in over one second and ends at the
deadline or when the round ends early. *Running Out* is omitted because its voice refers to a nuke.

These are the existing stereo recordings. The volume adjustments target about −26 LUFS in normal
play and −23 LUFS during countdowns before the listener's slider. Levels use FFmpeg's integrated
EBU R128 measurements. Robust converts volume to gain with `10^(volume/10)` and OpenAL multiplies
the sample amplitude by that gain. Use half the dB adjustment below as the Robust volume so the
result is `10^(dB/20)`. The source files are unchanged.

| Track | Original loudness | Adjustment | Credit in this checkout |
| --- | ---: | ---: | --- |
| [Endless Space](../Resources/Audio/Lobby/attributions.yml) | −19.2 LUFS | −7 dB | SolusLunes, CC BY 3.0, converted from MP3 to Ogg |
| [Voyage Neverending](../Resources/Audio/Ambience/attributions.yml) | −14.6 LUFS | −11 dB | derflerp, CC0 1.0 |
| [Starlight](../Resources/Audio/Ambience/attributions.yml) | −17.2 LUFS | −9 dB | BeeStation, CC BY-SA 3.0 |
| [Drifting](../Resources/Audio/Ambience/attributions.yml) | −15.9 LUFS | −10 dB | BeeStation, CC BY-SA 3.0 |
| [Constellations](../Resources/Audio/Ambience/attributions.yml) | −14.3 LUFS | −12 dB | BeeStation, CC BY-SA 3.0 |
| [Sound Station 14](../Resources/Audio/StationEvents/attributions.yml) | −10.2 LUFS | −13 dB | Donchan, CC BY 3.0 |
| [Blatantly Nuclear](../Resources/Audio/StationEvents/attributions.yml) | −12.3 LUFS | −11 dB | mrjajkes, CC BY 3.0 |

The mono jukebox versions have separate records. The attribution records are project metadata.
Original permissions were not independently verified.

## Effect sources

The sixteen [handling clips](../Resources/Audio/_Moshpit/Handling/attributions.yml) are unmodified
mono Ogg files from [Paradise SS13](https://github.com/ss220-space/Paradise/tree/master220/sound/items/handling)
via [Goob's handling directory](https://github.com/Goob-Station/Goob-Station/tree/ba5f781d76b6ba4490ad1821f9770007e43bb4a5/Resources/Audio/_Goobstation/Items/handling).
Each is listed under [CC BY-SA 3.0](https://creativecommons.org/licenses/by-sa/3.0/) and matches
Monolith's file byte for byte. Preserve that license and credit when redistributing the recordings.

- The standard menu [click](../Resources/Audio/UserInterface/attributions.yml) is CC0 by el_boss,
  edited by mirrorcult. The scanner still uses `quickbeep.ogg`.
- Existing `drill_use.ogg`, `id_insert.ogg` and `quickbeep.ogg` have CC0 records. `server_fans.ogg`
  has a CC BY 3.0 record linking to [DeVern](https://freesound.org/people/DeVern/sounds/610761/).
  The existing store cue, landing clips and welding collection are referenced in place. Some legacy
  files lack individual credits, so this audit does not establish a separate license for those files.
- The existing `MetalThud` clips have [CC BY-SA 3.0 credits](../Resources/Audio/Effects/attributions.yml)
  from CM-SS13. Metal sheets and steel tiles use this collection.
- The forks' handling manifest covers 66 of 73 clips, including `paper_drop.ogg`. The unlisted gun,
  matchbox, paper throw, paper use and sabre effects were excluded, along with uncredited idle lathe,
  keyboard and hull sounds.
- Monolith's `_Mono/Effects/Computer` includes noncommercial and unlisted recordings. Its ship creak
  manifest combines several names in a single entry. Neither set was imported.
- Other candidates with specific records include Monolith's `_NF/Ambience` force field and monster
  flange effects under CC0, and `_FarHorizons/Ambience/Objects` turbine room and electrical hum under
  CC BY 3.0 and CC BY 4.0 respectively.
