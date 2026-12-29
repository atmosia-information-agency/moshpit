#nullable enable
using System.Linq;
using Content.Moshpit.Server.SpaceBlock;
using Content.Moshpit.Shared.Items;
using Content.Moshpit.Shared.SpaceBlock;
using Content.Server.Cargo.Systems;
using Content.Server.GameTicking;
using Content.Server.Preferences.Managers;
using Content.Shared.Hands;
using Content.Shared.Hands.Components;
using Content.Shared.Inventory;
using Content.Shared.Preferences;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Player;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed partial class SpaceBlockTest
{
    [Test]
    public async Task WardrobeFollowsAssignedTeamAndRespawn()
    {
        var players = (await Server.AddDummySessions(1)).Prepend(Pair.Player!).ToArray();
        await RunUntilSynced();
        var outfits = Server.System<SpaceBlockLoadoutSystem>();
        var inventory = Server.System<InventorySystem>();
        var price = Server.System<PricingSystem>();
        var colors = (SpaceBlockLoadoutSystem.Palette["SpaceBlockDeep"].Red, SpaceBlockLoadoutSystem.Palette["SpaceBlockLight"].Blue);
        Color localColor = default;
        void Check(SpaceBlockMember member)
        {
            var body = member.Body!.Value;
            var color = member.Team == SpaceBlockTeam.Red ? colors.Red : colors.Blue;
            foreach (var (slot, expected) in new[]
                     {
                         ("jumpsuit", "SpaceBlockJumpskirt"), ("head", "ClothingHeadHatWelding"),
                         ("outerClothing", member.Team == SpaceBlockTeam.Red ? "SpaceBlockWinterCoat" : "SpaceBlockHoodie"),
                         ("mask", "ClothingMaskGas"), ("back", "SpaceBlockOxygenTank"), ("shoes", "SpaceBlockShoes"),
                     })
            {
                Assert.That(inventory.TryGetSlotEntity(body, slot, out var item), Is.True, slot);
                Assert.That(Prototype(item!.Value), Is.EqualTo(expected));
                Assert.That(price.GetPrice(item.Value), Is.Zero);
                if (slot is "jumpsuit" or "shoes" or "outerClothing")
                    Assert.That(SComp<ItemTintComponent>(item.Value).Color, Is.EqualTo(color));
            }
            Assert.That(inventory.TryGetSlotEntity(body, "pocket1", out _), Is.True);
            Assert.That(inventory.TryGetSlotEntity(body, "pocket2", out _), Is.True);
        }

        await Server.WaitAssertion(() =>
        {
            var prefs = Server.ResolveDependency<IServerPreferencesManager>();
            Assert.That(SProtoMan.Index(SpaceBlockLoadoutSystem.Shades).Loadouts,
                Is.EquivalentTo(SpaceBlockLoadoutSystem.Palette.Keys));
            foreach (var player in players)
            {
                var profile = prefs.GetPreferences(player.UserId).SelectedCharacter.WithTeamPreference(TeamPreference.Red);
                foreach (var team in new[] { SpaceBlockTeam.Red, SpaceBlockTeam.Blue })
                {
                    var red = team == SpaceBlockTeam.Red;
                    var outfit = outfits.GetOutfit(profile, player, team);
                    outfit.AddLoadout("SpaceBlockOuter", red ? "SpaceBlockWinterCoat" : "SpaceBlockHoodie", SProtoMan);
                    outfit.AddLoadout("SpaceBlockUniform", "SpaceBlockJumpskirt", SProtoMan);
                    outfit.AddLoadout("SpaceBlockHead", "SpaceBlockWeldingMask", SProtoMan);
                    outfit.AddLoadout("SpaceBlockMask", "SpaceBlockGasMask", SProtoMan);
                    outfit.AddLoadout("SpaceBlockBack", "SpaceBlockOxygenTank", SProtoMan);
                    outfit.AddLoadout("SpaceBlockShoes", "SpaceBlockShoes", SProtoMan);
                    outfit.AddLoadout(SpaceBlockLoadoutSystem.Shades, red ? "SpaceBlockDeep" : "SpaceBlockLight", SProtoMan);
                    profile = profile.WithLoadout(outfit);
                }
                prefs.SetProfile(player.UserId, 0, profile).Wait();
            }

            var ticker = Server.System<ServerGameTicker>();
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
            Check(Local);
            Check(Enemy);
            localColor = Local.Team == SpaceBlockTeam.Red ? colors.Red : colors.Blue;
        });
        await RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            var player = Client.ResolveDependency<ISharedPlayerManager>().LocalSession!.AttachedEntity!.Value;
            var sprites = Client.System<SpriteSystem>();
            Assert.That(sprites.TryGetLayer(player, "jumpsuit-0", out var fabric, false), Is.True);
            Assert.That(fabric!.Color, Is.EqualTo(localColor));
            Assert.That(sprites.TryGetLayer(player, "jumpsuit-1", out var trim, false), Is.True);
            Assert.That(trim!.Color, Is.EqualTo(Color.White));

            var clientInventory = Client.System<InventorySystem>();
            Assert.That(clientInventory.TryGetSlotEntity(player, "jumpsuit", out var uniform), Is.True);
            Assert.That(sprites.TryGetLayer(uniform!.Value, 0, out var item, false), Is.True);
            Assert.That(item!.Color, Is.EqualTo(localColor));
            var held = new GetInhandVisualsEvent(player, HandLocation.Left);
            CEntMan.EventBus.RaiseLocalEvent(uniform.Value, held);
            Assert.That(held.Layers[0].Item2.Color, Is.EqualTo(localColor));
            Assert.That(held.Layers[1].Item2.Color, Is.Not.EqualTo(localColor));
        });
        await Server.WaitPost(() => SEntMan.DeleteEntity(Local.Body!.Value));
        await RunTicksSync(3);
        await Server.WaitPost(() => Local.RespawnAt = TimeSpan.Zero);
        await RunTicksSync(5);
        await Server.WaitAssertion(() => Check(Local));
    }
}
