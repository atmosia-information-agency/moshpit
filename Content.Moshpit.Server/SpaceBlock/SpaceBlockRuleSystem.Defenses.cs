using System;
using System.Numerics;
using Content.Moshpit.Shared.SpaceBlock;
using Content.Shared.Physics;
using Content.Shared.Power;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.Moshpit.Server.SpaceBlock;

public sealed partial class SpaceBlockRuleSystem
{
    [Dependency] private SharedGunSystem _guns = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    private const int WallRadius = 7; // Leave the outermost tile of the 17x17 deck walkable.

    private void SetUpDefenses(SpaceBlockBase home)
    {
        EntProtoId airlock = Comp<SpaceBlockHubComponent>(home.Hub).Team == SpaceBlockTeam.Red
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
        _appearance.SetData(home.Sentry, PowerDeviceVisuals.Powered, true);
    }

    private void DefendBase(SpaceBlockRuleComponent match, SpaceBlockTeam team)
    {
        var home = match.Base(team);
        var sentry = home.Sentry;
        if (home.Lost || Timing.CurTime < home.NextScan)
            return;

        home.NextScan = Timing.CurTime + TimeSpan.FromSeconds(0.1);
        if (Gone(sentry) || !TryComp<GunComponent>(sentry, out var gun) || !_guns.CanShoot(gun) ||
            Transform(sentry) is not { Anchored: true } mount || mount.GridUid != home.Grid)
            return;

        // Work in deck coordinates so the defended area moves and rotates with the hub.
        var origin = _transform.GetMapCoordinates(sentry);
        const float range = 10f;
        var nearest = range * range;
        EntityUid? target = null;
        foreach (var member in match.Members.Values)
        {
            if (member.Team == team || member.Body is not { } body || Gone(body) ||
                !_mobs.IsAlive(body) ||
                !TryComp<SpaceBlockPlayerComponent>(body, out var player) || player.ProtectionUntil > Timing.CurTime)
                continue;

            var pose = Transform(body);
            if (pose.ParentUid != home.Grid)
                continue;
            var offset = Vector2.Abs(pose.LocalPosition - home.HubPosition);
            if (Math.Max(offset.X, offset.Y) >= WallRadius)
                continue;

            var position = _transform.GetMapCoordinates(body);
            var distance = Vector2.DistanceSquared(origin.Position, position.Position);
            if (distance > nearest || !_interaction.InRangeUnobstructed(origin, position, range,
                    CollisionGroup.Opaque | CollisionGroup.BulletImpassable, uid => uid == sentry || uid == body))
                continue;
            nearest = distance;
            target = body;
        }

        if (target is not { } enemy)
            return;
        var aim = _transform.GetMapCoordinates(enemy).Position - origin.Position;
        _transform.SetWorldRotation(sentry, aim.ToWorldAngle());
        _guns.AttemptShoot(sentry, (sentry, gun), Transform(enemy).Coordinates, enemy);
    }
}
