#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Moshpit.Server.SpaceBlock;
using Content.Moshpit.Shared.Items;
using Content.Moshpit.Shared.SpaceBlock;
using Content.Server.Cargo.Systems;
using Content.Server.GameTicking;
using Content.Server.Preferences.Managers;
using Content.Shared.Inventory;
using Content.Shared.Preferences;
using Content.Shared.Preferences.Loadouts;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed partial class SpaceBlockTest
{
    [Test]
    public async Task SavedSpaceBlockLoadoutIds()
    {
        await Server.WaitAssertion(() =>
        {
            var outfits = Server.System<SpaceBlockLoadoutSystem>();
            var catalog = outfits.Catalog;
            Assert.That(SProtoMan.Index(catalog.ShadeGroup).Loadouts,
                Is.EquivalentTo(catalog.Shades.Keys));
            Assert.That(SProtoMan.Index(catalog.PriorityGroup).Loadouts,
                Is.EquivalentTo(catalog.Priorities.Values));

            // These IDs are stored in existing profiles, independently of the current catalogue order.
            var legacy = new RoleLoadout("SpaceBlock");
            legacy.SelectedLoadouts["SpaceBlockShade"] = [new Loadout { Prototype = "SpaceBlockDeep" }];
            var profile = Server.System<ServerGameTicker>().GetPlayerProfile(Pair.Player!)
                .WithTeamPreference(TeamPreference.Blue).WithLoadout(legacy);
            var red = outfits.GetOutfit(profile, null, SpaceBlockTeam.Red);
            Assert.That(red.SelectedLoadouts[catalog.ShadeGroup].Single().Prototype.Id, Is.EqualTo("SpaceBlockDeep"));
            Assert.That(outfits.OutfitColor(red, SpaceBlockTeam.Red), Is.EqualTo(catalog.Shades["SpaceBlockDeep"].Red));
            Assert.That(outfits.Priority(profile, SpaceBlockTeam.Red), Is.EqualTo(JobPriority.Low));
            Assert.That(outfits.Priority(profile, SpaceBlockTeam.Blue), Is.EqualTo(JobPriority.High));
            foreach (var priority in Enum.GetValues<JobPriority>())
            {
                outfits.SetPriority(red, priority);
                Assert.That(red.SelectedLoadouts["SpaceBlockPriority"].Single().Prototype.Id, Is.EqualTo($"SpaceBlock{priority}"));
                Assert.That(outfits.Priority(profile.WithLoadout(red), SpaceBlockTeam.Red), Is.EqualTo(priority));
            }
        });
    }

    [Test]
    public async Task WardrobeFollowsAssignedTeamAndRespawn()
    {
        var players = (await Server.AddDummySessions(1)).Prepend(Pair.Player!).ToArray();
        await RunUntilSynced();
        var selected = new Dictionary<SpaceBlockTeam, RoleLoadout>();
        var localTints = new Dictionary<EntityUid, Color>();
        var inventory = Server.System<InventorySystem>();
        var price = Server.System<PricingSystem>();
        void Check(SpaceBlockMember member)
        {
            var body = member.Body!.Value;
            var catalog = Server.System<SpaceBlockLoadoutSystem>().Catalog;
            var choices = selected[member.Team].SelectedLoadouts;
            var shade = catalog.Shades[choices[catalog.ShadeGroup].Single().Prototype];
            var color = member.Team == SpaceBlockTeam.Red ? shade.Red : shade.Blue;
            var equipment = choices.Values.SelectMany(c => SProtoMan.Index(c.Single().Prototype).Equipment);
            foreach (var (slot, expected) in equipment)
            {
                Assert.That(inventory.TryGetSlotEntity(body, slot, out var item), Is.True, slot);
                Assert.That(Prototype(item!.Value), Is.EqualTo(expected.Id), slot);
                Assert.That(price.GetPrice(item.Value), Is.Zero, slot);
                if (!SProtoMan.Index(expected).HasComp<ItemTintComponent>(SEntMan.ComponentFactory))
                    continue;

                Assert.That(SComp<ItemTintComponent>(item.Value).Color, Is.EqualTo(color), slot);
                if (member == Local)
                    localTints.Add(item.Value, color);
            }
            foreach (var (slot, expected) in SProtoMan.Index(Match.Base(member.Team).Gear).Equipment)
            {
                Assert.That(inventory.TryGetSlotEntity(body, slot, out var item), Is.True, slot);
                Assert.That(Prototype(item!.Value), Is.EqualTo(expected.Id), slot);
            }
        }

        await Server.WaitAssertion(() =>
        {
            var catalog = Server.System<SpaceBlockLoadoutSystem>().Catalog;
            foreach (var (team, role) in catalog.Roles)
            {
                var outfit = new RoleLoadout(role);
                foreach (var group in SProtoMan.Index(role).Groups)
                {
                    var choices = SProtoMan.Index(group).Loadouts;
                    if (group == catalog.PriorityGroup || choices.Count == 0)
                        continue;

                    // Exercise different saved selections wherever the group offers a choice.
                    var choice = team == SpaceBlockTeam.Red ? choices[0] : choices[^1];
                    outfit.SelectedLoadouts[group] = [new Loadout { Prototype = choice }];
                }
                selected.Add(team, outfit);
            }

            var prefs = Server.ResolveDependency<IServerPreferencesManager>();
            foreach (var player in players)
            {
                var profile = prefs.GetPreferences(player.UserId).SelectedCharacter.WithTeamPreference(TeamPreference.Red);
                foreach (var outfit in selected.Values)
                    profile = profile.WithLoadout(outfit);
                prefs.SetProfile(player.UserId, 0, profile).Wait();
            }

            var ticker = Server.System<ServerGameTicker>();
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
            Check(Local);
            Check(Enemy);
        });
        await RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            foreach (var (item, color) in localTints)
                Assert.That(CComp<ItemTintComponent>(ToClientUid(item)).Color, Is.EqualTo(color));
        });
        await Server.WaitPost(() => SEntMan.DeleteEntity(Local.Body!.Value));
        await RunTicksSync(3);
        await Server.WaitPost(() => Local.RespawnAt = TimeSpan.Zero);
        await RunTicksSync(5);
        await Server.WaitAssertion(() => Check(Local));
    }
}
