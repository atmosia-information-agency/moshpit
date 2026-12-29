# Late joining

`ServerGameTicker.RoundFlow.cs` exposes `RefreshLateJoinAllowed()` so a game rule can request a new check
mid-round. It broadcasts the updated status to the lobby during play. The existing `RefreshLateJoinAllowedEvent`
combines the rules' restrictions. SpaceBlock requests a refresh when a hub falls, closing both teams while
allowing the normal mind reattachment path for returning players. Keep the team logic in the downstream rule.

`ServerGameTicker.Spawning.cs` checks `PlayerBeforeSpawnEvent.StayInLobby` when a rule handles a
spawn request. SpaceBlock sets it when team balance leaves only a team the player excluded. Skipping
`PlayerJoinGame` keeps the player in the lobby and lets them update their preferences and retry.
Other handled requests still join as usual.
