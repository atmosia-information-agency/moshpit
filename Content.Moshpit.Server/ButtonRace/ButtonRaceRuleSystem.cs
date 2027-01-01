using Content.Moshpit.Server.GameRules;
using Content.Moshpit.Shared.ButtonRace;
using Content.Server.RoundEnd;
using Content.Shared.GameTicking;
using Content.Shared.GameTicking.Components;
using Content.Shared.GameTicking.Rules;
using Content.Shared.Interaction;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Moshpit.Server.ButtonRace;

[CVarDefs]
public sealed class ButtonRaceCVars
{
    public static readonly CVarDef<int> TimeLimit =
        CVarDef.Create("buttonrace.time_limit_seconds", -1, CVar.SERVERONLY);
}

public sealed partial class ButtonRaceRuleSystem : GameRuleSystem<ButtonRaceRuleComponent>
{
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private RoundEndSystem _roundEnd = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnSpawn);
        SubscribeLocalEvent<ButtonRaceGoalComponent, ActivateInWorldEvent>(OnPress);
    }

    protected override void Started(Entity<ButtonRaceRuleComponent, GameRuleComponent> rule, ref GameRuleStartedEvent args)
    {
        var settings = new RoundOverrides(_config, Log);
        rule.Comp1.TimeLimit = settings.Seconds(ButtonRaceCVars.TimeLimit, rule.Comp1.TimeLimit);
    }

    private void OnSpawn(PlayerSpawnCompleteEvent args)
    {
        // Round-start spawns precede the transition to InRound. The rule is already active then.
        var rules = QueryActiveRules();
        if (rules.MoveNext(out _, out _, out _, out _))
            EnsureComp<ButtonRaceRunnerComponent>(args.Mob);
    }

    private void OnPress(Entity<ButtonRaceGoalComponent> goal, ref ActivateInWorldEvent args)
    {
        if (args.Handled || GameTicker.RunLevel != GameRunLevel.InRound ||
            !HasComp<ButtonRaceRunnerComponent>(args.User) || !TryComp<ActorComponent>(args.User, out var actor))
            return;

        var rules = QueryActiveRules();
        if (!rules.MoveNext(out _, out var race, out _, out _) || GameTicker.GetRoundTime() >= race.TimeLimit)
            return;

        args.Handled = true;
        race.Winner = actor.PlayerSession.Name;
        _roundEnd.EndRound();
    }

    protected override void ActiveTick(EntityUid uid, ButtonRaceRuleComponent race, GameRuleComponent rule, float frameTime)
    {
        if (GameTicker.RunLevel != GameRunLevel.InRound || GameTicker.GetRoundTime() < race.TimeLimit)
            return;

        race.TimedOut = true;
        _roundEnd.EndRound();
    }

    protected override void AppendRoundEndText(Entity<ButtonRaceRuleComponent> race, ref RoundEndTextAppendEvent args)
    {
        if (race.Comp.Winner is { } winner)
            args.AddLine(Loc.GetString("moshpit-race-winner", ("winner", FormattedMessage.EscapeText(winner))));
        else if (race.Comp.TimedOut)
            args.AddLine(Loc.GetString("moshpit-race-timeout"));
    }
}
