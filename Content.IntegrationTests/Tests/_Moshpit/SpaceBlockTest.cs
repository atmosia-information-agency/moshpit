#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client.Audio;
using Content.Client.Lathe.UI;
using Content.IntegrationTests.Fixtures;
using Content.Moshpit.Server.SpaceBlock;
using Content.Moshpit.Server.Spectating;
using Content.Moshpit.Shared.Interaction;
using Content.Moshpit.Shared.SpaceBlock;
using Content.Server.Atmos.Components;
using Content.Server.Body.Components;
using Content.Server.Cargo.Components;
using Content.Server.Cargo.Systems;
using Content.Server.Destructible;
using Content.Server.GameTicking;
using Content.Server.Ghost;
using Content.Server.Lathe;
using Content.Server.Materials;
using Content.Server.Preferences.Managers;
using Content.Shared.Audio;
using Content.Shared.CCVar;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Eye.Blinding.Components;
using Content.Shared.GameTicking;
using Content.Shared.Ghost.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Lathe;
using Content.Shared.Light.Components;
using Content.Shared.Maps;
using Content.Shared.Materials.OreSilo;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Pinpointer;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Research.Prototypes;
using Content.Shared.Shuttles.Components;
using Content.Shared.Stacks;
using Content.Shared.Storage;
using Content.Shared.Temperature.Components;
using Content.Shared.Temperature.Systems;
using Content.Shared.Tools.Components;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Audio.Components;
using Robust.Shared.Audio.Sources;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed partial class SpaceBlockTest : GameTest
{
    public override PoolSettings PoolSettings => new() { InLobby = true, Dirty = true, Map = "" };

    private SpaceBlockWrecksComponent Sites => SEntMan.AllEntities<SpaceBlockWrecksComponent>().Single().Comp;
    private SpaceBlockRuleComponent Match => SEntMan.AllEntities<SpaceBlockRuleComponent>().Single().Comp;
    private SpaceBlockMember Local => Match.Members[Pair.Player!.UserId];
    private SpaceBlockMember Enemy => Match.Members.Values.Single(m => m.Team != Local.Team);

    private static readonly ProtoId<DamageTypePrototype> Blunt = "Blunt";

    private bool Hit(EntityUid target, EntityUid player, int amount)
    {
        var damage = new DamageSpecifier(SProtoMan.Index(Blunt), amount);
        return Server.System<DamageableSystem>().TryChangeDamage(target, damage, origin: player);
    }

    private string? Prototype(EntityUid uid) => SComp<MetaDataComponent>(uid).EntityPrototype?.ID;

    private void CheckArena(float min, float max, int health, int sledgehammers, int pistols)
    {
        var transform = Server.System<SharedTransformSystem>();
        var red = transform.GetMapCoordinates(Match.Red.Hub);
        var blue = transform.GetMapCoordinates(Match.Blue.Hub);
        var direction = blue.Position - red.Position;
        Assert.That(direction.Length(), Is.InRange(min, max));
        var grids = SEntMan.AllEntities<MapGridComponent>()
            .Where(e => transform.GetMapCoordinates(e.Owner).MapId == red.MapId).ToArray();
        Assert.That(grids, Has.Length.EqualTo(11 + Sites.Field.Loaded.Count));
        Assert.That(SEntMan.AllEntities<JetpackComponent>(), Is.Empty);
        foreach (var home in new[] { Match.Red, Match.Blue })
        {
            Assert.That(Server.System<DestructibleSystem>().TryGetDestroyedAt(home.Hub, out var threshold), Is.True);
            Assert.That(threshold!.Value.Int(), Is.EqualTo(health));
            var items = SEntMan.AllEntities<TransformComponent>().Where(e => e.Comp.ParentUid == home.Grid)
                .Select(e => Prototype(e.Owner)).ToArray();
            Assert.That(items.Count(id => id == "Sledgehammer"), Is.EqualTo(sledgehammers));
            Assert.That(items.Count(id => id == "WeaponPistolMk58"), Is.EqualTo(pistols));

            var start = transform.GetMapCoordinates(home.Hub);
            var other = home == Match.Red ? blue : red;
            var scanner = Server.System<SpaceBlockScannerSystem>();
            var nearby = 0;
            foreach (var grid in grids)
            {
                if (grid.Owner == Match.Red.Grid || grid.Owner == Match.Blue.Grid)
                    continue;
                var center = transform.ToMapCoordinates(new EntityCoordinates(grid.Owner, 7.5f, 7.5f)).Position;
                var aim = center - start.Position;
                if (aim.Length() > 58 || aim.LengthSquared() >= Vector2.DistanceSquared(center, other.Position) ||
                    Vector2.DistanceSquared(center, Sites.Field.Armory) < 1)
                    continue;
                var hit = scanner.Scan(start, home.Grid, aim, 90);
                Assert.That(hit?.Distance, Is.InRange(aim.Length() - 10, aim.Length() + 1));
                nearby++;
            }
            Assert.That(nearby, Is.EqualTo(4));
        }
    }

    [Test]
    public async Task ColdDeckPreservesMovementSpeed()
    {
        var ticker = Server.System<ServerGameTicker>();
        await Server.WaitPost(() =>
        {
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
            var body = Local.Body!.Value;
            var temp = SComp<TemperatureComponent>(body);
            Server.System<SharedTemperatureSystem>().ChangeHeat((body, temp),
                (238f - temp.Temperature) * temp.HeatCapacity, ignoreHeatResistance: true);
        });
        // Allow the normal one-second delay for a temperature slowdown to take effect.
        await RunSeconds(2);
        await Server.WaitAssertion(() =>
        {
            var body = Local.Body!.Value;
            Assert.That(SComp<TemperatureComponent>(body).Temperature, Is.LessThan(260));
            var speed = SComp<MovementSpeedModifierComponent>(body);
            Assert.That(speed.WalkSpeedModifier, Is.EqualTo(1f));
            Assert.That(speed.CurrentSprintSpeed, Is.EqualTo(6f));
            var bag = SSpawnAtPosition("ClothingBackpackDuffel", SComp<TransformComponent>(body).Coordinates);
            Assert.That(Server.System<InventorySystem>().TryEquip(body, bag, "back", force: true), Is.True);
            Assert.That(speed.SprintSpeedModifier, Is.EqualTo(0.9f));
        });
    }

    [TestCase(2)]
    [TestCase(3)]
    [TestCase(4)]
    public async Task TeamRaid(int size)
    {
        var ticker = Server.System<ServerGameTicker>();
        var inventory = Server.System<InventorySystem>();
        await Server.AddDummySessions(2 * size - 1);
        await Pair.RunUntilSynced();
        await Server.WaitPost(() =>
        {
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
        });
        await Pair.RunTicksSync(10);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Match.Red.Members, Is.EqualTo(size));
            Assert.That(Match.Blue.Members, Is.EqualTo(size));
            if (size == 2)
                CheckArena(144, 176, 1800, 4, 2);
            else
                CheckArena(184, 212, 2400, 7, 4);
            var positions = Match.Members.Values.Select(m => SComp<TransformComponent>(m.Body!.Value).Coordinates);
            Assert.That(positions.Distinct().Count(), Is.EqualTo(2 * size));
            foreach (var member in Match.Members.Values)
            {
                Assert.That(inventory.TryGetSlotEntity(member.Body!.Value, "pocket2", out var scanner), Is.True);
                Assert.That(SComp<SpaceBlockScannerComponent>(scanner!.Value).ShowArcs, Is.True);
            }
            var raider = Match.Members.Values.First(m => m.Team != Local.Team).Body!.Value;
            Hit(Match.Base(Local.Team).Hub, raider, 2400);
            SEntMan.DeleteEntity(Local.Body!.Value);
        });
        await Pair.RunTicksSync(8);
        await Server.WaitAssertion(() =>
        {
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
            Assert.That(Local.RespawnAt, Is.Null);
            var camera = Pair.Player!.AttachedEntity!.Value;
            Assert.That(SComp<SpaceBlockPlayerComponent>(camera).Watching, Is.True);
            var teammates = Match.Members.Values.Where(m => m.Team == Local.Team && m.Body != null).ToArray();
            Assert.That(teammates, Has.Length.EqualTo(size - 1));
            Assert.That(Server.System<GhostSystem>().CanGhostWarp(Pair.Player, out var ghost), Is.True);
            Assert.That(ghost, Is.EqualTo(camera));
            Assert.That(teammates.Select(m => m.Body), Does.Not.Contain(SComp<TransformComponent>(camera).ParentUid));
            var other = Local.Team == SpaceBlockTeam.Red ? Match.Blue : Match.Red;
            Server.System<SharedTransformSystem>().SetCoordinates(ghost, new EntityCoordinates(other.Grid, other.HubPosition));
            SEntMan.DeleteEntity(other.Hub);
        });
        await Pair.RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            var ghost = Pair.Player!.AttachedEntity!.Value;
            var other = Local.Team == SpaceBlockTeam.Red ? Match.Blue : Match.Red;
            Assert.That(SComp<TransformComponent>(ghost).GridUid, Is.EqualTo(other.Grid));
            Assert.That(SComp<SpaceBlockStatusComponent>(ghost).Deadline, Is.EqualTo(Match.Deadline));
            foreach (var survivor in Match.Members.Values.Where(m => m.Team == Local.Team && m.Body != null))
                SEntMan.DeleteEntity(survivor.Body!.Value);
        });
        await Pair.RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.PostRound));
            Assert.That(Match.Result, Is.EqualTo(Local.Team == SpaceBlockTeam.Blue ? SpaceBlockResult.Red : SpaceBlockResult.Blue));
        });
    }

    [Test]
    public async Task PinpointerTracksEnemyHubUntilDestroyed()
    {
        await StartDefenseRound();
        var inventory = Server.System<InventorySystem>();
        var transform = Server.System<SharedTransformSystem>();
        EntityUid FindPointer(SpaceBlockMember member)
        {
            Assert.That(inventory.TryGetSlotEntity(member.Body!.Value, "pocket1", out var item), Is.True);
            Assert.That(SComp<PinpointerComponent>(item!.Value).IsActive, Is.True);
            return item.Value;
        }

        EntityUid pointer = default, hub = default;
        await Server.WaitAssertion(() =>
        {
            pointer = FindPointer(Local);
            var target = Match.Base(Enemy.Team);
            hub = target.Hub;
            Assert.That(SComp<PinpointerComponent>(FindPointer(Enemy)).Target, Is.EqualTo(Match.Base(Local.Team).Hub));
            Assert.That(SComp<PinpointerComponent>(pointer).Target, Is.EqualTo(hub));
            var origin = transform.GetWorldPosition(pointer);
            var delta = transform.GetWorldPosition(hub) - origin;
            transform.SetWorldPosition(target.Grid, origin + new Vector2(-delta.Y, delta.X) - target.HubPosition);
        });
        await RunUntilSynced();
        Angle expected = default;
        await Server.WaitPost(() => expected = (transform.GetWorldPosition(hub) - transform.GetWorldPosition(pointer)).ToWorldAngle());
        await Client.WaitAssertion(() =>
        {
            var pin = CComp<PinpointerComponent>(ToClientUid(pointer));
            Assert.That(pin.DistanceToTarget, Is.EqualTo(Distance.Far));
            Assert.That(expected.EqualsApprox(pin.ArrowAngle, pin.Precision), Is.True);
        });
        await Server.WaitPost(() => SEntMan.DeleteEntity(hub));
        await RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            var item = ToClientUid(pointer);
            Assert.That(CComp<PinpointerComponent>(item).HasTarget, Is.False);
            var appearance = Client.System<SharedAppearanceSystem>();
            Assert.That(appearance.TryGetData(item, PinpointerVisuals.TargetDistance, out Distance screen), Is.True);
            Assert.That(screen, Is.EqualTo(Distance.Unknown));
        });
        await Server.WaitPost(() => SEntMan.DeleteEntity(Local.Body!.Value));
        await RunTicksSync(3);
        await Server.WaitPost(() => Local.RespawnAt = TimeSpan.Zero);
        await RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            var replacement = FindPointer(Local);
            Assert.That(replacement, Is.Not.EqualTo(pointer));
            Assert.That(SComp<PinpointerComponent>(replacement).Target, Is.Null);
        });
    }

    [Test]
    public async Task TeamFabrication()
    {
        var ticker = Server.System<ServerGameTicker>();
        var transform = Server.System<SharedTransformSystem>();
        var interaction = Server.System<SharedInteractionSystem>();
        var ui = Server.System<SharedUserInterfaceSystem>();
        var stacks = Server.System<SharedStackSystem>();
        var key = SpaceBlockHubUiKey.Key;
        await Server.AddDummySession();
        await Pair.RunUntilSynced();
        EntityUid hub = default, body = default, bag = default, enemy = default;
        var hands = Server.System<SharedHandsSystem>();
        var wood = -1;
        var hammer = -1;
        await Server.WaitAssertion(() =>
        {
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
            CheckArena(116, 140, 1200, 2, 1);
            body = Local.Body!.Value;
            var home = Match.Base(Local.Team);
            hub = home.Hub;
            var stock = SComp<SpaceBlockHubComponent>(hub);
            foreach (var product in stock.Products)
            {
                Assert.That(product.Cost, Is.InRange(1, stock.Capacity));
                Assert.That(product.Count, Is.Positive);
                Assert.That(SProtoMan.Index(product.Item).Components.ContainsKey("Jetpack"), Is.False);
                if (product.Count > 1)
                    Assert.That(stacks.GetMaxCount(product.Item), Is.GreaterThanOrEqualTo(product.Count), product.Item.ToString());
            }
            enemy = Enemy.Body!.Value;
            transform.SetCoordinates(enemy, new EntityCoordinates(home.Grid, home.HubPosition - Vector2.UnitX));
            interaction.InteractHand(enemy, hub);
            Assert.That(ui.IsUiOpen(hub, key, enemy), Is.False);
            transform.SetCoordinates(body, new EntityCoordinates(home.Grid, home.HubPosition + Vector2.UnitX));
            interaction.InteractHand(body, hub);
            Assert.That(ui.IsUiOpen(hub, key, body), Is.True);
            Assert.That(Hit(hub, enemy, 300), Is.True);
        });
        await Pair.RunTicksSync(10);
        await Client.WaitAssertion(() =>
        {
            Assert.That(CComp<SpaceBlockStatusComponent>(Client.AttachedEntity!.Value).HomeIntegrity, Is.EqualTo(75));
            var other = ToClientUid(enemy);
            Assert.That(CEntMan.HasComponent<SpaceBlockPlayerComponent>(other), Is.True);
            Assert.That(CEntMan.HasComponent<SpaceBlockStatusComponent>(other), Is.False);
            var clientUi = Client.System<SharedUserInterfaceSystem>();
            Assert.That(clientUi.TryGetOpenUi(ToClientUid(hub), key, out var menu), Is.True);
            menu!.SendMessage(new SpaceBlockOrder(-1));
            menu.SendMessage(new SpaceBlockOrder(0));
        });
        await Pair.RunTicksSync(8);
        await Server.WaitAssertion(() =>
        {
            var stock = SComp<SpaceBlockHubComponent>(hub);
            Assert.That(stock.Steel, Is.EqualTo(50));
            Assert.That(SComp<SpaceBlockHubComponent>(Match.Base(Enemy.Team).Hub).Steel, Is.EqualTo(60));
            Assert.That(Server.System<SharedHandsSystem>().TryGetActiveItem(body, out var rods), Is.True);
            Assert.That(stacks.GetCount(rods!.Value), Is.EqualTo(40));
            // Fill the spare hand so overflow has to go into the backpack.
            var wrench = SSpawnAtPosition("Wrench", SComp<TransformComponent>(body).Coordinates);
            Assert.That(hands.TryPickupAnyHand(body, wrench), Is.True);
            bag = SSpawnAtPosition("ClothingBackpack", SComp<TransformComponent>(body).Coordinates);
            Assert.That(Server.System<InventorySystem>().TryEquip(body, bag, "back", force: true), Is.True);
            wood = Array.FindIndex(stock.Products, p => p.Item.ToString() == "MaterialWoodPlank1");
            Assert.That(wood, Is.Not.Negative);
        });
        async Task Order(params int[] indices)
        {
            await Client.WaitPost(() =>
            {
                Client.System<SharedUserInterfaceSystem>().TryGetOpenUi(ToClientUid(hub), key, out var menu);
                foreach (var index in indices)
                    menu!.SendMessage(new SpaceBlockOrder(index));
            });
            await Pair.RunTicksSync(5);
        }
        await Order(0, 0, 0);
        await Server.WaitAssertion(() =>
        {
            Assert.That(hands.TryGetActiveItem(body, out var rods), Is.True);
            Assert.That(stacks.GetCount(rods!.Value), Is.EqualTo(120));
            Assert.That(stacks.GetCount(SComp<StorageComponent>(bag).Container.ContainedEntities.Single()), Is.EqualTo(40));
            SEntMan.DeleteEntity(rods.Value);
        });
        await Order(0, wood);
        await Server.WaitAssertion(() =>
        {
            Assert.That(stacks.GetCount(SComp<StorageComponent>(bag).Container.ContainedEntities.Single()), Is.EqualTo(80));
            Assert.That(hands.TryGetActiveItem(body, out var planks), Is.True);
            Assert.That(Prototype(planks!.Value), Is.EqualTo("MaterialWoodPlank1"));
            Assert.That(stacks.GetCount(planks.Value), Is.EqualTo(10));
            var stock = SComp<SpaceBlockHubComponent>(hub);
            Assert.That(stock.Steel, Is.EqualTo(5));
            stock.Steel = 0;
        });
        await Order(0);
        await Server.WaitAssertion(() =>
        {
            var stock = SComp<SpaceBlockHubComponent>(hub);
            Assert.That(stock.Steel, Is.Zero);
            stock.NextSheet = TimeSpan.Zero;
        });
        await Pair.RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            var stock = SComp<SpaceBlockHubComponent>(hub);
            Assert.That(stock.Steel, Is.EqualTo(1));
            stock.Steel = stock.Capacity;
            stock.NextSheet = TimeSpan.Zero;
        });
        await Pair.RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            var stock = SComp<SpaceBlockHubComponent>(hub);
            Assert.That(stock.Steel, Is.EqualTo(stock.Capacity));
            Assert.That(stock.Products.Any(p => p.Item == "CableApcStack1"), Is.False);
            hammer = Array.FindIndex(stock.Products, p => p.Item == "Sledgehammer");
            Assert.That(hammer, Is.Not.Negative);
            SEntMan.DeleteEntity(hands.GetActiveItem(body)!.Value);
        });
        await Order(hammer);
        await Server.WaitAssertion(() =>
        {
            var stock = SComp<SpaceBlockHubComponent>(hub);
            Assert.That(stock.Steel, Is.EqualTo(stock.Capacity - 8));
            Assert.That(Prototype(hands.GetActiveItem(body)!.Value), Is.EqualTo("Sledgehammer"));
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task PilotBase(bool fixedBases)
    {
        var ticker = Server.System<ServerGameTicker>();
        var transform = Server.System<SharedTransformSystem>();
        EntityUid console = default;
        await Server.WaitPost(() =>
        {
            Server.CfgMan.SetCVar(SpaceBlockCVars.FixedBases, fixedBases);
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
            var home = Match.Base(Local.Team);
            // Run LV cable north from the hub to power the helm and the outward-facing thruster.
            for (var y = 9; y <= 16; y++)
                SSpawnAtPosition("CableApcExtension", new EntityCoordinates(home.Grid, 8.5f, y + 0.5f));
            SSpawnAtPosition("Thruster", new EntityCoordinates(home.Grid, 8.5f, 16.5f));
            console = SSpawnAtPosition("ComputerShuttle", new EntityCoordinates(home.Grid, 8.5f, 9.5f));
            transform.SetCoordinates(Local.Body!.Value, new EntityCoordinates(home.Grid, 8.5f, 10.5f));
        });
        await Pair.RunTicksSync(15);
        var start = Vector2.Zero;
        await Server.WaitAssertion(() =>
        {
            var home = Match.Base(Local.Team);
            var player = Local.Body!.Value;
            var shuttle = SComp<ShuttleComponent>(home.Grid);
            Assert.That(SComp<ShuttleComponent>(Match.Red.Grid).Enabled, Is.EqualTo(!fixedBases));
            Assert.That(SComp<ShuttleComponent>(Match.Blue.Grid).Enabled, Is.EqualTo(!fixedBases));
            var wrecks = SEntMan.AllEntities<MapGridComponent>().Where(e => e.Owner != Match.Red.Grid && e.Owner != Match.Blue.Grid &&
                transform.GetMapCoordinates(e.Owner).MapId == ticker.DefaultMap).ToArray();
            Assert.That(wrecks, Has.Length.EqualTo(9 + Sites.Field.Loaded.Count));
            foreach (var wreck in wrecks)
            {
                Assert.That(SComp<ShuttleComponent>(wreck.Owner).Enabled, Is.True);
                Assert.That(SEntMan.HasComponent<ImplicitRoofComponent>(wreck.Owner), Is.False);
                Assert.That(SEntMan.HasComponent<RoofComponent>(wreck.Owner), Is.True);
            }
            Assert.That(Server.System<SharedPowerReceiverSystem>().IsPowered(console), Is.True);
            Assert.That(shuttle.LinearThrust.Sum(), Is.Positive);
            Server.System<SharedInteractionSystem>().InteractHand(player, console);
            Assert.That(SComp<PilotComponent>(player).Console, Is.EqualTo(console));
            start = transform.GetWorldPosition(home.Hub);
            SComp<PilotComponent>(player).HeldButtons = ShuttleButtons.StrafeDown;
        });
        await Pair.RunTicksSync(20);
        await Server.WaitAssertion(() =>
        {
            var home = Match.Base(Local.Team);
            var end = transform.GetWorldPosition(home.Hub);
            if (fixedBases)
                Assert.That(end, Is.EqualTo(start));
            else
                Assert.That(end.Y, Is.LessThan(start.Y));
        });
    }

    [Test]
    public async Task SpaceBlockWeldingDoesNotBlind()
    {
        await Server.WaitPost(() =>
        {
            var ticker = Server.System<ServerGameTicker>();
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
        });
        await RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            var user = Local.Body!.Value;
            var welder = SSpawnAtPosition("Welder", SComp<TransformComponent>(user).Coordinates);
            Assert.That(Server.System<SharedHandsSystem>().TryPickup(user, welder));
            Assert.That(Server.System<ItemToggleSystem>().TryActivate(welder, user));
            var attempt = new ToolUseAttemptEvent(user, 10);
            SEntMan.EventBus.RaiseLocalEvent(welder, attempt);
            Assert.That(attempt.Cancelled, Is.False);
            Assert.That(SComp<BlindableComponent>(user).EyeDamage, Is.Zero);
        });
    }

    [Test]
    public async Task HubHumFadesAndRecovers()
    {
        var ticker = Server.System<ServerGameTicker>();
        var transform = Server.System<SharedTransformSystem>();
        EntityUid hub = default, body = default;
        EntityCoordinates near = default, away = default;
        await Server.WaitPost(() =>
        {
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
            body = Local.Body!.Value;
            var home = Match.Base(Local.Team);
            hub = home.Hub;
            near = new EntityCoordinates(home.Grid, home.HubPosition + Vector2.UnitX);
            away = new EntityCoordinates(home.Grid, home.HubPosition + new Vector2(8, 2));
            transform.SetCoordinates(body, near);
        });

        AudioComponent Hum() => CEntMan.AllEntities<AudioComponent>()
            .Single(e => e.Comp.FileName == "/Audio/Ambience/Objects/server_fans.ogg").Comp;

        await RunSeconds(0.5f);
        var initial = 0f;
        await Client.WaitAssertion(() => initial = Hum().Params.Volume);
        await RunSeconds(10);
        await Client.WaitAssertion(() => Assert.That(Hum().Params.Volume, Is.EqualTo(initial - 5).Within(0.5)));
        await RunSeconds(13);
        await Client.WaitAssertion(() =>
        {
            var quiet = Hum().Params.Volume;
            Assert.That(quiet, Is.EqualTo(initial - 10).Within(0.5));
            var slider = Client.CfgMan.GetCVar(CCVars.AmbienceVolume);
            Client.CfgMan.SetCVar(CCVars.AmbienceVolume, slider / 2);
            Assert.That(Hum().Params.Volume, Is.LessThan(quiet));
            Client.CfgMan.SetCVar(CCVars.AmbienceVolume, slider);
            Assert.That(Hum().Params.Volume, Is.EqualTo(quiet).Within(0.01));
        });
        await Server.WaitPost(() => transform.SetCoordinates(body, away));
        await RunSeconds(6);
        await Client.WaitAssertion(() =>
        {
            var local = ToClientUid(hub);
            Assert.That(Client.System<AmbientSoundSystem>().IsActive((local, CComp<AmbientSoundComponent>(local))), Is.False);
        });
        await Server.WaitPost(() => transform.SetCoordinates(body, near));
        await RunSeconds(0.5f);
        await Client.WaitAssertion(() => Assert.That(Hum().Params.Volume, Is.EqualTo(initial - 8).Within(0.6)));
        await Server.WaitPost(() => transform.SetCoordinates(body, away));
        await RunSeconds(31);
        await Server.WaitPost(() => transform.SetCoordinates(body, near));
        await RunSeconds(0.5f);
        await Client.WaitAssertion(() => Assert.That(Hum().Params.Volume, Is.EqualTo(initial).Within(0.5)));

        // A muted loop should not accumulate listening time.
        var gain = Client.CfgMan.GetCVar(CCVars.AmbienceVolume);
        await Client.WaitPost(() => Client.CfgMan.SetCVar(CCVars.AmbienceVolume, 0f));
        await RunSeconds(5);
        await Client.WaitAssertion(() =>
        {
            Assert.That(float.IsNegativeInfinity(Hum().Params.Volume));
            Client.CfgMan.SetCVar(CCVars.AmbienceVolume, gain);
            Assert.That(Hum().Params.Volume, Is.EqualTo(initial).Within(0.5));
        });
    }

    [Test]
    public async Task LoadedPistolsFromHubAndLathe()
    {
        var click = new Moq.Mock<IAudioSource>();
        await Client.WaitPost(() => Client.ResolveDependency<IUserInterfaceManager>().SetClickSound(click.Object));

        async Task CloseWindow(EntityUid owner, Enum key, int expectedClicks)
        {
            // A player close is predicted. Replay the intervening states before the server confirms it.
            await Client.WaitAssertion(() =>
            {
                var ui = Client.System<SharedUserInterfaceSystem>();
                Assert.That(ui.TryGetOpenUi(ToClientUid(owner), key, out var menu), Is.True);
                menu!.Close();
            });
            await RunTicksSync(10);
            await Client.WaitAssertion(() => Assert.That(Client.System<SharedUserInterfaceSystem>()
                .TryGetOpenUi(ToClientUid(owner), key, out _), Is.False));
            click.Verify(source => source.Restart(), Moq.Times.Exactly(expectedClicks));
        }

        var ticker = Server.System<ServerGameTicker>();
        var transform = Server.System<SharedTransformSystem>();
        var interaction = Server.System<SharedInteractionSystem>();
        var guns = Server.System<SharedGunSystem>();
        EntityUid hub = default, body = default, machine = default, silo = default;
        await Server.WaitPost(() =>
        {
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
            body = Local.Body!.Value;
            var home = Match.Base(Local.Team);
            hub = home.Hub;
            transform.SetCoordinates(body, new EntityCoordinates(home.Grid, home.HubPosition + Vector2.UnitX));
            interaction.InteractHand(body, hub);
        });
        await RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            var ui = Client.System<SharedUserInterfaceSystem>();
            var key = SpaceBlockHubUiKey.Key;
            Assert.That(ui.TryGetUiState<SpaceBlockStock>(ToClientUid(hub), key, out var stock), Is.True);
            var index = Array.FindIndex(stock!.Products, p => p.Item == "WeaponPistolMk58");
            Assert.That(index, Is.Not.Negative);
            Assert.That(stock.Products[index].Cost, Is.EqualTo(15));
            Assert.That(ui.TryGetOpenUi(ToClientUid(hub), key, out var menu), Is.True);
            menu!.SendMessage(new SpaceBlockOrder(-1));
            menu.SendMessage(new SpaceBlockOrder(index));
        });
        await RunUntilSynced();
        await Server.WaitAssertion(() => Assert.That(SComp<SpaceBlockHubComponent>(hub).Steel, Is.EqualTo(45)));
        // The first sync delivered the order. Wait for the server's reply to reach the buyer.
        await RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            click.Verify(source => source.Restart(), Moq.Times.Once());
            var local = ToClientUid(hub);
            Assert.That(Client.System<AmbientSoundSystem>().IsActive((local, CComp<AmbientSoundComponent>(local))));
            Assert.That(CEntMan.AllEntities<AudioComponent>().Count(e => e.Comp.FileName == "/Audio/Effects/kaching.ogg"), Is.EqualTo(1));
        });
        await CloseWindow(hub, SpaceBlockHubUiKey.Key, 1);
        await Server.WaitAssertion(() =>
        {
            var bought = Server.System<SharedHandsSystem>().GetActiveItem(body)!.Value;
            Assert.That(Prototype(bought), Is.EqualTo("WeaponPistolMk58"));
            Assert.That(guns.GetAmmoCount(bought), Is.EqualTo(10));
            SEntMan.DeleteEntity(bought);
            var grid = Match.Base(Local.Team).Grid;
            machine = SEntMan.AllEntities<SpaceBlockLatheComponent>().Single(e =>
                SComp<TransformComponent>(e.Owner).GridUid == grid && Prototype(e.Owner) == "MoshpitSpaceBlockArmory").Owner;
            var position = SComp<TransformComponent>(machine).Coordinates.Offset(-Vector2.UnitY);
            transform.SetCoordinates(body, position);
            var steel = SSpawnAtPosition("SheetSteel", position);
            Server.System<SharedStackSystem>().SetCount((steel, null), 15);
            var materials = Server.System<MaterialStorageSystem>();
            silo = SEntMan.AllEntities<OreSiloComponent>().Single(e => SComp<TransformComponent>(e.Owner).GridUid == grid).Owner;
            Assert.That(SComp<TransformComponent>(silo).Anchored, Is.True);
            Assert.That(materials.GetStoredMaterials(silo), Is.Empty);
            Assert.That(materials.TryInsertMaterialEntity(body, steel, silo), Is.True);
            Assert.That(SEntMan.AllEntities<AudioComponent>().Any(e => e.Comp.FileName == "/Audio/Machines/id_insert.ogg"));
            var cloth = SSpawnAtPosition("MaterialCloth", position);
            Assert.That(materials.TryInsertMaterialEntity(body, cloth, silo), Is.True);
            foreach (var lathe in SEntMan.AllEntities<SpaceBlockLatheComponent>())
            {
                var ours = SComp<TransformComponent>(lathe.Owner).GridUid == grid;
                // Each lathe only sees materials used by its recipes.
                var material = Prototype(lathe.Owner) == "MoshpitSpaceBlockOutfitter" ? "Cloth" : "Steel";
                var stored = materials.GetMaterialAmount(silo, material);
                Assert.That(stored, Is.Positive);
                Assert.That(materials.GetMaterialAmount(lathe.Owner, material), Is.EqualTo(ours ? stored : 0), Prototype(lathe.Owner));
            }
            interaction.InteractHand(body, machine);
        });
        await RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            var ui = Client.ResolveDependency<IUserInterfaceManager>();
            var window = ui.WindowRoot.Children.OfType<LatheMenu>().Single(w => w.Entity == ToClientUid(machine));
            var search = window.FindControl<LineEdit>("SearchBar");
            var list = window.FindControl<BoxContainer>("RecipeList");
            var standardName = CProtoMan.Index(new EntProtoId("WeaponPistolMk58")).Name;
            RecipeControl FindPistol(string text)
            {
                search.SetText(text, invokeEvent: true);
                var result = list.Children.OfType<RecipeControl>().Single(r => r.RecipeId == "SpaceBlockMk58");
                Assert.That(result.FindControl<Label>("RecipeName").Text, Is.EqualTo(standardName));
                return result;
            }

            FindPistol(standardName);
            FindPistol("mk58");
            var pistol = FindPistol("pistol");
            Assert.That(list.Children.OfType<RecipeControl>().Any(r => r.RecipeId == "MagazinePistol"), Is.True);
            Assert.That(pistol.FindControl<Button>("Button").Disabled, Is.False);
            pistol.OnButtonPressed!.Invoke(pistol.RecipeId);
        });
        await RunSeconds(0.25f);
        await RunUntilSynced();
        await Client.WaitAssertion(() => Assert.That(CEntMan.AllEntities<AudioComponent>()
            .Any(e => e.Comp.FileName == "/Audio/Items/drill_use.ogg")));
        await CloseWindow(machine, LatheUiKey.Key, 2);
        await RunSeconds(7);
        await Server.WaitAssertion(() =>
        {
            var position = SComp<TransformComponent>(machine).Coordinates;
            var printed = SEntMan.AllEntities<GunComponent>().Single(e => Prototype(e.Owner) == "WeaponPistolMk58" &&
                SComp<TransformComponent>(e.Owner).Coordinates.InRange(SEntMan, position, 1));
            Assert.That(guns.GetAmmoCount(printed.Owner), Is.EqualTo(10));
            Assert.That(Server.System<MaterialStorageSystem>().GetMaterialAmount(silo, "Steel"), Is.Zero);
        });
    }

    [Test]
    public async Task PrintDirectionalScanners()
    {
        var ticker = Server.System<ServerGameTicker>();
        await Server.WaitPost(() =>
        {
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
        });
        await Pair.RunTicksSync(8);
        await Server.WaitAssertion(() =>
        {
            var player = Local.Body!.Value;
            var grid = Match.Base(Local.Team).Grid;
            var machine = SEntMan.AllEntities<SpaceBlockLatheComponent>().Single(e =>
                Prototype(e.Owner) == "MoshpitSpaceBlockToolLathe" && SComp<TransformComponent>(e.Owner).GridUid == grid).Owner;
            var lathes = Server.System<LatheSystem>();
            var storage = Server.System<MaterialStorageSystem>();
            void Load(string prototype)
            {
                var item = SSpawnAtPosition(prototype, SComp<TransformComponent>(player).Coordinates);
                Assert.That(storage.TryInsertMaterialEntity(player, item, machine), Is.True, prototype);
            }

            ProtoId<LatheRecipePrototype> basic = "SpaceBlockScanner";
            ProtoId<LatheRecipePrototype> upgrade = "SpaceBlockAdvancedScanner";
            var built = SSpawnAtPosition("Autolathe", new EntityCoordinates(grid, 4.5f, 4.5f));
            foreach (var lathe in new[] { machine, built })
            {
                Assert.That(lathes.TryGetAvailableRecipes(lathe, out var recipes), Is.True);
                Assert.That(recipes, Does.Contain(basic));
                Assert.That(recipes, Does.Contain(upgrade));
            }
            var advanced = SProtoMan.Index(upgrade);
            Load("SheetSteel10");
            Load("SheetGlass10");
            Assert.That(lathes.TryAddToQueue(machine, SProtoMan.Index(basic), 1), Is.True);
            Assert.That(lathes.TryAddToQueue(machine, advanced, 1), Is.False);
            Load("IngotGold1");
            Assert.That(lathes.TryAddToQueue(machine, advanced, 1), Is.False);
            Load("IngotSilver1");
            Assert.That(lathes.TryAddToQueue(machine, advanced, 1), Is.True);
            Assert.That(storage.GetMaterialAmount(machine, "Gold"), Is.Zero);
            Assert.That(storage.GetMaterialAmount(machine, "Silver"), Is.Zero);
            Assert.That(lathes.TryStartProducing(machine), Is.True);
        });
        await Pair.RunTicksSync(400);
        await Server.WaitAssertion(() =>
        {
            var scanners = SEntMan.AllEntities<SpaceBlockScannerComponent>()
                .Where(e => SComp<TransformComponent>(e.Owner).ParentUid == Match.Base(Local.Team).Grid);
            Assert.That(scanners.Select(e => e.Comp.ShowArcs), Is.EquivalentTo(new[] { false, true }));
        });
    }

    [Test]
    public async Task WreckSalvageAndPrinting()
    {
        var ticker = Server.System<ServerGameTicker>();
        await Server.WaitPost(() =>
        {
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
        });
        await Pair.RunTicksSync(8);
        var machines = Server.System<LatheSystem>();
        var materials = Server.System<MaterialStorageSystem>();
        EntityUid grid = default;
        await Server.WaitAssertion(() =>
        {
            grid = Match.Base(Local.Team).Grid;
            var lathes = SEntMan.AllEntities<SpaceBlockLatheComponent>()
                .Where(e => SComp<TransformComponent>(e.Owner).GridUid == grid).ToArray();
            Assert.That(lathes, Has.Length.EqualTo(8));
            foreach (var lathe in lathes)
            {
                Assert.That(SComp<LatheComponent>(lathe.Owner).ProducingSound, Is.Not.Null, Prototype(lathe.Owner));
                Assert.That(SComp<TransformComponent>(lathe.Owner).Anchored, Is.True, Prototype(lathe.Owner));
                Assert.That(machines.TryGetAvailableRecipes(lathe.Owner, out var designs), Is.True);
                Assert.That(designs!.Any(id => SProtoMan.Index(id).Result is { } item &&
                    SProtoMan.Index(item).Components.ContainsKey("Jetpack")), Is.False);
            }
            var outer = Sites.Field.Loaded.Values.Select(w => w.Grid).ToHashSet();
            // Workshops can also roll gold, including on freighters and inside lockers.
            // Verify and spend only the loose cargo at the seven renewable gold spawns.
            var spawns = SEntMan.AllEntities<SpaceBlockWreckResourcesComponent>()
                .Where(w => !outer.Contains(w.Owner))
                .SelectMany(w => w.Comp.Spawns.Where(s => s.Material.Id == "Gold").Select(s => (w.Owner, s.Cell)))
                .ToHashSet();
            Assert.That(spawns.Select(s => s.Owner).Distinct().Count(), Is.EqualTo(7));
            var maps = Server.System<SharedMapSystem>();
            var gold = SEntMan.AllEntities<StackComponent>().Where(e => Prototype(e.Owner) == "IngotGold1" &&
                SComp<TransformComponent>(e.Owner) is { GridUid: { } wreck } pose && pose.ParentUid == wreck &&
                spawns.Contains((wreck, maps.LocalToTile(wreck, SComp<MapGridComponent>(wreck), pose.Coordinates)))).ToArray();
            Assert.That(gold.Select(e => SComp<TransformComponent>(e.Owner).ParentUid),
                Is.EquivalentTo(spawns.Select(s => s.Owner)));
            var launcher = SEntMan.AllEntities<BallisticAmmoProviderComponent>()
                .Single(e => Prototype(e.Owner) == "MoshpitWreckLauncher" && !outer.Contains(SComp<TransformComponent>(e.Owner).ParentUid));
            Assert.That(launcher.Comp.Count, Is.Zero);
            var player = Local.Body!.Value;
            var salvage = new Queue<EntityUid>(gold.Where(e => e.Comp.Count >= 3).Select(e => e.Owner));
            void Print(string id, string recipe, params string[] supplies)
            {
                var machine = lathes.Single(e => Prototype(e.Owner) == "MoshpitSpaceBlock" + id).Owner;
                Assert.That(machines.TryGetAvailableRecipes(machine, out var recipes), Is.True);
                Assert.That(recipes, Does.Contain(new ProtoId<LatheRecipePrototype>(recipe)), recipe);
                var design = SProtoMan.Index<LatheRecipePrototype>(recipe);
                if (supplies.Length > 0)
                    Assert.That(machines.TryAddToQueue(machine, design, 1), Is.False);
                foreach (var material in supplies)
                {
                    var item = material == "IngotGold1" ? salvage.Dequeue()
                        : SSpawnAtPosition(material, SComp<TransformComponent>(player).Coordinates);
                    Assert.That(materials.TryInsertMaterialEntity(player, item, machine), Is.True, $"{id} rejected {material}");
                }
                Assert.That(machines.TryAddToQueue(machine, design, 1), Is.True, recipe);
                Assert.That(machines.TryStartProducing(machine), Is.True, recipe);
            }
            Print("Outfitter", "SpaceBlockBackpack", "MaterialCloth");
            Print("ToolLathe", "WeaponGrapplingGun", "SheetSteel", "SheetGlass", "IngotGold1");
            Print("Armory", "GrenadeFrag", "SheetSteel", "SheetPlastic", "IngotGold1");
            // The imprinter draws the leftover glass and steel deposited at the other machines.
            Print("CircuitImprinter", "AutolatheMachineCircuitboard");
            var armory = lathes.Single(e => Prototype(e.Owner) == "MoshpitSpaceBlockArmory").Owner;
            ProtoId<LatheRecipePrototype> grenade = "SpaceBlockShrapnelGrenade";
            Assert.That(machines.TryAddToQueue(armory, SProtoMan.Index(grenade), 1), Is.True);
            var imprinter = lathes.Single(e => Prototype(e.Owner) == "MoshpitSpaceBlockCircuitImprinter").Owner;
            ProtoId<LatheRecipePrototype> recycler = "RecyclerMachineCircuitboard";
            Assert.That(machines.TryAddToQueue(imprinter, SProtoMan.Index(recycler), 1), Is.True);
            // Player-built imprinters lack the starting platform's research unlocks.
            var standard = SSpawnAtPosition("CircuitImprinter", new EntityCoordinates(grid, 4.5f, 4.5f));
            var hyper = SSpawnAtPosition("CircuitImprinterHyperConvection", new EntityCoordinates(grid, 5.5f, 4.5f));
            foreach (var built in new[] { standard, hyper })
            {
                Assert.That(machines.TryGetAvailableRecipes(built, out var recipes), Is.True);
                Assert.That(recipes, Does.Contain(recycler));
            }
            Assert.That(machines.TryGetAvailableRecipes(imprinter, out var boards), Is.True);
            foreach (var board in new[] { "ShuttleConsoleCircuitboard", "GyroscopeMachineCircuitboard", "ThrusterMachineCircuitboard" })
                Assert.That(boards, Does.Contain(new ProtoId<LatheRecipePrototype>(board)));
        });
        await RunSeconds(9);
        await Server.WaitAssertion(() =>
        {
            var output = SEntMan.AllEntities<TransformComponent>().Where(e => e.Comp.ParentUid == grid)
                .Select(e => Prototype(e.Owner)).ToArray();
            foreach (var item in new[] { "ClothingBackpack", "WeaponGrapplingGun", "GrenadeFrag", "GrenadeShrapnel",
                         "AutolatheMachineCircuitboard", "RecyclerMachineCircuitboard" })
                Assert.That(output, Does.Contain(item));
        });
    }

    [Test]
    public async Task DragBridge()
    {
        var ticker = Server.System<ServerGameTicker>();
        var maps = Server.System<SharedMapSystem>();
        var hands = Server.System<SharedHandsSystem>();
        var stacks = Server.System<SharedStackSystem>();
        var transform = Server.System<SharedTransformSystem>();
        EntityUid body = default, rods = default, grid = default;
        NetEntity netGrid = default;
        var edge = new Vector2i(17, 8);
        await Server.WaitAssertion(() =>
        {
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
            body = Local.Body!.Value;
            grid = Match.Base(Local.Team).Grid;
            netGrid = SEntMan.GetNetEntity(grid);
            var position = new EntityCoordinates(grid, new Vector2(16.5f, 8.5f));
            transform.SetCoordinates(body, position);
            rods = SSpawnAtPosition("PartRodMetal", position);
            Assert.That(stacks.GetMaxCount(rods), Is.EqualTo(120));
            Assert.That(hands.TryPickup(body, rods), Is.True);
        });
        await Pair.RunTicksSync(10);
        async Task Drag(Vector2i cell)
        {
            await Client.WaitPost(() =>
            {
                var clientGrid = CEntMan.GetEntity(netGrid);
                var tile = Client.System<SharedMapSystem>().GetTileRef(clientGrid, CComp<MapGridComponent>(clientGrid), cell);
                var item = Client.System<SharedHandsSystem>().GetActiveItem(Client.AttachedEntity!.Value)!.Value;
                CEntMan.RaisePredictiveEvent(new FloorDragEvent(netGrid, cell, CEntMan.GetNetEntity(item), tile.Tile.TypeId));
            });
            await Pair.RunTicksSync(5);
        }
        await Drag(edge + Vector2i.Right);
        await Drag(edge + Vector2i.Left);
        await Drag(edge);
        await Drag(edge);
        await Server.WaitAssertion(() =>
        {
            Assert.That(stacks.GetCount(rods), Is.EqualTo(29));
            var mapGrid = SComp<MapGridComponent>(grid);
            Assert.That(Server.System<TurfSystem>().GetContentTileDefinition(maps.GetTileRef(grid, mapGrid, edge)).ID,
                Is.EqualTo("Lattice"));
            transform.SetCoordinates(body, maps.GridTileToLocal(grid, mapGrid, edge));
        });
        await Drag(edge + Vector2i.Right);
        await Server.WaitAssertion(() =>
        {
            Assert.That(stacks.GetCount(rods), Is.EqualTo(28));
            Assert.That(hands.TryDrop(body, rods), Is.True);
            var tile = SSpawnAtPosition("FloorTileItemSteel", SComp<TransformComponent>(body).Coordinates);
            Assert.That(hands.TryPickup(body, tile), Is.True);
        });
        await Pair.RunTicksSync(5);
        await Drag(edge + Vector2i.Right);
        await Server.WaitAssertion(() =>
        {
            var tile = maps.GetTileRef(grid, SComp<MapGridComponent>(grid), edge + Vector2i.Right);
            Assert.That(Server.System<TurfSystem>().GetContentTileDefinition(tile).ID, Is.EqualTo("Plating"));
        });
    }

    [TestCase(false, false)]
    [TestCase(true, false)]
    [TestCase(false, true)]
    public async Task LastDeathWithBodiesLeftBehind(bool bothHubsLost, bool disconnectWhileWaiting)
    {
        var ticker = Server.System<ServerGameTicker>();
        var others = await Server.AddDummySessions(3);
        var eliminated = others[0];
        await RunUntilSynced();
        await Server.WaitPost(() =>
        {
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
        });
        await RunSeconds(4);
        EntityUid first = default, last = default;
        await Server.WaitAssertion(() =>
        {
            var enemies = Match.Members.Values.Where(m => m.Team != Local.Team).ToArray();
            first = enemies[0].Body!.Value;
            last = enemies[1].Body!.Value;
            Assert.That(Hit(first, Local.Body!.Value, 250), Is.True);
        });
        await RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.System<MobStateSystem>().IsDead(first), Is.True);
            var waiting = Match.Members.Single(p => p.Value.RespawnAt != null);
            eliminated = others.Single(session => session.UserId == waiting.Key);
            Assert.That(SEntMan.HasComponent<SpectatorCameraComponent>(eliminated.AttachedEntity), Is.True);
        });
        if (disconnectWhileWaiting)
            await Server.RemoveDummySession(eliminated);
        await Server.WaitAssertion(() =>
        {
            var team = Match.Members.Values.Single(m => m.Body == last).Team;
            Assert.That(Hit(Match.Base(team).Hub, Local.Body!.Value, 1800), Is.True);
            if (bothHubsLost)
                Assert.That(Hit(Match.Base(Local.Team).Hub, last, 1800), Is.True);
        });
        await RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
            Assert.That(Match.Members.Values.All(m => m.RespawnAt == null), Is.True);
            if (disconnectWhileWaiting)
                return;
            var ghost = eliminated.AttachedEntity!.Value;
            Assert.That(SEntMan.HasComponent<GhostComponent>(ghost), Is.True);
            Assert.That(SComp<SpaceBlockStatusComponent>(ghost).Deadline, Is.EqualTo(Match.Deadline));
        });
        if (!disconnectWhileWaiting)
            await Server.RemoveDummySession(eliminated);
        await RunTicksSync(5);
        var returning = await Server.AddDummySession(eliminated.Name);
        await RunUntilSynced();
        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.System<GhostSystem>().CanGhostWarp(returning, out var ghost), Is.True);
            Assert.That(SComp<SpaceBlockPlayerComponent>(ghost).Team, Is.EqualTo(Match.Members[returning.UserId].Team));
            Assert.That(SComp<SpaceBlockStatusComponent>(ghost).Deadline, Is.EqualTo(Match.Deadline));
            Assert.That(SComp<SpaceBlockPlayerComponent>(ghost).Watching, Is.True);
            Assert.That(Hit(last, Local.Body!.Value, 250), Is.True);
        });
        await RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.System<MobStateSystem>().IsDead(last), Is.True);
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.PostRound));
            Assert.That(Match.Result, Is.EqualTo(Local.Team == SpaceBlockTeam.Blue ? SpaceBlockResult.Blue : SpaceBlockResult.Red));
        });
    }

    [Test]
    public async Task DynamicUnderdogBonus()
    {
        var ticker = Server.System<ServerGameTicker>();
        var timing = Server.ResolveDependency<IGameTiming>();
        var others = await Server.AddDummySessions(4);
        await RunUntilSynced();
        await Server.WaitPost(() =>
        {
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
        });
        await RunTicksSync(5);
        SpaceBlockMember respawning = default!;
        SpaceBlockHubComponent small = default!, large = default!;
        var leaving = others[0];
        await Server.WaitAssertion(() =>
        {
            var smaller = Match.Red.Members == 2 ? SpaceBlockTeam.Red : SpaceBlockTeam.Blue;
            leaving = others.First(session => Match.Members[session.UserId].Team != smaller);
            respawning = Match.Members.Values.First(m => m.Team == smaller);
            small = SComp<SpaceBlockHubComponent>(Match.Base(smaller).Hub);
            large = SComp<SpaceBlockHubComponent>(Match.Base(Match.Members[leaving.UserId].Team).Hub);
            Assert.That(small.SheetInterval, Is.EqualTo(2.4).Within(0.001));
            Assert.That(large.SheetInterval, Is.EqualTo(3));
            SEntMan.DeleteEntity(respawning.Body!.Value);
        });
        await RunTicksSync(2);
        await Server.WaitAssertion(() =>
            Assert.That((respawning.RespawnAt - timing.CurTime)?.TotalSeconds, Is.InRange(9.4d, 9.6d)));
        await RunSeconds(2.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(small.Steel, Is.EqualTo(61));
            Assert.That(large.Steel, Is.EqualTo(60));
        });
        await Server.RemoveDummySession(leaving);
        await RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(small.SheetInterval, Is.EqualTo(3));
            Assert.That((respawning.RespawnAt - timing.CurTime)?.TotalSeconds, Is.InRange(8.4d, 9d));
        });
        await Server.AddDummySession(leaving.Name);
        await RunUntilSynced();
        await Server.WaitAssertion(() =>
        {
            Assert.That(small.SheetInterval, Is.EqualTo(2.4).Within(0.001));
            Assert.That((respawning.RespawnAt - timing.CurTime)?.TotalSeconds, Is.InRange(6d, 7.1d));
        });
        await RunSeconds(7.2f);
        await Server.WaitAssertion(() => Assert.That(respawning.Body, Is.Not.Null));
    }

    [TestCase(true, true, SpaceBlockResult.Red)]
    [TestCase(false, true, SpaceBlockResult.Blue)]
    [TestCase(false, false, null)]
    public async Task SuddenDeathTimeout(bool downBlue, bool armBlue, SpaceBlockResult? expected)
    {
        var ticker = Server.System<ServerGameTicker>();
        var pricing = Server.System<PricingSystem>();
        await Server.AddDummySessions(3);
        await RunUntilSynced();
        await Server.WaitPost(() =>
        {
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
        });
        await RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            // Equalize the starting appraisals across randomized characters and team uniforms.
            foreach (var member in Match.Members.Values)
            {
                var body = member.Body!.Value;
                SEntMan.EnsureComponent<StaticPriceComponent>(body).Price += 10000 - pricing.GetPrice(body);
                Assert.That(pricing.GetPrice(body), Is.EqualTo(10000).Within(0.001));
            }
            var blue = Match.Members.Values.Where(m => m.Team == SpaceBlockTeam.Blue).ToArray();
            if (downBlue)
                Server.System<MobStateSystem>().ChangeMobState(blue[0].Body!.Value, MobState.Critical);
            if (armBlue)
            {
                var fighter = blue[1].Body!.Value;
                var gun = SSpawnAtPosition("WeaponPistolMk58", SComp<TransformComponent>(fighter).Coordinates);
                SEntMan.EnsureComponent<StaticPriceComponent>(gun).Price = 20000;
                Assert.That(Server.System<SharedHandsSystem>().TryPickup(fighter, gun), Is.True);
                Assert.That(pricing.GetPrice(fighter), Is.GreaterThan(20000));
            }
            SEntMan.DeleteEntity(Match.Blue.Hub);
            SEntMan.DeleteEntity(Match.Red.Hub);
        });
        await RunUntilSynced();
        await Client.WaitAssertion(() =>
        {
            var status = CEntMan.GetComponent<SpaceBlockStatusComponent>(Client.AttachedEntity!.Value);
            Assert.That(status.RedLost && status.BlueLost, Is.True);
            Assert.That(status.Deadline, Is.Not.Null);
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
            var remaining = Match.Deadline - Server.ResolveDependency<IGameTiming>().CurTime;
            Assert.That(remaining?.TotalSeconds, Is.InRange(299d, 300d));
            Match.Deadline = TimeSpan.Zero;
        });
        await RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.PostRound));
            if (expected != null)
                Assert.That(Match.Result, Is.EqualTo(expected));
            else
            {
                Assert.That(Match.Result, Is.AnyOf(SpaceBlockResult.Red, SpaceBlockResult.Blue));
                Assert.That(Match.TimeoutSummary, Does.Contain("coin toss"));
            }
        });
    }

    [Test]
    public async Task SuddenDeathReconnectGrace()
    {
        var ticker = Server.System<ServerGameTicker>();
        var opponent = await Server.AddDummySession();
        await RunUntilSynced();
        await Server.WaitPost(() =>
        {
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
        });
        await RunTicksSync(5);
        await Server.WaitPost(() =>
        {
            SEntMan.DeleteEntity(Match.Blue.Hub);
            SEntMan.DeleteEntity(Match.Red.Hub);
        });
        await Server.RemoveDummySession(opponent);
        await RunSeconds(29);
        await Server.WaitAssertion(() =>
        {
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
            Assert.That(Enemy.ReconnectUntil, Is.Not.Null);
        });
        await RunSeconds(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.PostRound));
            Assert.That(Match.Result, Is.EqualTo(Local.Team == SpaceBlockTeam.Blue ? SpaceBlockResult.Blue : SpaceBlockResult.Red));
        });
    }

    [Test]
    public async Task JoiningAndReconnecting()
    {
        var ticker = Server.System<ServerGameTicker>();
        await Server.WaitPost(() =>
        {
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
        });
        await Pair.RunTicksSync(10);
        var late = await Server.AddDummySession();
        await Pair.RunUntilSynced();
        await Server.WaitPost(() => ticker.MakeJoinGame(late, EntityUid.Invalid));
        await Pair.RunTicksSync(5);
        var body = late.AttachedEntity!.Value;
        await Server.WaitAssertion(() =>
        {
            Assert.That(Match.Members, Has.Count.EqualTo(2));
            Assert.That(Enemy.Body, Is.EqualTo(body));
            Assert.That(SEntMan.HasComponent<RespiratorComponent>(body), Is.False);
            Assert.That(Hit(body, Local.Body!.Value, 1), Is.True);
            SEntMan.DeleteEntity(Match.Base(Enemy.Team).Hub);
        });
        await Pair.RunTicksSync(5);
        await Server.RemoveDummySession(late);
        await Pair.RunTicksSync(10);
        await Server.WaitAssertion(() =>
        {
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
            Assert.That(ticker.DisallowLateJoin, Is.True);
            Assert.That(Enemy.Body, Is.EqualTo(body));
        });
        await Client.WaitAssertion(() =>
        {
            var status = CEntMan.GetComponent<SpaceBlockStatusComponent>(Client.AttachedEntity!.Value);
            Assert.That(status.Deadline, Is.Not.Null);
            Assert.That(status.BlueLost, Is.Not.EqualTo(status.RedLost));
        });

        var returning = await Server.AddDummySession(late.Name);
        var observer = await Server.AddDummySession("spectator");
        await Pair.RunUntilSynced();
        await Server.WaitPost(() => ticker.MakeJoinGame(observer, EntityUid.Invalid));
        await Pair.RunTicksSync(10);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Match.Members, Has.Count.EqualTo(2));
            Assert.That(returning.AttachedEntity, Is.EqualTo(body));
            Assert.That(Enemy.ReconnectUntil, Is.Null);
            var view = SComp<SpaceBlockPlayerComponent>(observer.AttachedEntity!.Value);
            Assert.That(view.Watching, Is.True);
            Assert.That(view.Team, Is.Null);
            Assert.That(Server.System<GhostSystem>().CanGhostWarp(observer, out _), Is.True);
        });
        var oldGhost = observer.AttachedEntity!.Value;
        await Server.RemoveDummySession(observer);
        await Pair.RunTicksSync(5);
        await Server.WaitAssertion(() => Assert.That(SEntMan.EntityExists(oldGhost), Is.False));
        var returningObserver = await Server.AddDummySession(observer.Name);
        await Pair.RunUntilSynced();
        await Server.WaitAssertion(() =>
        {
            Assert.That(Server.System<GhostSystem>().CanGhostWarp(returningObserver, out var ghost), Is.True);
            Assert.That(ghost, Is.Not.EqualTo(oldGhost));
            Assert.That(SComp<SpaceBlockPlayerComponent>(ghost).Team, Is.Null);
            Assert.That(SComp<SpaceBlockStatusComponent>(ghost).Deadline, Is.EqualTo(Match.Deadline));
            Server.System<MobStateSystem>().ChangeMobState(body, MobState.Critical);
        });
        await Pair.RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.PostRound));
            Assert.That(Enemy.Body, Is.EqualTo(body));
            Assert.That(Match.Result, Is.EqualTo(Local.Team == SpaceBlockTeam.Blue ? SpaceBlockResult.Blue : SpaceBlockResult.Red));
        });
    }

    [Test]
    public async Task ConsecutiveMatches()
    {
        var ticker = Server.System<ServerGameTicker>();
        var prefs = Server.ResolveDependency<IServerPreferencesManager>();
        await Server.AddDummySession();
        await Pair.RunUntilSynced();
        await Server.WaitPost(() =>
        {
            Server.CfgMan.SetCVar(CCVars.RoundRestartTime, 1f);
            Server.CfgMan.SetCVar(CCVars.RestrictedNames, false);
            Server.CfgMan.SetCVar(CCVars.ICNameCase, false);
            Server.CfgMan.SetCVar(CCVars.ICRandomCharacters, false);
            var id = Pair.Player!.UserId;
            prefs.SetProfile(id, 0, prefs.GetPreferences(id).SelectedCharacter.WithName("iLya_246")).Wait();
            ticker.SetGamePreset("MoshpitSpaceBlock");
        });

        for (var round = 0; round < 4; round++)
        {
            await Server.WaitPost(() =>
            {
                ticker.ToggleReadyAll(true);
                ticker.StartRound();
            });
            await Pair.RunTicksSync(10);
            await Server.WaitAssertion(() =>
            {
                Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
                Assert.That(ticker.DisallowLateJoin, Is.False);
                Assert.That(Match.Members, Has.Count.EqualTo(2));
                Assert.That(Match.Red.Members, Is.EqualTo(1));
                Assert.That(Match.Blue.Members, Is.EqualTo(1));
                Assert.That(Match.Deadline, Is.Null);
                Assert.That(Match.Result, Is.Null);
                var distance = Vector2.Distance(SComp<TransformComponent>(Match.Red.Grid).LocalPosition,
                    SComp<TransformComponent>(Match.Blue.Grid).LocalPosition);
                Assert.That(distance, Is.InRange(116f, 140f));
                foreach (var member in Match.Members.Values)
                {
                    var body = member.Body!.Value;
                    var home = Match.Base(member.Team);
                    Assert.That(SComp<TransformComponent>(body).GridUid, Is.EqualTo(home.Grid));
                    Assert.That(SComp<PhysicsComponent>(home.Grid).BodyType, Is.EqualTo(BodyType.Dynamic));
                    Assert.That(SEntMan.HasComponent<RespiratorComponent>(body), Is.False);
                    Assert.That(SEntMan.HasComponent<BarotraumaComponent>(body), Is.False);
                    Assert.That(SEntMan.HasComponent<SatiationComponent>(body), Is.False);
                    Assert.That(SComp<TemperatureDamageComponent>(body).ColdDamageThreshold, Is.Zero);
                    Assert.That(Hit(home.Hub, body, 2400), Is.False);
                }
                Assert.That(SComp<MetaDataComponent>(Local.Body!.Value).EntityName, Is.EqualTo("iLya_246"));
            });
            await Client.WaitAssertion(() => Assert.That(CEntMan.HasComponent<SpaceBlockPlayerComponent>(Client.AttachedEntity), Is.True));

            switch (round)
            {
                case 0:
                    // A wipe while the hub stands is recoverable. The old body stays behind.
                    var previous = Pair.Player!.AttachedEntity!.Value;
                    await Server.WaitPost(() => Match.RespawnDelay = TimeSpan.FromSeconds(1));
                    await Pair.WaitClientCommand("suicide");
                    await Pair.RunTicksSync(5);
                    await Server.WaitAssertion(() =>
                    {
                        Assert.That(Local.Body, Is.Null);
                        Assert.That(Local.RespawnAt, Is.Not.Null);
                        Assert.That(SComp<SpaceBlockPlayerComponent>(Pair.Player!.AttachedEntity!.Value).Watching, Is.True);
                    });
                    await Pair.RunTicksSync(65);
                    await Server.WaitAssertion(() =>
                    {
                        Assert.That(SEntMan.EntityExists(previous), Is.True);
                        Assert.That(Local.Body, Is.Not.Null.And.Not.EqualTo(previous));
                        Assert.That(Local.Body, Is.EqualTo(Pair.Player!.AttachedEntity));
                        Assert.That(SEntMan.HasComponent<RespiratorComponent>(Local.Body), Is.False);
                        SEntMan.DeleteEntity(Local.Body!.Value);
                    });
                    await Pair.RunTicksSync(4);
                    await Server.WaitAssertion(() =>
                    {
                        Assert.That(Local.RespawnAt, Is.Not.Null);
                        var hub = Match.Base(Local.Team).Hub;
                        Assert.That(Hit(hub, Enemy.Body!.Value, 1199), Is.True);
                        Assert.That(SEntMan.IsQueuedForDeletion(hub), Is.False);
                        Assert.That(Hit(hub, Enemy.Body.Value, 1), Is.True);
                    });
                    break;
                case 1:
                    await Server.WaitPost(() =>
                    {
                        Match.LastStand = TimeSpan.Zero;
                        SEntMan.DeleteEntity(Match.Red.Hub);
                    });
                    break;
                case 2:
                    await Server.WaitPost(() => SEntMan.DeleteEntity(Match.Blue.Hub));
                    await Pair.RunTicksSync(5);
                    await Server.WaitAssertion(() =>
                    {
                        Assert.That(ticker.DisallowLateJoin, Is.True);
                        var remaining = Match.Deadline - Server.ResolveDependency<IGameTiming>().CurTime;
                        Assert.That(remaining?.TotalSeconds, Is.InRange(119d, 120d));
                        // Both changes are visible to the same rules tick. Sudden death wins the tie.
                        Match.Deadline = TimeSpan.Zero;
                        SEntMan.DeleteEntity(Match.Red.Hub);
                    });
                    await Pair.RunTicksSync(5);
                    await Server.WaitAssertion(() =>
                    {
                        var remaining = Match.Deadline - Server.ResolveDependency<IGameTiming>().CurTime;
                        Assert.That(remaining?.TotalSeconds, Is.InRange(299d, 300d));
                        Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
                        SEntMan.DeleteEntity(Match.Members.Values.Single(m => m.Team == SpaceBlockTeam.Blue).Body!.Value);
                    });
                    break;
                case 3:
                    await Server.WaitPost(() =>
                    {
                        SEntMan.DeleteEntity(Match.Red.Hub);
                        SEntMan.DeleteEntity(Match.Blue.Hub);
                        SEntMan.DeleteEntity(Local.Body!.Value);
                        SEntMan.DeleteEntity(Enemy.Body!.Value);
                    });
                    break;
            }

            await Pair.RunTicksSync(4);
            await Server.WaitAssertion(() =>
            {
                Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.PostRound));
                Assert.That(Match.Result, Is.EqualTo(round switch
                {
                    0 => Local.Team == SpaceBlockTeam.Blue ? SpaceBlockResult.Red : SpaceBlockResult.Blue,
                    1 => SpaceBlockResult.Blue,
                    2 => SpaceBlockResult.Red,
                    _ => SpaceBlockResult.Draw,
                }));
            });
            await Pair.RunTicksSync(90);
            await Server.WaitAssertion(() =>
            {
                Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.PreRoundLobby));
                Assert.That(SEntMan.Count<SpaceBlockRuleComponent>(), Is.Zero);
                Assert.That(SEntMan.Count<SpaceBlockPlayerComponent>(), Is.Zero);
                Assert.That(SEntMan.Count<SpaceBlockHubComponent>(), Is.Zero);
            });
        }
    }
}
