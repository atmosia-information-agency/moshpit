#nullable enable
using System.Linq;
using Content.Client.Paper.UI;
using Content.Server.GameTicking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using static Content.Shared.Paper.PaperComponent;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed partial class SpaceBlockTest
{
    [Test]
    public async Task IllustratedGuide()
    {
        await Server.WaitAssertion(() =>
        {
            var ticker = Server.System<ServerGameTicker>();
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
            var body = Local.Body!.Value;
            var hands = Server.System<SharedHandsSystem>();
            hands.SwapHands(body);
            var guide = hands.GetActiveItem(body)!.Value;
            Assert.That(Prototype(guide), Is.EqualTo("MoshpitSpaceBlockGuide"));
            Assert.That(Server.System<SharedInteractionSystem>().UseInHandInteraction(body, guide), Is.True);
        });
        await RunTicksSync(10);
        await Client.WaitAssertion(() =>
        {
            var window = Client.ResolveDependency<IUserInterfaceManager>().WindowRoot.Children.OfType<PaperWindow>().Single();
            var pages = window.FindControl<BoxContainer>("ContentsRoot").Children.OfType<TabContainer>().Single();
            Assert.That(pages.CurrentTab, Is.Zero);
            var column = pages.GetChild(0).Children.OfType<BoxContainer>().Single();
            var pictures = column.Children.OfType<TextureRect>().ToArray();
            Assert.That(pictures, Has.Length.EqualTo(4));
            Assert.That(pictures.All(image => image.VisibleInTree && image.Texture != null), Is.True);
            Assert.That(column.Children.OfType<RichTextLabel>().Count(), Is.EqualTo(pictures.Length));

            pages.CurrentTab = 1;
            var text = window.FindControl<RichTextLabel>("WrittenTextLabel");
            Assert.That(text.VisibleInTree, Is.True);
            var fullText = text.GetMessage()!;
            Assert.That(fullText, Does.Contain("SPACEBLOCK"));
            Assert.That(fullText, Does.Contain("Salvage"));
            pages.CurrentTab = 0;
            Assert.That(text.VisibleInTree, Is.False);

            window.Populate(new PaperBoundUserInterfaceState(fullText, [], PaperAction.Write));
            Assert.That(window.Input.VisibleInTree, Is.True);
            Assert.That(pages.TabsVisible, Is.False);
            window.Close();
        });
    }
}
