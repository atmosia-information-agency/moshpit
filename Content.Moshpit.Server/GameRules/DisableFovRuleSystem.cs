using Content.Shared.GameTicking.Components;
using Content.Shared.Ghost.Components;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Player;

namespace Content.Moshpit.Server.GameRules;

[CVarDefs]
public sealed class FovCVars
{
    /// <summary>Allow active DisableFov rules to turn off player FOV.</summary>
    public static readonly CVarDef<bool> DisableFov =
        CVarDef.Create("moshpit.disable_fov", true, CVar.SERVERONLY);
}

[RegisterComponent]
public sealed partial class DisableFovRuleComponent : Component;

/// <summary>Only eyes that had FOV before the override need it restored.</summary>
[RegisterComponent, UnsavedComponent]
public sealed partial class FovOverrideComponent : Component;

public sealed partial class DisableFovRuleSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private SharedEyeSystem _eyes = default!;

    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_config, FovCVars.DisableFov, _ => RefreshPlayers());
    }

    [SubscribeLocalEvent]
    private void OnStarted(Entity<DisableFovRuleComponent> rule, ref GameRuleStartedEvent args) => RefreshPlayers();

    [SubscribeLocalEvent]
    private void OnEnded(Entity<DisableFovRuleComponent> rule, ref GameRuleEndedEvent args) => RefreshPlayers();

    [SubscribeLocalEvent]
    private void OnRuleStartup(Entity<DisableFovRuleComponent> rule, ref ComponentStartup args)
    {
        if (HasComp<ActiveGameRuleComponent>(rule))
            RefreshPlayers();
    }

    [SubscribeLocalEvent]
    private void OnRuleShutdown(Entity<DisableFovRuleComponent> rule, ref ComponentShutdown args)
    {
        if (HasComp<ActiveGameRuleComponent>(rule))
            RefreshPlayers();
    }

    private bool Disabled()
    {
        if (!_config.GetCVar(FovCVars.DisableFov))
            return false;

        var rules = EntityQueryEnumerator<DisableFovRuleComponent, ActiveGameRuleComponent>();
        while (rules.MoveNext(out var rule, out _))
        {
            if (rule.LifeStage < ComponentLifeStage.Stopping)
                return true;
        }

        return false;
    }

    private void RefreshPlayers()
    {
        if (EntityManager.ShuttingDown)
            return;

        var disabled = Disabled();
        var players = AllEntityQuery<ActorComponent, EyeComponent>();
        while (players.MoveNext(out var uid, out _, out var eye))
        {
            if (disabled)
                DisableFov((uid, eye));
            else
                RemComp<FovOverrideComponent>(uid);
        }
    }

    [SubscribeLocalEvent]
    private void OnAttached(PlayerAttachedEvent args)
    {
        if (Disabled() && TryComp<EyeComponent>(args.Entity, out var eye))
            DisableFov((args.Entity, eye));
    }

    private void DisableFov(Entity<EyeComponent> eye)
    {
        if (!eye.Comp.DrawFov || HasComp<GhostComponent>(eye) || TerminatingOrDeleted(eye))
            return;

        EnsureComp<FovOverrideComponent>(eye);
        _eyes.SetDrawFov(eye, false, eye.Comp);
    }

    [SubscribeLocalEvent]
    private void OnDetached(Entity<FovOverrideComponent> player, ref PlayerDetachedEvent args) => RemComp(player, player.Comp);

    [SubscribeLocalEvent]
    private void OnOverrideShutdown(Entity<FovOverrideComponent> player, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(player) && TryComp<EyeComponent>(player, out var eye))
            _eyes.SetDrawFov(player, true, eye);
    }
}
