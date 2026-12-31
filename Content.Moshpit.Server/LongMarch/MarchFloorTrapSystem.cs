using System;
using System.IO;
using Content.Moshpit.Shared.LongMarch;
using Content.Shared.ActionBlocker;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.StatusEffectNew;
using Content.Shared.StepTrigger.Systems;
using Content.Shared.Verbs;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.Manager.Attributes;
using Robust.Shared.ViewVariables;

namespace Content.Moshpit.Server.LongMarch;

[RegisterComponent, Access(typeof(MarchFloorTrapSystem))]
public sealed partial class MarchFloorTrapComponent : Component, ISerializationHooks
{
    [DataField(required: true)] public SoundSpecifier Sound = default!;
    [DataField(required: true)] public string PartsContainer = default!;
    [DataField] public DamageSpecifier? Damage;
    [DataField] public EntProtoId<MovementModStatusEffectComponent>? Slowdown;
    [DataField] public TimeSpan SlowDuration;
    [DataField] public TimeSpan? ResetTime;

    /// <summary>A one-use strip that fired, as opposed to one disarmed by hand.</summary>
    [DataField, ViewVariables(VVAccess.ReadOnly)] public bool Spent;
    public DoAfterId? Reset;

    void ISerializationHooks.AfterDeserialization()
    {
        if (Slowdown != null && SlowDuration <= TimeSpan.Zero || ResetTime <= TimeSpan.Zero)
            throw new InvalidDataException("March floor trap slow and reset times must be positive when configured.");
    }
}

public sealed partial class MarchFloorTrapSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private MobStateSystem _mobs = default!;
    [Dependency] private ItemToggleSystem _toggle = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private StatusEffectsSystem _status = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedContainerSystem _containers = default!;

    [SubscribeLocalEvent]
    private void OnAttempt(Entity<MarchFloorTrapComponent> ent, ref StepTriggerAttemptEvent args)
    {
        args.Continue = Transform(ent).Anchored && _toggle.IsActivated(ent.Owner) && _mobs.IsAlive(args.Tripper);
    }

    [SubscribeLocalEvent]
    private void OnStep(Entity<MarchFloorTrapComponent> ent, ref StepTriggeredOnEvent args)
    {
        // StepTrigger checks each overlapping body in turn. Disarm before applying any effects.
        if (!_toggle.IsActivated(ent.Owner) || !_toggle.TryDeactivate(ent.Owner, predicted: false))
            return;

        ent.Comp.Spent = ent.Comp.ResetTime == null;
        _audio.PlayPvs(ent.Comp.Sound, ent.Owner);
        if (ent.Comp.Damage is { } damage)
            _damage.TryChangeDamage(args.Tripper, damage, origin: ent.Owner);

        // A second snare cannot multiply the penalty or extend the first release deadline.
        if (ent.Comp.Slowdown is { } slow && !_status.HasStatusEffect(args.Tripper, slow))
            _status.TrySetStatusEffectDuration(args.Tripper, slow, ent.Comp.SlowDuration);
    }

    private bool CanOperate(EntityUid trap, EntityUid user) =>
        !EntityManager.IsQueuedForDeletion(trap) && TryComp<LongMarchStatusComponent>(user, out var status) &&
        !status.Waiting && _mobs.IsAlive(user);

    [SubscribeLocalEvent]
    private void OnActivate(Entity<MarchFloorTrapComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || !args.Complex || !CanOperate(ent, args.User))
            return;

        args.Handled = true;
        if (_toggle.IsActivated(ent.Owner))
        {
            _toggle.TryDeactivate(ent.Owner, args.User, predicted: false);
            return;
        }

        if (ent.Comp.ResetTime is not { } delay || _doAfter.IsRunning(ent.Comp.Reset) || !Transform(ent).Anchored)
            return;

        var reset = new DoAfterArgs(EntityManager, args.User, delay, new ResetMarchTrapEvent(), ent.Owner, ent.Owner)
        {
            NeedHand = true,
            NeedFreeHand = true,
            BreakOnMove = true,
            BreakOnDamage = true,
        };
        _doAfter.TryStartDoAfter(reset, out ent.Comp.Reset);
    }

    [SubscribeLocalEvent]
    private void OnReset(Entity<MarchFloorTrapComponent> ent, ref ResetMarchTrapEvent args)
    {
        if (args.DoAfter.Id != ent.Comp.Reset)
            return;

        ent.Comp.Reset = null;
        if (args.Cancelled || args.Handled || !CanOperate(ent, args.User) || !Transform(ent).Anchored ||
            !_blocker.CanComplexInteract(args.User) || !_interaction.InRangeAndAccessible(args.User, ent.Owner))
            return;

        args.Handled = true;
        _toggle.TryActivate(ent.Owner, args.User, predicted: false);
    }

    [SubscribeLocalEvent]
    private void OnSalvageVerb(Entity<MarchFloorTrapComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !args.CanComplexInteract || !CanOperate(ent, args.User) ||
            _toggle.IsActivated(ent.Owner))
            return;

        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString(ent.Comp.Spent ? "march-trap-clear" : "march-trap-salvage"),
            Act = () => Salvage(ent),
        });
    }

    private void Salvage(Entity<MarchFloorTrapComponent> ent)
    {
        if (EntityManager.IsQueuedForDeletion(ent) || _toggle.IsActivated(ent.Owner))
            return;

        QueueDel(ent);
        if (!ent.Comp.Spent && _containers.TryGetContainer(ent.Owner, ent.Comp.PartsContainer, out var parts))
            _containers.EmptyContainer(parts);
    }

    [SubscribeLocalEvent]
    private void OnExamine(Entity<MarchFloorTrapComponent> ent, ref ExaminedEvent args)
    {
        if (_toggle.IsActivated(ent.Owner))
            args.PushMarkup(Loc.GetString("march-trap-armed"));
        else if (ent.Comp.ResetTime is { } delay)
            args.PushMarkup(Loc.GetString("march-trap-reset", ("seconds", delay.TotalSeconds)));
        else
            args.PushMarkup(Loc.GetString(ent.Comp.Spent ? "march-trap-spent" : "march-trap-disarmed"));
    }
}
