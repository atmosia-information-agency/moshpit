#nullable enable
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Hands.Components;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed class HandDeltaTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    [Test]
    public async Task SwitchChangesOnlyActiveHand()
    {
        await Pair.RunTicksSync(5);
        var baseline = Server.Timing.CurTick;
        await Pair.RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            var hands = SEntMan.GetComponent<HandsComponent>(SPlayer);
            var original = (HandsComponentState) SEntMan.GetComponentState(SEntMan.EventBus, hands, ServerSession, default)!;
            HandSys.SwapHands((SPlayer, hands));
            Assert.That(hands.ActiveHandId, Is.Not.EqualTo(original.ActiveHandId));

            var change = SEntMan.GetComponentState(SEntMan.EventBus, hands, ServerSession, baseline);
            Assert.That(change, Is.TypeOf<HandsComponentActiveHandDeltaState>());
            var delta = (HandsComponentActiveHandDeltaState) change!;
            Assert.That(delta.CreateNewFullState(original).ActiveHandId, Is.EqualTo(hands.ActiveHandId));
            Assert.That(original.ActiveHandId, Is.Not.EqualTo(hands.ActiveHandId));
            delta.ApplyToFullState(original);
            Assert.That(original.ActiveHandId, Is.EqualTo(hands.ActiveHandId));

            SEntMan.Dirty(SPlayer, hands);
            Assert.That(SEntMan.GetComponentState(SEntMan.EventBus, hands, ServerSession, baseline),
                Is.TypeOf<HandsComponentState>());
        });
    }
}
