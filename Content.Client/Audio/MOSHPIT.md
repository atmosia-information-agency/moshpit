# Ambient playback

`AmbientSoundSystem` raises `AmbientPlaybackSampleEvent` before `GetAmbientVolumeEvent` so a listener
can track exposure without advancing time on a volume query. Sample the old gain on slider changes,
count the gap before startup as silence and close the last interval when a tracked loop stops.
`AmbientFadeSystem` requests periodic updates through `Refresh`; ordinary loops still skip those checks.
Keep the sample and query in that order when changing the playback or mute paths.
