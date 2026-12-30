#nullable enable
using System.Linq;
using System.Numerics;
using Content.Moshpit.Server.SpaceBlock;
using Content.Moshpit.Shared.Interaction;
using Content.Server.GameTicking;
using Content.Shared.Eye.Blinding.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Light.Components;
using Content.Shared.Maps;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Pinpointer;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Shuttles.Components;
using Content.Shared.Stacks;
using Content.Shared.Temperature.Components;
using Content.Shared.Temperature.Systems;
using Content.Shared.Tools.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed partial class SpaceBlockTest
{
    [TestPrototypes]
    private const string PlatformPrototypes = """
        - type: entity
          id: TestSpaceBlockDeckhand
          parent: MobHuman
          components:
          - type: VacuumSurvival
          - type: ColdSurvival
          - type: TemperatureSpeed
            thresholds:
              270: 0.5
          - type: SpawnSprintSpeed
            speed: 7
          - type: EyeProtection
            protectionTime: 4

        - type: entity
          id: TestSpaceBlockPack
          parent: ClothingBackpackDuffel
          components:
          - type: ClothingSpeedModifier
            sprintModifier: 0.75

        - type: entity
          id: TestSpaceBlockWelder
          parent: Welder
          components:
          - type: RequiresEyeProtection
            statusEffectTime: 3

        - type: startingGear
          id: TestSpaceBlockTrackingGear
          equipment:
            pocket2: TestSpaceBlockTracker

        - type: entity
          id: TestSpaceBlockTracker
          parent: PinpointerBase
          components:
          - type: HubPinpointer
            activate: true
            targetHome: false

        - type: entity
          id: TestSpaceBlockBridgeSupports
          parent: BaseItem
          components:
          - type: Stack
            stackType: MetalRod
            count: 5
            maxCountOverride: 5
          - type: FloorTile
            outputs: [Lattice]

        - type: entity
          id: TestSpaceBlockBridgeTiles
          parent: BaseItem
          components:
          - type: Stack
            stackType: FloorTileSteel
            count: 3
            maxCountOverride: 3
          - type: FloorTile
            outputs: [Plating]
        """;

    private Entity<MapGridComponent> CreateIsolatedDeck(int width, int height)
    {
        // Reserve a strip outside the wreck field and any earlier test decks. Only move the return boundary.
        var boundary = SEntMan.AllEntities<SpaceBlockBoundaryComponent>().Single().Comp;
        var position = new Vector2(MathF.Ceiling(boundary.Center.X + boundary.Radius) + 64, MathF.Round(boundary.Center.Y));
        boundary.Radius += 128;
        var maps = Server.System<SharedMapSystem>();
        var grid = maps.CreateGridEntity(SComp<TransformComponent>(Match.Red.Grid).MapID);
        Server.System<SharedTransformSystem>().SetWorldPosition(grid.Owner, position);
        var tile = new Tile(Server.ResolveDependency<ITileDefinitionManager>()["Plating"].TileId);
        for (var x = 0; x < width; x++)
        for (var y = 0; y < height; y++)
            maps.SetTile(grid, new Vector2i(x, y), tile);
        return grid;
    }

    [Test]
    public async Task ColdDeckPreservesMovementSpeed()
    {
        var ticker = Server.System<ServerGameTicker>();
        EntityUid body = default;
        await Server.WaitPost(() =>
        {
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
            var deck = CreateIsolatedDeck(1, 1);
            body = SSpawnAtPosition("TestSpaceBlockDeckhand", new EntityCoordinates(deck.Owner, 0.5f, 0.5f));
            var temp = SComp<TemperatureComponent>(body);
            Server.System<SharedTemperatureSystem>().ChangeHeat((body, temp),
                (238f - temp.Temperature) * temp.HeatCapacity, ignoreHeatResistance: true);
        });
        // Allow the normal one-second delay for a temperature slowdown to take effect.
        await RunSeconds(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<TemperatureComponent>(body).Temperature, Is.LessThan(270));
            var speed = SComp<MovementSpeedModifierComponent>(body);
            Assert.That(speed.WalkSpeedModifier, Is.EqualTo(1f));
            Assert.That(speed.CurrentSprintSpeed, Is.EqualTo(7f));
            var bag = SSpawnAtPosition("TestSpaceBlockPack", SComp<TransformComponent>(body).Coordinates);
            Assert.That(Server.System<InventorySystem>().TryEquip(body, bag, "back", force: true), Is.True);
            Assert.That(speed.SprintSpeedModifier, Is.EqualTo(0.75f));
        });
    }

    [Test]
    public async Task PinpointerTracksEnemyHubUntilDestroyed()
    {
        await StartDefenseRound();
        await Server.WaitPost(() =>
        {
            // Issue the test gear through the normal spawn path, including subsequent replacements.
            Match.Red.Gear = Match.Blue.Gear = "TestSpaceBlockTrackingGear";
            Match.RespawnDelay = TimeSpan.Zero;
            Match.LastStand = TimeSpan.FromMinutes(1);
            SEntMan.DeleteEntity(Local.Body!.Value);
            SEntMan.DeleteEntity(Enemy.Body!.Value);
        });
        await RunTicksSync(5);
        var inventory = Server.System<InventorySystem>();
        var transform = Server.System<SharedTransformSystem>();
        EntityUid FindPointer(SpaceBlockMember member)
        {
            Assert.That(inventory.TryGetSlotEntity(member.Body!.Value, "pocket2", out var item), Is.True);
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
            Assert.That(pin.HasTarget, Is.True);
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
        await RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            var replacement = FindPointer(Local);
            Assert.That(replacement, Is.Not.EqualTo(pointer));
            Assert.That(SComp<PinpointerComponent>(replacement).Target, Is.Null);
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
            var previous = Server.CfgMan.GetCVar(SpaceBlockCVars.FixedBases);
            try
            {
                Server.CfgMan.SetCVar(SpaceBlockCVars.FixedBases, fixedBases);
                ticker.SetGamePreset("MoshpitSpaceBlock");
                ticker.ToggleReadyAll(true);
                ticker.StartRound();
            }
            finally
            {
                Server.CfgMan.SetCVar(SpaceBlockCVars.FixedBases, previous);
            }

            // Give the helm, pilot and thruster their own strip with clear exhaust to the north.
            var grid = Match.Base(Local.Team).Grid;
            var maps = Server.System<SharedMapSystem>();
            var deck = SComp<MapGridComponent>(grid);
            var north = maps.GetAllTiles(grid, deck).MaxBy(tile => tile.GridIndices.Y);
            for (var i = 1; i <= 3; i++)
                maps.SetTile((grid, deck), north.GridIndices + new Vector2i(0, i), north.Tile);
            var helm = maps.GridTileToLocal(grid, deck, north.GridIndices + Vector2i.Up);
            console = SSpawnAtPosition("ComputerShuttle", helm);
            var thruster = SSpawnAtPosition("Thruster", helm.Offset(2 * Vector2.UnitY));
            var power = Server.System<SharedPowerReceiverSystem>();
            power.SetNeedsPower(console, false);
            power.SetNeedsPower(thruster, false);
            transform.SetCoordinates(Local.Body!.Value, helm.Offset(Vector2.UnitY));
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
            var starters = Sites.Starters;
            var perTeam = starters.Flanks.Length + starters.Outer.Length;
            Assert.That(wrecks, Has.Length.EqualTo(2 * perTeam + 1 + Sites.Field.Loaded.Count));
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
            var position = SComp<TransformComponent>(Local.Body!.Value).Coordinates;
            var user = SSpawnAtPosition("TestSpaceBlockDeckhand", position);
            var welder = SSpawnAtPosition("TestSpaceBlockWelder", position);
            Assert.That(Server.System<SharedHandsSystem>().TryPickup(user, welder));
            Assert.That(Server.System<ItemToggleSystem>().TryActivate(welder, user));
            var attempt = new ToolUseAttemptEvent(user, 1);
            SEntMan.EventBus.RaiseLocalEvent(welder, attempt);
            Assert.That(attempt.Cancelled, Is.False);
            Assert.That(SComp<BlindableComponent>(user).EyeDamage, Is.Zero);

            SEntMan.RemoveComponent<EyeProtectionComponent>(user);
            var unprotected = new ToolUseAttemptEvent(user, 1);
            SEntMan.EventBus.RaiseLocalEvent(welder, unprotected);
            Assert.That(SComp<BlindableComponent>(user).EyeDamage, Is.Positive);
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
        var edge = Vector2i.Right;
        await Server.WaitAssertion(() =>
        {
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
            body = Local.Body!.Value;
            var deck = CreateIsolatedDeck(1, 1);
            grid = deck.Owner;
            netGrid = SEntMan.GetNetEntity(grid);
            var position = maps.GridTileToLocal(grid, deck.Comp, Vector2i.Zero);
            transform.SetCoordinates(body, position);
            rods = SSpawnAtPosition("TestSpaceBlockBridgeSupports", position);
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
        await Server.WaitAssertion(() =>
        {
            Assert.That(stacks.GetCount(rods), Is.EqualTo(5));
            var next = maps.GetTileRef(grid, SComp<MapGridComponent>(grid), edge + Vector2i.Right);
            Assert.That(next.Tile.IsEmpty, Is.True);
        });
        await Drag(edge);
        await Drag(edge);
        await Server.WaitAssertion(() =>
        {
            Assert.That(stacks.GetCount(rods), Is.EqualTo(4));
            var mapGrid = SComp<MapGridComponent>(grid);
            Assert.That(Server.System<TurfSystem>().GetContentTileDefinition(maps.GetTileRef(grid, mapGrid, edge)).ID,
                Is.EqualTo("Lattice"));
            transform.SetCoordinates(body, maps.GridTileToLocal(grid, mapGrid, edge));
        });
        await Drag(edge + Vector2i.Right);
        await Server.WaitAssertion(() =>
        {
            Assert.That(stacks.GetCount(rods), Is.EqualTo(3));
            Assert.That(hands.TryDrop(body, rods), Is.True);
            var tile = SSpawnAtPosition("TestSpaceBlockBridgeTiles", SComp<TransformComponent>(body).Coordinates);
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
}
