#nullable enable
using System.Linq;
using Content.Client.Guidebook.Controls;
using Content.Client.Guidebook.Richtext;
using Content.Client.UserInterface.Systems.Guidebook;
using Content.Moshpit.Client.SpaceBlock;
using Content.Moshpit.Shared.SpaceBlock;
using Content.Server.GameTicking;
using Content.Shared.Hands.EntitySystems;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed partial class SpaceBlockTest
{
    [TestCase(false)]
    [TestCase(true)]
    public async Task IllustratedGuide(bool seen)
    {
        await Client.WaitPost(() => Client.CfgMan.SetCVar(SpaceBlockClientCVars.GuideSeen, seen));
        await Server.WaitAssertion(() =>
        {
            var ticker = Server.System<ServerGameTicker>();
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
            Assert.That(Server.System<SharedHandsSystem>().EnumerateHeld(Local.Body!.Value), Is.Empty);
            Match.RespawnDelay = TimeSpan.FromSeconds(1);
        });
        await RunTicksSync(10);
        await Client.WaitAssertion(() =>
        {
            var ui = Client.ResolveDependency<IUserInterfaceManager>();
            var windows = ui.WindowRoot.Children.OfType<GuidebookWindow>();
            Client.System<SpaceBlockHudSystem>().FrameUpdate(0);
            Assert.That(windows.Count(), Is.EqualTo(seen ? 0 : 1));
            Assert.That(Client.CfgMan.GetCVar(SpaceBlockClientCVars.GuideSeen), Is.True);
            Assert.That(Client.CfgMan.GetCVarFlags(SpaceBlockClientCVars.GuideSeen.Name).HasFlag(CVar.ARCHIVE));
            if (seen)
                ui.GetUIController<GuidebookUIController>().ToggleGuidebook();
            var window = windows.Single();
            if (seen)
                window.HandleClick("SpaceBlock");
            Assert.That(window.Selected?.ToString(), Is.EqualTo("SpaceBlock"));
            var container = window.FindControl<BoxContainer>("EntryContainer");
            var pictures = container.Children.OfType<Document>().Single().Children.OfType<GuideImage>().ToArray();
            Assert.That(pictures, Has.Length.EqualTo(4));
            Assert.That(pictures.All(image => image.VisibleInTree && image.Texture != null), Is.True);
            window.HandleClick("SpaceBlockFeatures");
            Assert.That(window.Selected?.ToString(), Is.EqualTo("SpaceBlockFeatures"));
            window.HandleClick("SpaceBlockFieldGuide");
            Assert.That(window.Selected?.ToString(), Is.EqualTo("SpaceBlockFieldGuide"));
            Assert.That(container.Children.OfType<Document>().Single().Children.OfType<Label>()
                .Select(label => label.Text), Does.Contain("Salvage"));
            window.Close();
        });

        var firstBody = Client.AttachedEntity;
        await Pair.WaitClientCommand("suicide");
        await RunTicksSync(70);
        await Client.WaitAssertion(() =>
        {
            Assert.That(Client.AttachedEntity, Is.Not.Null.And.Not.EqualTo(firstBody));
            Assert.That(CComp<SpaceBlockPlayerComponent>(Client.AttachedEntity!.Value).Watching, Is.False);
            Client.System<SpaceBlockHudSystem>().FrameUpdate(0);
            var ui = Client.ResolveDependency<IUserInterfaceManager>();
            Assert.That(ui.WindowRoot.Children.OfType<GuidebookWindow>(), Is.Empty);
        });
    }
}
