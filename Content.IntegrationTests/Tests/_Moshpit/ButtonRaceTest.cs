#nullable enable
using System.Linq;
using System.Numerics;
using Content.Client.RoundEnd;
using Content.IntegrationTests.Fixtures;
using Content.Moshpit.Server.ButtonRace;
using Content.Moshpit.Shared.ButtonRace;
using Content.Server.GameTicking;
using Content.Server.Interaction;
using Content.Shared.CCVar;
using Content.Shared.GameTicking;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed class ButtonRaceTest : GameTest
{
    public override PoolSettings PoolSettings => new() { InLobby = true, Dirty = true, Map = "" };

    [Test]
    public async Task WinTimeoutAndWinAgain()
    {
        var ticker = Server.System<ServerGameTicker>();
        await Server.WaitPost(() =>
        {
            Server.CfgMan.SetCVar(CCVars.RoundRestartTime, 1f);
            ticker.SetGamePreset("MoshpitButtonRace");
        });

        foreach (var timeout in new[] { false, true, false })
        {
            await Server.WaitPost(() =>
            {
                ticker.ToggleReadyAll(true);
                ticker.StartRound();
            });
            await Pair.RunTicksSync(10);
            await Client.WaitAssertion(() =>
            {
                Assert.That(CEntMan.HasComponent<ButtonRaceRunnerComponent>(Client.AttachedEntity), Is.True);
                var ui = Client.ResolveDependency<IUserInterfaceManager>();
                Assert.That(ui.WindowRoot.Children.OfType<RoundEndSummaryWindow>(), Is.Empty);
            });

            await Server.WaitAssertion(() =>
            {
                Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
                var race = SEntMan.AllEntities<ButtonRaceRuleComponent>().Single().Comp;
                Assert.That(race.Winner, Is.Null);
                Assert.That(race.TimedOut, Is.False);
                var runner = SEntMan.AllEntities<ButtonRaceRunnerComponent>().Single().Owner;
                var goal = SEntMan.AllEntities<ButtonRaceGoalComponent>().Single().Owner;
                Assert.That(runner, Is.EqualTo(Pair.Player!.AttachedEntity));
                var interaction = Server.System<InteractionSystem>();
                Assert.That(interaction.InteractionActivate(runner, goal), Is.False, "Cannot win from spawn");
                if (timeout)
                {
                    race.TimeLimit = TimeSpan.Zero;
                    return;
                }

                var position = SEntMan.GetComponent<TransformComponent>(goal).LocalPosition;
                Server.System<SharedTransformSystem>().SetLocalPosition(runner, position - Vector2.UnitY);
                Assert.That(interaction.InteractionActivate(runner, goal), Is.True);
                Assert.That(race.Winner, Is.EqualTo(Pair.Player.Name));
            });
            await Pair.RunTicksSync(2);
            await Server.WaitAssertion(() =>
            {
                Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.PostRound));
                Assert.That(SEntMan.AllEntities<ButtonRaceRuleComponent>().Single().Comp.TimedOut, Is.EqualTo(timeout));
            });
            await Pair.RunTicksSync(90);
            await Server.WaitAssertion(() =>
            {
                Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.PreRoundLobby));
                Assert.That(SEntMan.Count<ButtonRaceRuleComponent>(), Is.Zero);
                Assert.That(SEntMan.Count<ButtonRaceRunnerComponent>(), Is.Zero);
                Assert.That(SEntMan.Count<ButtonRaceGoalComponent>(), Is.Zero);
            });
            await Client.WaitAssertion(() =>
            {
                Assert.That(Client.AttachedEntity, Is.Null);
                Assert.That(CEntMan.Count<ButtonRaceRunnerComponent>(), Is.Zero);
                var ui = Client.ResolveDependency<IUserInterfaceManager>();
                Assert.That(ui.WindowRoot.Children.OfType<RoundEndSummaryWindow>().Count(), Is.EqualTo(1));
            });
        }
    }
}
