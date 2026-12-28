#nullable enable
using System.Linq;
using Content.Client.Lobby;
using Content.Client.Lobby.UI;
using Content.Moshpit.Shared.SpaceBlock;
using Content.Server.GameTicking;
using Content.Server.Preferences.Managers;
using Content.Shared.CCVar;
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
    public async Task SaveTeamFromCharacterSetup()
    {
        var ui = Client.ResolveDependency<IUserInterfaceManager>();
        var preferences = Client.ResolveDependency<IClientPreferencesManager>();
        BoxContainer characters = default!;
        HumanoidProfileEditor editor = default!;
        OptionButton choice = default!;
        await Client.WaitAssertion(() =>
        {
            var lobby = (LobbyGui)ui.ActiveScreen!;
            lobby.SwitchState(LobbyGui.LobbyGuiState.CharacterSetup);
            var setup = ui.GetUIController<LobbyUIController>().ReloadCharacterSetup();
            characters = setup.FindControl<BoxContainer>("Characters");
            editor = setup.FindControl<BoxContainer>("CharEditor").Children.OfType<HumanoidProfileEditor>().Single();
            choice = editor.FindControl<OptionButton>("TeamPreferenceButton");
            Assert.That(choice.SelectedId, Is.EqualTo((int)TeamPreference.None));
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

        async Task Choose(TeamPreference team)
        {
            await Click(choice);
            var items = choice.OptionsScroll.Children.OfType<BoxContainer>().Single().Children.OfType<BoxContainer>().Single();
            await Click(items.Children.OfType<Button>().ElementAt(choice.GetIdx((int)team)));
        }

        await Choose(TeamPreference.Red);
        await Click(editor.FindControl<Button>("ResetButton"));
        Assert.That(choice.SelectedId, Is.EqualTo((int)TeamPreference.None));
        await Choose(TeamPreference.Blue);
        await Client.WaitAssertion(() =>
        {
            Assert.That(editor.IsDirty, Is.True);
            Assert.That(editor.Profile!.TeamPreference, Is.EqualTo(TeamPreference.Blue));
        });
        await Click(editor.FindControl<Button>("SaveButton"));
        await RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            Assert.That(editor.IsDirty, Is.False);
            Assert.That(choice.SelectedId, Is.EqualTo((int)TeamPreference.Blue));
        });
        await Client.WaitPost(() =>
        {
            preferences.CreateCharacter(editor.Profile!.WithTeamPreference(TeamPreference.Red));
            ui.GetUIController<LobbyUIController>().ReloadCharacterSetup();
        });
        await RunTicksSync(3);
        await Click(characters.Children.OfType<CharacterPickerButton>().Last());
        Assert.That(choice.SelectedId, Is.EqualTo((int)TeamPreference.Red));
        await Click(characters.Children.OfType<CharacterPickerButton>().First());
        Assert.That(choice.SelectedId, Is.EqualTo((int)TeamPreference.Blue));
        await RunUntilSynced();
        await Server.WaitAssertion(() =>
        {
            var ticker = Server.System<ServerGameTicker>();
            Assert.That(ticker.GetPlayerProfile(Pair.Player!).TeamPreference, Is.EqualTo(TeamPreference.Blue));
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
            Assert.That(Local.Team, Is.EqualTo(SpaceBlockTeam.Blue));
        });
    }
}
