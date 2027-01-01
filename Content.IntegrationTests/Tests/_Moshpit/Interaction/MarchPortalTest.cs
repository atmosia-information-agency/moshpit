#nullable enable
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests.Interaction;
using Content.Moshpit.Server.LongMarch;
using Content.Moshpit.Shared.LongMarch;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.TextScreen;
using Content.Shared.Verbs;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using SpriteSystem = Robust.Client.GameObjects.SpriteSystem;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed class MarchPortalTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    [TestPrototypes]
    private const string Prototypes = """
        - type: entity
          id: TestMarchPortal
          parent: MarchPortal
          components:
          - type: MarchPortal
            deployTime: 0.4
            foldTime: 0.25
            duration: 2
            cooldown: 4
        - type: entity
          id: TestMarchPortalCargo
          parent: BaseStructureDynamic
        - type: entity
          id: TestMarchPortalXeno
          parent: MobXenoDrone
          components:
          - type: MarchHunter
            sight: 1
            scanInterval: 5
        """;

    private MarchPortalSystem Portals => Server.System<MarchPortalSystem>();

    private async Task<(EntityUid Source, EntityUid Destination)> DeployPair()
    {
        await AddAtmosphere();
        await Server.WaitPost(() => SEntMan.AddComponent<LongMarchStatusComponent>(SPlayer));
        var source = ToServer(await PlaceInHands("TestMarchPortal"));
        await Interact();
        Assert.That(Portals.IsDeployed(source, MapData.Grid.Owner));
        var center = Position(source);
        for (var i = 1; i <= 7; i++)
            await SetTile(Plating, SEntMan.GetNetCoordinates(center.Offset(Vector2.UnitX * i)), MapData.Grid);
        var destination = await SpawnEntity("TestMarchPortal", center.Offset(Vector2.UnitX * 6));
        await Server.WaitAssertion(() => Assert.That(Transform.AnchorEntity(destination)));
        await RunTicks(5);
        return (source, destination);
    }

    private Verb Fold(EntityUid source) => Server.System<SharedVerbSystem>().GetLocalVerbs(source, SPlayer, typeof(Verb))
        .Single(verb => verb.Text == Loc.GetString("long-march-fold-machine"));

    private async Task<string> Field(EntityUid source)
    {
        await RunTicks(5);
        var net = SEntMan.GetNetEntity(source);
        string? state = null;
        await Client.WaitAssertion(() =>
        {
            Assert.That(Client.System<SpriteSystem>().TryGetLayer(ToClient(net), "field", out var layer, false));
            Assert.That(layer!.Visible);
            state = layer.State.Name;
        });
        return state!;
    }

    [Test]
    public async Task RechecksPlacementAndKeepsCooldownThroughFolding()
    {
        var (source, destination) = await DeployPair();
        var first = SComp<MarchPortalComponent>(source);
        var second = SComp<MarchPortalComponent>(destination);
        await Interact(source, Position(source));
        Assert.That(HandSys.GetActiveItem(SPlayer), Is.Null);
        var ready = await Field(source);
        await Server.WaitAssertion(() =>
        {
            first.Label = "Workshop";
            Assert.That(Portals.TryLink(SPlayer, source, source), Is.False);
            Assert.That(Portals.TryLink(SPlayer, destination, source), Is.False);
            SComp<LongMarchStatusComponent>(SPlayer).Waiting = true;
            Assert.That(Portals.TryLink(SPlayer, source, destination), Is.False);
            SComp<LongMarchStatusComponent>(SPlayer).Waiting = false;
            Assert.That(Portals.TryLink(SPlayer, source, destination));
            Assert.That(Fold(source).Disabled);
            Assert.That(Portals.TryLink(SPlayer, source, destination), Is.False);
            Assert.That(first.ActiveUntil, Is.EqualTo(STiming.CurTime + TimeSpan.FromSeconds(2)));
            Assert.That(second.ActiveUntil, Is.EqualTo(first.ActiveUntil));
            Assert.That(first.ReadyAt, Is.EqualTo(first.ActiveUntil + TimeSpan.FromSeconds(4)));
            Assert.That(second.ReadyAt, Is.EqualTo(first.ReadyAt));
        });
        var originalDeadline = first.ReadyAt;
        var active = await Field(source);
        await RunTicks((int) Math.Ceiling(2 / TickPeriod));
        var cooling = await Field(source);
        Assert.That(new[] { ready, active, cooling }, Is.Unique);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Portals.TryLink(SPlayer, source, destination), Is.False);
            Server.System<SharedVerbSystem>().ExecuteVerb(Fold(source), SPlayer, source);
        });
        await AwaitDoAfters();
        Assert.That(HandSys.GetActiveItem(SPlayer), Is.EqualTo(source));
        Assert.That(Portals.IsDeployed(source, MapData.Grid.Owner), Is.False);
        await Interact(false);
        Assert.That(ActiveDoAfters.Count(), Is.EqualTo(1));
        var occupant = await SpawnEntity("MobHuman", SEntMan.GetCoordinates(TargetCoords));
        await AwaitDoAfters();
        Assert.That(HandSys.GetActiveItem(SPlayer), Is.EqualTo(source));
        await Delete(occupant);
        await Interact();
        Assert.That(await Field(source), Is.EqualTo(cooling));
        Assert.That(first.Label, Is.EqualTo("Workshop"));
        Assert.That(first.ReadyAt, Is.EqualTo(originalDeadline));
        await RunTicks((int) Math.Ceiling((originalDeadline - STiming.CurTime).TotalSeconds / TickPeriod));
        Assert.That(await Field(source), Is.EqualTo(ready));
        await Server.WaitAssertion(() => Assert.That(Portals.TryLink(SPlayer, source, destination)));
    }

    [Test]
    public async Task CrossesBothWaysWithPulledCargoAndNoBounce()
    {
        var (source, destination) = await DeployPair();
        var start = Position(source);
        var end = Position(destination);
        var cargo = await SpawnEntity("TestMarchPortalCargo", start.Offset(Vector2.UnitX));
        var pull = Server.System<PullingSystem>();
        await Server.WaitAssertion(() =>
        {
            Transform.SetCoordinates(SPlayer, start);
            Assert.That(pull.TryStartPull(SPlayer, cargo));
            Assert.That(Portals.TryLink(SPlayer, source, destination));
        });
        await RunTicks(8);
        Assert.That(Position(SPlayer), Is.EqualTo(end));
        Assert.That(Position(cargo), Is.EqualTo(end));
        Assert.That(SComp<PullerComponent>(SPlayer).Pulling, Is.EqualTo(cargo));
        await Server.WaitPost(() => Transform.SetCoordinates(SPlayer, end.Offset(Vector2.UnitX)));
        await RunTicks(2);
        await Server.WaitPost(() => Transform.SetCoordinates(SPlayer, end));
        await RunTicks(7);
        Assert.That(Position(SPlayer), Is.EqualTo(start));
        Assert.That(Position(cargo), Is.EqualTo(start));
        await Delete(cargo);
        var hunter = await SpawnEntity("TestMarchPortalXeno", start);
        await RunTicks(5);
        Assert.That(Transform.InRange(Position(hunter), end, 0.45f));
    }

    [Test]
    public async Task ObstructedExitAndForcedPackingPreventTravel()
    {
        var (source, destination) = await DeployPair();
        var start = Position(source);
        var obstacle = await SpawnEntity("TestMarchPortalCargo", Position(destination));
        await Server.WaitAssertion(() =>
        {
            Assert.That(Transform.AnchorEntity(obstacle));
            Assert.That(Portals.TryLink(SPlayer, source, destination));
            Transform.SetCoordinates(SPlayer, start);
        });
        await RunTicks(5);
        Assert.That(Position(SPlayer), Is.EqualTo(start));
        await Server.WaitPost(() => Transform.Unanchor(destination));
        await Delete(obstacle);
        await RunTicks(5);
        Assert.That(Position(SPlayer), Is.EqualTo(start));
        Assert.That(SComp<MarchPortalComponent>(source).Partner, Is.Null);
        Assert.That(SComp<MarchPortalComponent>(destination).Partner, Is.Null);
        Assert.That(SComp<MarchPortalComponent>(destination).ReadyAt, Is.GreaterThan(STiming.CurTime));
        await Server.WaitAssertion(() => Assert.That(Portals.TryLink(SPlayer, source, destination), Is.False));
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task LostEndpointClosesLinkAndLeavesSurvivorCooling(bool pause)
    {
        var (source, destination) = await DeployPair();
        var metadata = Server.System<MetaDataSystem>();
        var start = Position(source);
        await Server.WaitAssertion(() =>
        {
            metadata.SetEntityPaused(destination, true);
            Assert.That(Portals.TryLink(SPlayer, source, destination), Is.False);
            metadata.SetEntityPaused(destination, false);
            Assert.That(Portals.TryLink(SPlayer, source, destination));
            Transform.SetCoordinates(SPlayer, start);
            if (pause)
                metadata.SetEntityPaused(destination, true);
            else
                SEntMan.QueueDeleteEntity(destination);
        });
        await RunTicks(5);
        var survivor = SComp<MarchPortalComponent>(source);
        Assert.That(Position(SPlayer), Is.EqualTo(start));
        Assert.That(survivor.ActiveUntil, Is.LessThanOrEqualTo(STiming.CurTime));
        Assert.That(survivor.ReadyAt, Is.GreaterThan(STiming.CurTime));
        if (!pause)
            return;

        await Server.WaitPost(() => metadata.SetEntityPaused(destination, false));
        await RunTicks(2);
        await Server.WaitAssertion(() =>
        {
            var readyAt = SComp<MarchPortalComponent>(destination).ReadyAt;
            Assert.That(readyAt, Is.GreaterThan(survivor.ReadyAt));
            Assert.That(Server.System<SharedAppearanceSystem>().TryGetData(destination,
                TextScreenVisuals.TargetTime, out TimeSpan displayed));
            Assert.That(displayed, Is.EqualTo(readyAt));
            Assert.That(Portals.TryLink(SPlayer, source, destination), Is.False);
        });
    }
}
