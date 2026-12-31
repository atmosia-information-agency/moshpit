using System;
using Content.Moshpit.Shared.LongMarch;
using Content.Server.Construction;
using Content.Server.Popups;
using Content.Server.Stack;
using Content.Shared.ActionBlocker;
using Content.Shared.Construction.Steps;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Tools.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Physics.Systems;

namespace Content.Moshpit.Server.LongMarch;

public sealed partial class MarchBarricadeSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedToolSystem _tools = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private ConstructionSystem _construction = default!;
    [Dependency] private StackSystem _stacks = default!;
    [Dependency] private MarchDefensePlacementSystem _placement = default!;
    [Dependency] private FixtureSystem _fixtures = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private PopupSystem _popup = default!;

    [SubscribeLocalEvent]
    private void OnInit(Entity<MarchBarricadeComponent> piece, ref MapInitEvent args)
    {
        if (piece.Comp.GateFixture is { } id)
        {
            var fixture = _fixtures.GetFixtureOrNull(piece, id) ??
                          throw new InvalidOperationException($"{ToPrettyString(piece)} is missing gate fixture {id}.");
            // Restored fixtures carry the state; appearance data is not saved with the map.
            _appearance.SetData(piece, MarchGateVisuals.Lowered, !fixture.Hard);
        }
        if (piece.Comp.SalvageTime <= TimeSpan.Zero)
            throw new InvalidOperationException($"{ToPrettyString(piece)} needs a positive salvage delay.");
        Material(piece);
    }

    // A single graph step pays for the whole section. Never maintain a second price list for refunds.
    private MaterialConstructionGraphStep Material(EntityUid piece)
    {
        if (_construction.GetCurrentGraph(piece) is { Start: { } start } graph &&
            _construction.GetCurrentNode(piece) is { } node &&
            graph.Edge(start, node.Name)?.Steps is [MaterialConstructionGraphStep material])
            return material;

        throw new InvalidOperationException($"{ToPrettyString(piece)} must be built in a single material step.");
    }

    private bool CanUse(EntityUid piece, EntityUid user) =>
        TryComp<LongMarchStatusComponent>(user, out var status) && !status.Waiting &&
        !TerminatingOrDeleted(piece) && !EntityManager.IsQueuedForDeletion(piece) && Transform(piece).Anchored &&
        _blocker.CanInteract(user, piece) && _interaction.InRangeAndAccessible(user, piece);

    [SubscribeLocalEvent]
    private void OnActivate(Entity<MarchBarricadeComponent> piece, ref ActivateInWorldEvent args)
    {
        if (args.Handled || !args.Complex || piece.Comp.GateFixture is not { } id || !CanUse(piece, args.User) ||
            _fixtures.GetFixtureOrNull(piece, id) is not { } fixture)
            return;

        args.Handled = true;
        var lower = fixture.Hard;
        if (!lower && !_placement.IsClear(Transform(piece).Coordinates, piece))
        {
            _popup.PopupEntity(Loc.GetString("long-march-barricade-clear"), piece, args.User);
            return;
        }

        _physics.SetHard(piece, fixture, !lower);
        _appearance.SetData(piece, MarchGateVisuals.Lowered, lower);
    }

    [SubscribeLocalEvent]
    private void OnSalvage(Entity<MarchBarricadeComponent> piece, ref InteractUsingEvent args)
    {
        if (args.Handled || _hands.GetActiveItem(args.User) != args.Used || !CanUse(piece, args.User) ||
            !_tools.HasQuality(args.Used, piece.Comp.SalvageTool))
            return;

        args.Handled = true;
        if (_doAfter.IsRunning(piece.Comp.Salvage))
            return;

        _tools.UseTool(args.Used, args.User, piece, piece.Comp.SalvageTime, [piece.Comp.SalvageTool],
            new MarchSalvageDoAfterEvent(), out piece.Comp.Salvage);
    }

    [SubscribeLocalEvent]
    private void OnHit(Entity<MarchBarricadeComponent> piece, ref DamageDealtEvent args)
    {
        if (args.AnyPositive && _doAfter.IsRunning(piece.Comp.Salvage))
            _doAfter.Cancel(piece.Comp.Salvage);
    }

    [SubscribeLocalEvent]
    private void OnFinished(Entity<MarchBarricadeComponent> piece, ref MarchSalvageDoAfterEvent args)
    {
        if (args.Handled || args.DoAfter.Id != piece.Comp.Salvage)
            return;

        piece.Comp.Salvage = null;
        if (args.Cancelled || !CanUse(piece, args.User) || args.Used is not { } tool ||
            _hands.GetActiveItem(args.User) != tool || !_tools.HasQuality(tool, piece.Comp.SalvageTool))
            return;

        args.Handled = true;
        var material = Material(piece);
        var amount = Refund(piece, material);
        QueueDel(piece);
        if (amount > 0)
            _stacks.SpawnAtPosition(amount, material.MaterialPrototypeId, Transform(piece).Coordinates);
    }

    private int Refund(EntityUid piece, MaterialConstructionGraphStep material) =>
        material.Amount - (_damage.GetPositiveDamage((piece, Comp<DamageableComponent>(piece))).Empty ? 0 : 1);

    [SubscribeLocalEvent]
    private void OnExamine(Entity<MarchBarricadeComponent> piece, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        var material = Material(piece);
        var count = Refund(piece, material);
        var name = Loc.GetString(ProtoMan.Index(material.MaterialPrototypeId).Name, ("amount", count));
        var tool = Loc.GetString(ProtoMan.Index(piece.Comp.SalvageTool).ToolName);
        args.PushText(Loc.GetString("long-march-barricade-salvage", ("tool", tool), ("count", count), ("material", name)));
    }
}
