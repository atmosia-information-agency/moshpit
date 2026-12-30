#nullable enable
using System.Linq;
using Content.Client.UserInterface.Controls;
using Content.IntegrationTests.Tests.Interaction;
using Content.Moshpit.Server.SpaceBlock;
using Content.Moshpit.Shared.SpaceBlock;
using Content.Server.Power.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Construction.Prototypes;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.RCD;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed class SpaceBlockAirlockTest : InteractionTest
{
    [TestPrototypes]
    private const string AccessLevels = """
        - type: accessLevel
          id: TestBuilderRed
        - type: accessLevel
          id: TestBuilderBlue
        - type: entity
          id: TestBuilderBoard
          parent: DoorElectronics
          components:
          - type: AccessReader
            access: [[TestBuilderBlue]]
        """;

    private void JoinTeam(EntityUid player, SpaceBlockTeam team)
    {
        var member = SEntMan.EnsureComponent<SpaceBlockPlayerComponent>(player);
        member.Team = team;
        member.Access = team == SpaceBlockTeam.Red ? "TestBuilderRed" : "TestBuilderBlue";
        if (!SEntMan.HasComponent<ProgramBuiltAirlocksComponent>(player))
        {
            SEntMan.AddComponent(player, new ProgramBuiltAirlocksComponent
            {
                FinishingNodes = new()
                {
                    ["Airlock"] = ["electronics", "glassElectronics"],
                    ["AirlockShuttle"] = ["skeletonSilver", "skeletonGlass"],
                },
                SelfPowered = true,
            });
        }
        SEntMan.Dirty(player, member);
    }

    private async Task CheckDoor(EntityUid door, SpaceBlockTeam team)
    {
        await RunSeconds(1);
        var netDoor = FromServer(door);
        await Client.WaitAssertion(() =>
        {
            var clientDoor = CEntMan.GetEntity(netDoor);
            Assert.That(CComp<AirlockComponent>(clientDoor).Powered, Is.True);
            Assert.That(Client.System<SharedDoorSystem>().CanOpen(clientDoor, user: CPlayer), Is.True);
            var access = Client.System<AccessReaderSystem>();
            Assert.That(access.GetMainAccessReader(clientDoor, out var board), Is.True);
            var member = CComp<SpaceBlockPlayerComponent>(CPlayer);
            Assert.That(member.Team, Is.EqualTo(team));
            Assert.That(board!.Value.Comp.AccessListsOriginal!.Single().Single(), Is.EqualTo(member.Access));
        });
        await Server.WaitAssertion(() =>
        {
            var receiver = SComp<ApcPowerReceiverComponent>(door);
            Assert.That(receiver.NeedsPower, Is.False);
            Assert.That(receiver.Load, Is.Zero);
            Assert.That(SComp<AirlockComponent>(door).Powered, Is.True);
            Assert.That(SComp<DoorComponent>(door).BumpOpen, Is.True);

            var teammate = SSpawnAtPosition(PlayerPrototype, SEntMan.GetCoordinates(PlayerCoords));
            var enemy = SSpawnAtPosition(PlayerPrototype, SEntMan.GetCoordinates(PlayerCoords));
            JoinTeam(teammate, team);
            JoinTeam(enemy, team == SpaceBlockTeam.Red ? SpaceBlockTeam.Blue : SpaceBlockTeam.Red);
            var doors = Server.System<SharedDoorSystem>();
            Assert.That(doors.CanOpen(door, user: SPlayer), Is.True);
            Assert.That(doors.CanOpen(door, user: teammate), Is.True);
            Assert.That(doors.CanOpen(door, user: enemy), Is.False);

            // The installed board remains configurable after construction.
            var access = Server.System<AccessReaderSystem>();
            Assert.That(access.GetMainAccessReader(door, out var board), Is.True);
            Assert.That(board!.Value.Owner, Is.Not.EqualTo(door));
            access.TryClearAccesses(board.Value);
            Assert.That(doors.CanOpen(door, user: enemy), Is.True);
        });
    }

    [TestCase("Airlock", false, false)]
    [TestCase("AirlockGlass", false, true)]
    [TestCase("AirlockShuttle", true, false)]
    [TestCase("AirlockGlassShuttle", true, true)]
    public async Task TeamOfFinisherOwnsAirlock(string prototype, bool docking, bool glass)
    {
        await Server.WaitPost(() => JoinTeam(SPlayer, SpaceBlockTeam.Blue));
        await StartConstruction(prototype);
        if (docking)
        {
            await Interact(("Plasteel", 2), Wrench, "TestBuilderBoard", (Cable, 5),
                ("Plasteel", 2), Wrench, Weld, ("Silver", 2));
            if (glass)
                await InteractUsing(RGlass, 2);
        }
        else
        {
            await Interact((Steel, 4), Wrench, (Cable, 5), "TestBuilderBoard");
            if (glass)
                await Interact(RGlass, RGlass);
        }

        await Server.WaitPost(() => JoinTeam(SPlayer, SpaceBlockTeam.Red));
        await InteractUsing(Screw);
        AssertPrototype(prototype);
        await CheckDoor(STarget!.Value, SpaceBlockTeam.Red);
    }

    [Test]
    public async Task QuickBuildAirlock()
    {
        await Server.WaitPost(() =>
        {
            JoinTeam(SPlayer, SpaceBlockTeam.Blue);
            foreach (var item in new[] { "SheetSteel10", Wrench, "CableApcStack10", "DoorElectronics", Screw })
                SSpawnAtPosition(item, SEntMan.GetCoordinates(PlayerCoords));
        });
        await RunTicks(4);
        await Client.WaitPost(() =>
        {
            CConSys.QuickBuild = true;
            ProtoId<ConstructionPrototype> prototype = "Airlock";
            CConSys.SpawnGhost(CProtoMan.Index(prototype), CEntMan.GetCoordinates(TargetCoords), Direction.South);
        });
        await RunSeconds(8);
        var menu = GetWindow<SimpleRadialMenu>();
        await ClickControl(menu.Children.SelectMany(c => c.Children).OfType<RadialMenuButton>().Single());
        await RunSeconds(6);
        await CheckDoor(await FindEntity("Airlock"), SpaceBlockTeam.Blue);
    }

    [TestCase("Airlock")]
    [TestCase("AirlockGlass")]
    public async Task RcdAirlock(string prototype)
    {
        await Server.WaitPost(() => JoinTeam(SPlayer, SpaceBlockTeam.Blue));
        var rcd = await PlaceInHands("RCD");
        await UseInHand();
        await RunTicks(3);
        await SendBui(RcdUiKey.Key, new RCDSystemMessage(prototype), rcd);
        await CloseBui(RcdUiKey.Key, rcd);
        await Interact(null, TargetCoords);
        await CheckDoor(await FindEntity(prototype), SpaceBlockTeam.Blue);
    }

    [Test]
    public async Task PowerWithoutTeamAccess()
    {
        await Server.WaitPost(() => SEntMan.AddComponent(SPlayer, new ProgramBuiltAirlocksComponent
        {
            FinishingNodes = new() { ["Airlock"] = ["electronics"] },
            SelfPowered = true,
        }));
        await StartConstruction("Airlock");
        await Interact((Steel, 4), Wrench, (Cable, 5), "DoorElectronics", Screw);
        AssertPrototype("Airlock");
        await Server.WaitAssertion(() =>
        {
            var receiver = SComp<ApcPowerReceiverComponent>(STarget!.Value);
            Assert.That(receiver.NeedsPower, Is.False);
            Assert.That(receiver.Load, Is.Zero);
        });
    }

    [Test]
    public async Task OrdinaryConstructionKeepsStationPowerAndAccess()
    {
        await StartConstruction("Airlock");
        await Interact((Steel, 4), Wrench, (Cable, 5), "DoorElectronics", Screw);
        AssertPrototype("Airlock");
        var door = STarget!.Value;
        await Server.WaitAssertion(() =>
        {
            Assert.That(SComp<ApcPowerReceiverComponent>(door).NeedsPower, Is.True);
            Assert.That(Server.System<SharedDoorSystem>().HasAccess(door, SPlayer), Is.True);
        });
    }
}
