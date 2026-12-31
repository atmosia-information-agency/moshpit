#nullable enable
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Moshpit.Server.Lobby;
using Content.Server.GameTicking;
using Content.Server.Voting;
using Content.Server.Voting.Managers;
using Content.Shared.CCVar;
using Content.Shared.GameTicking;
using ClientVoteManager = Content.Client.Voting.IVoteManager;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed class LobbyPresetVoteTest : GameTest
{
    public override PoolSettings PoolSettings => new() { InLobby = true, Dirty = true };

    [TestPrototypes]
    private const string Prototypes = """
        - type: gamePreset
          id: TestPresetA
          name: ui-vote-restart-yes
          description: ui-vote-gamemode-title
        - type: gamePreset
          id: TestPresetB
          name: ui-vote-restart-no
          description: ui-vote-gamemode-title
          minPlayers: 2
        - type: gamePreset
          id: TestPresetC
          name: ui-vote-restart-abstain
          description: ui-vote-gamemode-title
        - type: gamePreset
          id: TestOutsidePool
          name: ui-vote-restart-abstain
          description: ui-vote-gamemode-title
        - type: lobbyPresetVote
          id: TestLobbyVote
          presets: [TestPresetA, TestPresetB, TestPresetC]
        """;

    private IVoteHandle RestartWithVote(ServerGameTicker ticker, int seconds)
    {
        Server.CfgMan.SetCVar(CCVars.GameLobbyDuration, (int)ticker.RoundPreloadTime.TotalSeconds);
        Server.CfgMan.SetCVar(LobbyVoteCVars.Reserve, 0);
        Server.CfgMan.SetCVar(CCVars.VoteTimerPreset, seconds);
        Server.CfgMan.SetCVar(LobbyVoteCVars.Pool, "TestLobbyVote");
        ticker.SetGamePreset("TestPresetB");
        ticker.RestartRound();
        var vote = Server.ResolveDependency<IVoteManager>().ActiveVotes.Single();
        // A random tie break on an empty vote could never pick the original, ineligible preset.
        Assert.That(vote.VotesPerOption.Keys, Is.EquivalentTo(new[] { "TestPresetA", "TestPresetC" }));
        return vote;
    }

    [Test]
    public async Task RestartDiscardsClientBallotAndRespectsPool()
    {
        var ticker = Server.System<ServerGameTicker>();
        var votes = Server.ResolveDependency<IVoteManager>();
        IVoteHandle vote = default!;
        await Server.WaitAssertion(() => vote = RestartWithVote(ticker, 10));
        await Pair.RunTicksSync(2);
        await Client.WaitPost(() => Client.ResolveDependency<ClientVoteManager>().SendCastVote(vote.Id, 0));
        await Pair.RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(vote.CastVotes[ServerSession!], Is.Zero);
            Assert.That(ticker.CurrentPreset, Is.Null, "Map preload must wait for the ballot.");
            Server.CfgMan.SetCVar(LobbyVoteCVars.Pool, "");
            ticker.RestartRound();
            Assert.That(vote.Cancelled, Is.True);
            Assert.That(ticker.Preset?.ID, Is.EqualTo("TestPresetB"));
        });
        // The vote manager removes cancelled handles on its next update.
        await Pair.RunTicksSync(1);
        await Server.WaitAssertion(() =>
        {
            Assert.That(votes.ActiveVotes, Is.Empty);
            Server.CfgMan.SetCVar(LobbyVoteCVars.Pool, "TestLobbyVote");
            ticker.SetGamePreset("TestOutsidePool");
            ticker.RestartRound();
            Assert.That(votes.ActiveVotes, Is.Empty);
            Assert.That(ticker.Preset?.ID, Is.EqualTo("TestOutsidePool"));
        });
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task ExplicitSelectionOrEarlyStartCancelsVote(bool changePreset)
    {
        var ticker = Server.System<ServerGameTicker>();
        await Server.WaitAssertion(() =>
        {
            var vote = RestartWithVote(ticker, 10);
            vote.CastVote(ServerSession!, 0);
            if (changePreset)
            {
                ticker.SetGamePreset("TestOutsidePool");
                Assert.That(vote.Cancelled, Is.True);
            }

            ticker.StartRound();
            Assert.That(vote.Cancelled, Is.True);
            Assert.That(ticker.CurrentPreset?.ID, Is.EqualTo(changePreset ? "TestOutsidePool" : "TestPresetB"));
        });
    }

    [TestCase(true, "TestPresetA")]
    [TestCase(false, "TestPresetB")]
    public async Task VoteResolvesBeforeMapLoad(bool castBallot, string expectedPreset)
    {
        const int seconds = 1;
        var ticker = Server.System<ServerGameTicker>();
        IVoteHandle vote = default!;
        await Server.WaitAssertion(() =>
        {
            vote = RestartWithVote(ticker, seconds);
            if (castBallot)
                vote.CastVote(ServerSession!, 0);

            // Make both deadlines due on the same update. VoteManager runs after the ticker.
            ticker.DelayStart(-ticker.LobbyDuration - SGameTiming.TickPeriod);
        });

        // VoteManager uses a real stopwatch. Keep simulation ticks stopped until the deadline.
        await Task.Delay(TimeSpan.FromSeconds(seconds) + SGameTiming.TickPeriod);
        await Pair.RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(vote.Finished, Is.True);
            Assert.That(vote.Cancelled, Is.False);
            Assert.That(ticker.Preset?.ID, Is.EqualTo(expectedPreset));
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
            Assert.That(ticker.CurrentPreset?.ID, Is.EqualTo(expectedPreset));
        });
    }
}
