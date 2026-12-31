#nullable enable
using Content.IntegrationTests.Fixtures;
using Content.Moshpit.Server.GameRules;
using Content.Server.GameTicking;
using Robust.Client.Graphics;
using Robust.Shared;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed class DisableFovRuleTest : GameTest
{
    public override PoolSettings PoolSettings => new() { InLobby = true, Dirty = true, Map = "" };

    [TestPrototypes]
    private const string Prototypes = """
        - type: entity
          parent: BaseGameRule
          id: TestDisableFovRule
          components:
          - type: DisableFovRule
        """;

    [Test]
    public async Task LiveToggleAndBodyChangesRestoreOnlyOverriddenEyes()
    {
        var map = await Pair.CreateTestMap();
        var ticker = Server.System<ServerGameTicker>();
        var previousPvs = Server.CfgMan.GetCVar(CVars.NetPVS);
        var previousFov = Server.CfgMan.GetCVar(FovCVars.DisableFov);
        EntityUid original = default, replacement = default, first = default, second = default;

        EntityUid StartRule()
        {
            EntProtoId id = "TestDisableFovRule";
            Assert.That(ticker.StartGameRule(id, out var rule), Is.True);
            return rule!.Value.Owner;
        }

        async Task Check(bool expected)
        {
            await RunUntilSynced();
            await Server.WaitAssertion(() =>
            {
                var eye = SComp<EyeComponent>(ServerSession!.AttachedEntity!.Value);
                Assert.That(eye.DrawFov, Is.EqualTo(expected));
                Assert.That(eye.DrawLight, Is.True);
            });
            await Client.WaitAssertion(() =>
            {
                var eye = Client.ResolveDependency<IEyeManager>().CurrentEye;
                Assert.That(eye, Is.SameAs(CComp<EyeComponent>(Client.AttachedEntity!.Value).Eye));
                Assert.That(eye.DrawFov, Is.EqualTo(expected));
                Assert.That(eye.DrawLight, Is.True);
            });
        }

        try
        {
            await Server.WaitPost(() =>
            {
                Server.CfgMan.SetCVar(CVars.NetPVS, true);
                Server.CfgMan.SetCVar(FovCVars.DisableFov, true);
                original = SSpawnAtPosition(null, map.GridCoords);
                Server.PlayerMan.SetAttachedEntity(ServerSession, original);
            });
            await Check(true);
            await Server.WaitAssertion(() => first = StartRule());
            await Check(false);
            await Server.WaitPost(() => Server.CfgMan.SetCVar(FovCVars.DisableFov, false));
            await Check(true);
            await Server.WaitPost(() => Server.CfgMan.SetCVar(FovCVars.DisableFov, true));
            await Check(false);
            await Server.WaitAssertion(() =>
            {
                second = StartRule();
                Assert.That(ticker.EndGameRule(first), Is.True);
                Assert.That(SComp<EyeComponent>(original).DrawFov, Is.False);
                replacement = SSpawnAtPosition(null, map.GridCoords);
                Server.PlayerMan.SetAttachedEntity(ServerSession, replacement);
                Assert.That(SComp<EyeComponent>(original).DrawFov, Is.True);
            });
            await Check(false);
            await Server.WaitAssertion(() =>
            {
                var third = StartRule();
                SEntMan.RemoveComponentDeferred<DisableFovRuleComponent>(second);
                Assert.That(SComp<EyeComponent>(replacement).DrawFov, Is.False);
                SEntMan.RemoveComponentDeferred<DisableFovRuleComponent>(third);
                Assert.That(SComp<EyeComponent>(replacement).DrawFov, Is.True);
            });
            await Check(true);
            await Server.WaitPost(() => SEntMan.AddComponent<DisableFovRuleComponent>(second));
            await Check(false);
            await Server.WaitAssertion(() => Assert.That(ticker.EndGameRule(second), Is.True));
            await Check(true);
            await Server.WaitAssertion(() =>
            {
                Server.System<SharedEyeSystem>().SetDrawFov(original, false);
                var rule = StartRule();
                Server.PlayerMan.SetAttachedEntity(ServerSession, original);
                Assert.That(SComp<EyeComponent>(replacement).DrawFov, Is.True);
                Assert.That(ticker.EndGameRule(rule), Is.True);
            });
            await Check(false);
        }
        finally
        {
            await Server.WaitPost(() =>
            {
                Server.CfgMan.SetCVar(FovCVars.DisableFov, previousFov);
                Server.CfgMan.SetCVar(CVars.NetPVS, previousPvs);
            });
        }
    }
}
