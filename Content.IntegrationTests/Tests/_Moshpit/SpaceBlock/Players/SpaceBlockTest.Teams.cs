#nullable enable
using System.Linq;
using Content.Client.Lobby;
using Content.Client.Lobby.UI;
using Content.Client.Lobby.UI.Roles;
using Content.Moshpit.Shared.SpaceBlock;
using Content.Server.GameTicking;
using Content.Server.Preferences.Managers;
using Content.Shared.CCVar;
using Content.Shared.GameTicking;
using Content.Shared.Preferences;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Robust.Shared.Player;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed partial class SpaceBlockTest
{
    private void Prefer(ICommonSession player, TeamPreference preference)
    {
        var prefs = Server.ResolveDependency<IServerPreferencesManager>();
        var profile = prefs.GetPreferences(player.UserId).SelectedCharacter;
        prefs.SetProfile(player.UserId, 0, profile.WithTeamPreference(preference)).Wait();
    }

    [TestCase(2, 1, 1)]
    [TestCase(1, 2, 1)]
    [TestCase(3, 0, 2)]
    [TestCase(1, 4, 0)]
    [TestCase(4, 0, 0)]
    [TestCase(0, 0, 5)]
    public async Task BalanceTeamPreferences(int red, int blue, int undecided)
    {
        var count = red + blue + undecided;
        var players = (await Server.AddDummySessions(count - 1)).Prepend(Pair.Player!).ToArray();
        await RunUntilSynced();
        await Server.WaitAssertion(() =>
        {
            for (var i = 0; i < red + blue; i++)
                Prefer(players[i], i < red ? TeamPreference.Red : TeamPreference.Blue);

            var ticker = Server.System<ServerGameTicker>();
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
            Assert.That(Match.Members, Has.Count.EqualTo(count));
            Assert.That(Math.Abs(Match.Red.Members - Match.Blue.Members), Is.AtMost(1));
            var maxSeats = (count + 1) / 2;
            int OnTeam(ICommonSession[] group, SpaceBlockTeam team) =>
                group.Count(p => Match.Members[p.UserId].Team == team);
            Assert.That(OnTeam(players[..red], SpaceBlockTeam.Red), Is.EqualTo(Math.Min(red, maxSeats)));
            Assert.That(OnTeam(players[red..(red + blue)], SpaceBlockTeam.Blue), Is.EqualTo(Math.Min(blue, maxSeats)));
        });
    }

    [TestCase(TeamPreference.Red, SpaceBlockTeam.Red, false)]
    [TestCase(TeamPreference.Blue, SpaceBlockTeam.Blue, false)]
    [TestCase(TeamPreference.Blue, SpaceBlockTeam.Blue, true)]
    public async Task LateTeamPreferenceBreaksTies(TeamPreference preference, SpaceBlockTeam expected, bool randomize)
    {
        var others = await Server.AddDummySessions(3);
        await RunUntilSynced();
        await Server.WaitAssertion(() =>
        {
            var ticker = Server.System<ServerGameTicker>();
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReady(Pair.Player!, true);
            ticker.ToggleReady(others[0], true);
            ticker.StartRound();
            // The two players still in the lobby count toward the starting tier too.
            CheckArena();
            Server.CfgMan.SetCVar(CCVars.ICRandomCharacters, randomize);
            Prefer(others[1], preference);
            Prefer(others[2], preference);
            ticker.MakeJoinGame(others[1], EntityUid.Invalid);
            ticker.MakeJoinGame(others[2], EntityUid.Invalid);
            Assert.That(Match.Members[others[1].UserId].Team, Is.EqualTo(expected));
            Assert.That(Match.Members[others[2].UserId].Team, Is.Not.EqualTo(expected));
            Assert.That(Match.Red.Members, Is.EqualTo(2));
            Assert.That(Match.Blue.Members, Is.EqualTo(2));
        });
    }

    [Test]
    public async Task NeverWaitsForBalancedSeatAndAllowsRetry()
    {
        var others = await Server.AddDummySessions(3);
        await RunUntilSynced();
        await Server.WaitAssertion(() =>
        {
            var prefs = Server.ResolveDependency<IServerPreferencesManager>();
            var outfits = Server.System<SpaceBlockLoadoutSystem>();
            void Set(ICommonSession player, JobPriority red, JobPriority blue, bool either = false)
            {
                var profile = prefs.GetPreferences(player.UserId).SelectedCharacter.WithPreferenceUnavailable(
                    either ? PreferenceUnavailableMode.SpawnAsOverflow : PreferenceUnavailableMode.StayInLobby);
                foreach (var team in new[] { SpaceBlockTeam.Red, SpaceBlockTeam.Blue })
                {
                    var outfit = outfits.GetOutfit(profile, player, team);
                    outfits.SetPriority(outfit, team == SpaceBlockTeam.Red ? red : blue);
                    profile = profile.WithLoadout(outfit);
                }
                prefs.SetProfile(player.UserId, 0, profile).Wait();
            }

            var player = Pair.Player!;
            Set(player, JobPriority.Low, JobPriority.Never);
            Set(others[0], JobPriority.High, JobPriority.Never);
            Set(others[1], JobPriority.Never, JobPriority.Never);
            Set(others[2], JobPriority.Never, JobPriority.Never, either: true);
            var ticker = Server.System<ServerGameTicker>();
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReady(player, true);
            ticker.ToggleReady(others[0], true);
            ticker.ToggleReady(others[1], true);
            ticker.StartRound();
            Assert.That(Match.Members.Keys, Is.EquivalentTo(new[] { others[0].UserId }));
            ticker.MakeJoinGame(player, EntityUid.Invalid);
            Assert.That(ticker.PlayerGameStatuses[player.UserId], Is.Not.EqualTo(PlayerGameStatus.JoinedGame));
            Assert.That(Match.Members, Has.Count.EqualTo(1));
            Set(player, JobPriority.Low, JobPriority.High);
            ticker.MakeJoinGame(player, EntityUid.Invalid);
            Assert.That(Local.Team, Is.EqualTo(SpaceBlockTeam.Blue));
            ticker.MakeJoinGame(others[2], EntityUid.Invalid);
            Assert.That(Match.Members, Has.Count.EqualTo(3));
        });
    }

    [Test]
    public async Task SaveTeamFromCharacterSetup()
    {
        var ui = Client.ResolveDependency<IUserInterfaceManager>();
        var preferences = Client.ResolveDependency<IClientPreferencesManager>();
        BoxContainer characters = default!;
        HumanoidProfileEditor editor = default!;
        RequirementsSelector Selector(SpaceBlockTeam team) => editor.FindControl<BoxContainer>("JobList")
            .Children.SelectMany(row => row.Children).OfType<RequirementsSelector>()
            .Single(selector => selector.Name == $"SpaceBlock{team}Priority");
        await Client.WaitAssertion(() =>
        {
            var lobby = (LobbyGui)ui.ActiveScreen!;
            lobby.SwitchState(LobbyGui.LobbyGuiState.CharacterSetup);
            var setup = ui.GetUIController<LobbyUIController>().ReloadCharacterSetup();
            characters = setup.FindControl<BoxContainer>("Characters");
            editor = setup.FindControl<BoxContainer>("CharEditor").Children.OfType<HumanoidProfileEditor>().Single();
            Assert.That(Selector(SpaceBlockTeam.Red).Selected, Is.EqualTo((int)JobPriority.Medium));
        });
        await RunTicksSync(3);

        async Task Click(Control control)
        {
            var center = control.PixelSize / 2;
            var position = new ScreenCoordinates(control.GlobalPixelPosition + center, control.Window!.Id);
            foreach (var state in new[] { BoundKeyState.Down, BoundKeyState.Up })
            {
                await Client.DoGuiEvent(control, new GUIBoundKeyEventArgs(EngineKeyFunctions.UIClick, state,
                    position, default, center / control.UIScale, center));
                await RunTicksSync(1);
            }
        }

        async Task Choose(SpaceBlockTeam team, JobPriority priority)
        {
            var options = Selector(team).FindControl<BoxContainer>("OptionsContainer").Children.OfType<RadioOptions<int>>().Single();
            await Click(options.Children.Single().Children.OfType<Button>().ElementAt((int)priority));
        }

        await Choose(SpaceBlockTeam.Red, JobPriority.High);
        await Click(editor.FindControl<Button>("ResetButton"));
        Assert.That(Selector(SpaceBlockTeam.Red).Selected, Is.EqualTo((int)JobPriority.Medium));
        await Choose(SpaceBlockTeam.Red, JobPriority.High);
        await Choose(SpaceBlockTeam.Blue, JobPriority.High);
        Assert.That(Selector(SpaceBlockTeam.Red).Selected, Is.EqualTo((int)JobPriority.Medium));
        Assert.That(editor.IsDirty, Is.True);
        await Click(editor.FindControl<Button>("SaveButton"));
        await RunUntilSynced();
        Assert.That(editor.IsDirty, Is.False);
        await Client.WaitPost(() =>
        {
            var copy = editor.Profile!.Clone();
            var red = Client.System<SpaceBlockLoadoutSystem>().GetOutfit(copy, null, SpaceBlockTeam.Red);
            Client.System<SpaceBlockLoadoutSystem>().SetPriority(red, JobPriority.Never);
            preferences.CreateCharacter(copy.WithLoadout(red));
            ui.GetUIController<LobbyUIController>().ReloadCharacterSetup();
        });
        await RunTicksSync(3);
        await Click(characters.Children.OfType<CharacterPickerButton>().Last());
        Assert.That(Selector(SpaceBlockTeam.Red).Selected, Is.EqualTo((int)JobPriority.Never));
        await Click(characters.Children.OfType<CharacterPickerButton>().First());
        Assert.That(Selector(SpaceBlockTeam.Red).Selected, Is.EqualTo((int)JobPriority.Medium));
        await RunUntilSynced();
        await Server.WaitAssertion(() =>
        {
            var ticker = Server.System<ServerGameTicker>();
            var profile = ticker.GetPlayerProfile(Pair.Player!);
            var catalog = Server.System<SpaceBlockLoadoutSystem>().Catalog;
            foreach (var (team, role) in catalog.Roles)
            {
                var priority = team == SpaceBlockTeam.Blue ? JobPriority.High : JobPriority.Medium;
                var saved = profile.Loadouts[role].SelectedLoadouts[catalog.PriorityGroup].Single();
                Assert.That(saved.Prototype, Is.EqualTo(catalog.Priorities[priority]), team.ToString());
            }
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
            Assert.That(Local.Team, Is.EqualTo(SpaceBlockTeam.Blue));
        });
    }
}
