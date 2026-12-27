using System;
using Content.Moshpit.Shared.SpaceBlock;
using Content.Server.Destructible;
using Content.Shared.ActionBlocker;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.GameTicking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Stacks;
using Content.Shared.UserInterface;
using Robust.Server.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;

namespace Content.Moshpit.Server.SpaceBlock;

public sealed partial class SpaceBlockRuleSystem
{
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private SharedStackSystem _stacks = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private ActionBlockerSystem _actions = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private DestructibleSystem _destructible = default!;
    [Dependency] private DamageableSystem _damage = default!;

    private void InitializeFabrication()
    {
        SubscribeLocalEvent<SpaceBlockHubComponent, ActivatableUIOpenAttemptEvent>(OnOpenAttempt);
        SubscribeLocalEvent<SpaceBlockHubComponent, BeforeActivatableUIOpenEvent>(OnBeforeOpen);
        SubscribeLocalEvent<SpaceBlockHubComponent, SpaceBlockOrder>(OnOrder);
        SubscribeLocalEvent<SpaceBlockHubComponent, DamageDealtEvent>(OnHubDamage, after: [typeof(DamageableSystem)]);
    }

    private void Supply(SpaceBlockBase home)
    {
        if (home.Lost || !TryComp<SpaceBlockHubComponent>(home.Hub, out var hub) || Timing.CurTime < hub.NextSheet)
            return;

        hub.NextSheet = Timing.CurTime + TimeSpan.FromSeconds(hub.SecondsPerSheet);
        if (hub.Steel >= hub.Capacity)
            return;

        hub.Steel++;
        if (_ui.IsUiOpen(home.Hub, SpaceBlockHubUiKey.Key))
            SendStock((home.Hub, hub));
    }

    private bool CanOrder(Entity<SpaceBlockHubComponent> hub, EntityUid user)
    {
        return GameTicker.RunLevel == GameRunLevel.InRound && !Gone(hub) &&
               TryComp<SpaceBlockPlayerComponent>(user, out var player) && !player.Watching &&
               player.Team == hub.Comp.Team && ActiveMatch() is { } match && match.Base(hub.Comp.Team).Hub == hub.Owner &&
               _actions.CanInteract(user, hub) && _interaction.InRangeUnobstructed(user, hub.Owner);
    }

    private void OnOpenAttempt(Entity<SpaceBlockHubComponent> hub, ref ActivatableUIOpenAttemptEvent args)
    {
        if (!CanOrder(hub, args.User))
            args.Cancel();
    }

    private void OnBeforeOpen(Entity<SpaceBlockHubComponent> hub, ref BeforeActivatableUIOpenEvent args) => SendStock(hub);

    private void SendStock(Entity<SpaceBlockHubComponent> hub)
    {
        var stock = hub.Comp;
        _ui.SetUiState(hub.Owner, SpaceBlockHubUiKey.Key,
            new SpaceBlockStock(stock.Steel, stock.Capacity, stock.SecondsPerSheet, stock.Products));
    }

    private void OnOrder(Entity<SpaceBlockHubComponent> hub, ref SpaceBlockOrder args)
    {
        var stock = hub.Comp;
        if ((uint) args.Index >= stock.Products.Length ||
            !_ui.IsUiOpen(hub.Owner, SpaceBlockHubUiKey.Key, args.Actor) || !CanOrder(hub, args.Actor))
            return;

        var product = stock.Products[args.Index];
        if (product.Cost > stock.Steel)
            return;

        stock.Steel -= product.Cost;
        var item = SpawnAtPosition(product.Item, Transform(args.Actor).Coordinates);
        if (product.Count > 1)
            _stacks.SetCount((item, null), product.Count);
        _hands.TryPickupAnyHand(args.Actor, item);
        SendStock(hub);
    }

    private void OnHubDamage(Entity<SpaceBlockHubComponent> hub, ref DamageDealtEvent args)
    {
        if (Gone(hub) || ActiveMatch() is not { } match || !_destructible.TryGetDestroyedAt(hub.Owner, out var maximum))
            return;

        var home = match.Base(hub.Comp.Team);
        var damage = _damage.GetPositiveDamage((hub.Owner, Comp<DamageableComponent>(hub.Owner))).GetTotal();
        var integrity = (int) Math.Ceiling(100 * (1 - damage.Float() / maximum.Value.Float()));
        if (home.Hub != hub.Owner || integrity == home.Integrity)
            return;

        home.Integrity = Math.Clamp(integrity, 0, 100);
        foreach (var member in match.Members.Values)
        {
            if (member.Team == hub.Comp.Team && member.Body is { } body && !Gone(body))
                UpdateStatus(match, body);
        }
    }
}
