using System;
using System.Numerics;
using Content.Moshpit.Shared.SpaceBlock;
using Content.Server.NPC.HTN;
using Content.Shared.NPC.Prototypes;
using Content.Shared.NPC.Systems;
using Content.Shared.Power;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Moshpit.Server.SpaceBlock;

public sealed partial class SpaceBlockRuleSystem
{
    [Dependency] private NpcFactionSystem _factions = default!;
    [Dependency] private HTNSystem _htn = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    private const int WallRadius = 7; // Leave the outermost tile of the 17x17 deck walkable.

    private static ProtoId<NpcFactionPrototype> TeamFaction(SpaceBlockTeam team) =>
        team == SpaceBlockTeam.Red ? "SpaceBlockRed" : "SpaceBlockBlue";

    private void SetUpDefenses(SpaceBlockBase home)
    {
        var team = Comp<SpaceBlockHubComponent>(home.Hub).Team;
        EntProtoId airlock = team == SpaceBlockTeam.Red
            ? "MoshpitSpaceBlockAirlockRed" : "MoshpitSpaceBlockAirlockBlue";
        for (var x = -WallRadius; x <= WallRadius; x++)
        for (var y = -WallRadius; y <= WallRadius; y++)
        {
            if (Math.Max(Math.Abs(x), Math.Abs(y)) != WallRadius)
                continue;
            var position = new EntityCoordinates(home.Grid, home.HubPosition + new Vector2(x, y));
            SpawnAtPosition(x == 0 || y == 0 ? airlock : "WallSolid", position);
        }

        home.Sentry = SpawnAtPosition("MoshpitSpaceBlockSentry",
            new EntityCoordinates(home.Grid, home.HubPosition - Vector2.UnitY));
        _factions.AddFaction(home.Sentry, TeamFaction(team));
        Comp<SpaceBlockSentryComponent>(home.Sentry).Hub = home.Hub;
        _appearance.SetData(home.Sentry, PowerDeviceVisuals.Powered, true);
    }

    private void DisableSentry(SpaceBlockBase home)
    {
        if (Gone(home.Sentry) || !TryComp<HTNComponent>(home.Sentry, out var htn))
            return;

        _htn.SetHTNEnabled((home.Sentry, htn), false);
        _appearance.SetData(home.Sentry, PowerDeviceVisuals.Powered, false);
    }
}
