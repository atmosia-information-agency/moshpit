#nullable enable
using System.Linq;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Power.Components;
using Content.Shared.ActionBlocker;
using Content.Shared.Power.Components;
using Content.Shared.Stacks;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed class CablePlacementTest : InteractionTest
{
    [Test]
    public async Task ExposedSubfloorRequiredWhenOptedOut()
    {
        var coil = await PlaceInHands("CableApcStack", 2);
        var tile = Transform.WithEntityId(SEntMan.GetCoordinates(TargetCoords), MapData.Grid);
        await Server.WaitPost(() => SComp<CablePlacerComponent>(SEntMan.GetEntity(coil)).OverTile = false);
        await SetTile("FloorSteel");
        await Interact(null, tile);
        Assert.That(SComp<StackComponent>(SEntMan.GetEntity(coil)).Count, Is.EqualTo(2));
        await SetTile("Plating");
        await Interact(null, tile);
        Assert.That(SComp<StackComponent>(SEntMan.GetEntity(coil)).Count, Is.EqualTo(1));
    }

    [TestCase("CableApcStack", "CableApcExtension")]
    [TestCase("CableMVStack", "CableMV")]
    [TestCase("CableHVStack", "CableHV")]
    public async Task WireThroughFloor(string prototype, string wire)
    {
        await SetTile("FloorSteel");
        var coil = await PlaceInHands(prototype, 3);
        var tile = Transform.WithEntityId(SEntMan.GetCoordinates(TargetCoords), MapData.Grid);
        await Interact(null, tile);
        await Interact(null, tile);
        await Server.WaitAssertion(() =>
        {
            var cable = SEntMan.AllEntities<CableComponent>().Single().Owner;
            Assert.That(SComp<MetaDataComponent>(cable).EntityPrototype?.ID, Is.EqualTo(wire));
            Assert.That(SComp<StackComponent>(SEntMan.GetEntity(coil)).Count, Is.EqualTo(2));
            Assert.That(Server.System<ActionBlockerSystem>().CanInteract(SPlayer, cable), Is.False);
        });
        await SetTile("Plating");
        await Server.WaitAssertion(() => Assert.That(Server.System<ActionBlockerSystem>()
            .CanInteract(SPlayer, SEntMan.AllEntities<CableComponent>().Single().Owner), Is.True));
    }
}
