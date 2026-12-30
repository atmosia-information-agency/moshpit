#nullable enable
using System.Linq;
using Content.Client.Guidebook.Controls;
using Content.Client.UserInterface.ControlExtensions;
using Content.Client.UserInterface.Systems.Guidebook;
using Content.Moshpit.Client.SpaceBlock;
using Content.Moshpit.Shared.SpaceBlock;
using Content.Server.GameTicking;
using Content.Shared.Guidebook;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed partial class SpaceBlockTest
{
    [TestCase(false)]
    [TestCase(true)]
    public async Task IllustratedGuide(bool seen)
    {
        ProtoId<GuideEntryPrototype>? guide = null;
        await Client.WaitPost(() => Client.CfgMan.SetCVar(SpaceBlockClientCVars.GuideSeen, seen));
        await Server.WaitPost(() =>
        {
            var ticker = Server.System<ServerGameTicker>();
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
            guide = Match.Guide;
            Match.RespawnDelay = TimeSpan.FromSeconds(1);
        });
        await RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            var status = CComp<SpaceBlockStatusComponent>(Client.AttachedEntity!.Value);
            Assert.That(status.Guide, Is.EqualTo(guide));
            var ui = Client.ResolveDependency<IUserInterfaceManager>();
            var windows = ui.WindowRoot.Children.OfType<GuidebookWindow>();
            Client.System<SpaceBlockHudSystem>().FrameUpdate(0);
            Assert.That(Client.CfgMan.GetCVarFlags(SpaceBlockClientCVars.GuideSeen.Name).HasFlag(CVar.ARCHIVE));
            if (guide is not { } root)
            {
                Assert.That(windows, Is.Empty);
                Assert.That(Client.CfgMan.GetCVar(SpaceBlockClientCVars.GuideSeen), Is.EqualTo(seen));
                return;
            }

            Assert.That(Client.CfgMan.GetCVar(SpaceBlockClientCVars.GuideSeen), Is.True);
            if (seen)
            {
                Assert.That(windows, Is.Empty);
                ui.GetUIController<GuidebookUIController>().ToggleGuidebook();
            }
            var window = windows.Single();
            var container = window.FindControl<BoxContainer>("EntryContainer");
            foreach (var entry in CProtoMan.Index(root).Children.Prepend(root))
            {
                // First-time players should already be on the configured page without a click.
                if (seen || entry != root)
                    window.HandleClick(entry.Id);
                Assert.That(window.Selected, Is.EqualTo(entry));
                Assert.That(container.VisibleInTree, Is.True);
                Assert.That(container.ChildCount, Is.Positive);
                foreach (var image in container.GetControlOfType<GuideImage>())
                    Assert.That(image.VisibleInTree && image.Texture != null, Is.True, entry.Id);
            }
            window.Close();
        });

        var firstBody = Client.AttachedEntity;
        await Pair.WaitClientCommand("suicide");
        await RunSeconds(2);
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
