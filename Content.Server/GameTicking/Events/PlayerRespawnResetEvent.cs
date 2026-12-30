using Robust.Shared.Network;

namespace Content.Server.GameTicking.Events;

/// <summary>Raised after a respawn wipes the old mind, before any lobby, spawn or observer routing.</summary>
[ByRefEvent]
public readonly record struct PlayerRespawnResetEvent(NetUserId UserId);
