# Sound in Moshpit

This comparison uses WizDen `18dc4e6fcb9`, Moshpit `7a554dcee56` before the audio changes,
[Goob Station](https://github.com/Goob-Station/Goob-Station/tree/ba5f781d76b6ba4490ad1821f9770007e43bb4a5)
and [Monolith](https://github.com/Monolith-Station/Monolith/tree/b6d3a1ad4b9). The tests observe which
sounds reach a headless client, when they start and what volume they request. Speaker output and the
balance between simultaneous sounds still need a listening test.

## Frequent actions

| Action | What we found | Moshpit behavior |
| --- | --- | --- |
| Pick up and drop | WizDen added event handlers in `4138fedca28`. Its entity prototypes have zero pickup and drop declarations. Goob has 58 of each and Monolith has 52 of each, including inherited defaults. | Use the handlers on common tools, toolboxes, stock parts, signallers, network configurators and the directional scanner. Other items keep their original behavior. |
| Tool use | Instant construction steps finished on the server before the builder could predict them. A computer build produced two screwdriver sounds on the server and zero on the builder's client. | Send instant sounds to the builder and nearby players. Timed finishes retain prediction. Both forks also signal welding at the start. Long welds here use a quieter start and the normal finish on success. |
| Bridge building | Dragging rods and tiles already played `genhit.ogg` once per placement on the client. Thrown items landing on lattice lost their impact sound. | Keep the placement sound. Check for an empty tile when handling a landing. |
| Fabrication | Only the outfitter, circuit imprinter and cutter supplied production sounds. The forks also use occasional idle sounds that can take 5–15 minutes to trigger. | Retain those three cues. The other five starter lathes play a short motor sound. Successful material insertion into a starter machine or silo also plays a cue. |
| Hub and scanner | Both forks' `StoreComponent.BuySuccessSound` points to the same `kaching.ogg` already shipped here. | A successful order plays once for its buyer. Scanner hits and misses give the operator distinct pitches. |

## Ambience and vacuum

There is no general vacuum mute in the tested playback paths. Timed tools and footsteps reached the
client on SpaceBlock platforms. In 108 simulated seconds at a base the client started two general
ambient clips and no continuous machinery loop. WizDen removed continuous pipe and low- and
medium-voltage cable ambience in `f9355c61518` in January 2024. The hub now supplies one positional
fan loop within eight tiles. Each listener hears it fade by 10 dB over 20 seconds, leaving a faint
background hum. It stops out of range. The volume recovers gradually over 30 seconds away or muted,
so a short trip out and back keeps the hub quiet. The ambience slider still applies.

The global ambient player waits 40–100 seconds after entering play and between tracks. The separate
space playlist requires open space with no grid within three tiles and excludes ghosts. This explains
why standing on a platform can sound different from drifting away from it.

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

## Effect sources

The nine [handling clips](../Resources/Audio/_Moshpit/Handling/attributions.yml) are unmodified
mono Ogg files from [Paradise SS13](https://github.com/ss220-space/Paradise/tree/master220/sound/items/handling)
via [Goob's handling directory](https://github.com/Goob-Station/Goob-Station/tree/ba5f781d76b6ba4490ad1821f9770007e43bb4a5/Resources/Audio/_Goobstation/Items/handling).
Each is listed under [CC BY-SA 3.0](https://creativecommons.org/licenses/by-sa/3.0/) and matches
Monolith's file byte for byte. Preserve that license and credit when redistributing the recordings.

- Existing `drill_use.ogg`, `id_insert.ogg` and `quickbeep.ogg` have CC0 records. `server_fans.ogg`
  has a CC BY 3.0 record linking to [DeVern](https://freesound.org/people/DeVern/sounds/610761/).
  The existing store cue, landing clips and welding collection are referenced in place. Some legacy
  files lack individual credits, so this audit does not establish a separate license for those files.
- The forks' handling manifest covers 66 of 73 clips. The unlisted gun, matchbox, paper and sabre
  effects and uncredited idle lathe, keyboard and hull sounds were excluded.
- Monolith's `_Mono/Effects/Computer` includes noncommercial and unlisted recordings. Its ship creak
  manifest combines several names in a single entry. Neither set was imported.
- Other candidates with specific records include Monolith's `_NF/Ambience` force field and monster
  flange effects under CC0, and `_FarHorizons/Ambience/Objects` turbine room and electrical hum under
  CC BY 3.0 and CC BY 4.0 respectively.
