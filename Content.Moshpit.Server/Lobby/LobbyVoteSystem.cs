using System;
using System.Linq;
using Content.Server.GameTicking;
using Content.Server.Voting.Managers;
using Content.Shared.CCVar;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;

namespace Content.Moshpit.Server.Lobby;

[CVarDefs]
public sealed class LobbyVoteCVars
{
    /// <summary>Lobby preset vote prototype. Empty disables the automatic ballot.</summary>
    public static readonly CVarDef<string> Pool = CVarDef.Create("vote.lobby_preset_pool", "", CVar.SERVERONLY);

    /// <summary>Minimum seconds left to load the arena and ready up after a short lobby vote.</summary>
    public static readonly CVarDef<int> Reserve = CVarDef.Create("vote.lobby_reserve", 5, CVar.SERVERONLY);
}

public sealed partial class LobbyVoteSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IVoteManager _votes = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<LobbyCountdownStartedEvent>(OnCountdownStarted);
    }

    private void OnCountdownStarted(ref LobbyCountdownStartedEvent args)
    {
        var id = _config.GetCVar(LobbyVoteCVars.Pool);
        if (id.Length == 0 || args.Vote != null || args.Preset == null)
            return;

        if (!ProtoMan.TryIndex<LobbyPresetVotePrototype>(id, out var pool))
        {
            Log.Error($"Unknown lobby preset vote pool '{id}'. Keeping the selected preset.");
            return;
        }

        // Leave explicit test modes outside the rotation alone.
        if (!pool.Presets.Contains(args.Preset.ID))
            return;

        var available = args.Duration.TotalSeconds - Math.Max(0, _config.GetCVar(LobbyVoteCVars.Reserve));
        var duration = Math.Min(available, _config.GetCVar(CCVars.VoteTimerPreset));
        if (duration > 0)
            args.Vote = _votes.CreateLobbyPresetVote(pool.Presets.Select(preset => ProtoMan.Index(preset)),
                TimeSpan.FromSeconds(duration));
    }
}
