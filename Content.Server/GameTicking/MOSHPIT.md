# Late joining

`ServerGameTicker.RoundFlow.cs` exposes `RefreshLateJoinAllowed()` so a game rule can request a new check
mid-round. It combines `game.disallowlatejoins` with all `RefreshLateJoinAllowedEvent` vetoes and broadcasts
that result during play. `ServerGameTicker.CVars.cs` and round cleanup use the same refresh so changing the
operator setting cannot override a rule, and ending a rule cannot reopen an operator-closed lobby.
SpaceBlock requests a refresh when a hub falls, closing both teams while
allowing the normal mind reattachment path for returning players. Ending SpaceBlock during play requests
another check after the rule stops restricting entry. Keep the team logic in the downstream rule.

`ServerGameTicker.Spawning.cs` checks `PlayerBeforeSpawnEvent.StayInLobby` when a rule handles a
spawn request. SpaceBlock sets it when team balance leaves only a team the player excluded. Skipping
`PlayerJoinGame` keeps the player in the lobby and lets them update their preferences and retry.
Other handled requests still join as usual.

# Respawn

`ServerGameTicker.Spawning.cs` raises `PlayerRespawnResetEvent` after wiping the mind and before
choosing a lobby, a new body or an observer. `Commands/RespawnCommand.cs` uses the same reset for
an offline target. SpaceBlock removes the old roster entry and pending respawn at this point. With
no lobby and late joins closed, the ticker goes straight to observation without raising either
`PlayerJoinedLobbyEvent` or `PlayerBeforeSpawnEvent`. Keep this reset separate from ordinary mind
transfers and reconnects, which must preserve membership. SpaceBlock handles the existing `EraseEvent`
to remove membership without counting a disconnect twice. Admin erase attaches an online observer
before the event, so initialize that ghost as a spectator after removing the member.

# Round registration

`ServerGameTicker.Player.cs` uses one round ID check for connections, lobby entry and joining play.
A lobby can accept players before the first round exists, especially with a dummy ticker. Inserting a
`player_round` row with ID zero then violates the foreign key. `IncrementRoundNumber` includes waiting
players when it creates the round, so deferring registration until a round exists preserves the roster.
`AddPlayerToDb` also checks the session's `AuthType.HasStaticUserId()` before calling `AddRoundPlayers`.
Temporary guests have no player row to link. Round creation already selects only existing player rows.

# Lobby mode vote

`ServerGameTicker.Player.cs` and `ServerGameTicker.RoundFlow.cs` start the countdown through the same
method on the first connection to an empty lobby and on restarts with players present. Raise
`LobbyCountdownStartedEvent` there so a server can request one preset vote per countdown. The vote
manager owns the ballots. The ticker keeps the handle to coordinate loading before any game rule exists.

Start the timer before waiting for the first player's database lookup so lobby status already carries
a deadline. Reset the pause timestamp when starting a paused countdown. `LoadMaps` commits the preset
and its rules, so defer preloading and automatic start while the ballot is open. The vote manager runs
after the ticker and can still be tallying on the expiry tick. Shortening the timer with `delaystart`
respects that ballot. Using `startround`, restarting or selecting a preset
explicitly in `ServerGameTicker.GamePreset.cs` cancels a pending ballot so its result cannot override
the new selection. The stock vote manager marks a vote finished before applying its winner.
