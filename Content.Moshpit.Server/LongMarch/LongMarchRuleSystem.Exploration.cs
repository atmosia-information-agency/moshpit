using System;
using System.Collections.Generic;
using Content.Moshpit.Server.Structures;
using Content.Moshpit.Server.Structures.LongMarch;
using Content.Moshpit.Shared.LongMarch;
using Content.Moshpit.Shared.Structures;
using Content.Server.Construction.Components;
using Content.Shared.Doors.Components;
using Content.Shared.Lathe;
using Content.Shared.Physics;
using Content.Shared.Power.Generator;
using Content.Shared.Wall;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;
using Robust.Shared.Player;

namespace Content.Moshpit.Server.LongMarch;

public sealed partial class LongMarchRuleSystem
{
    [Dependency] private SharedContainerSystem _containers = default!;

    // Shared by overlapping sightlines for one survey only. Revisit tiles after opening doors,
    // dismantling walls and moving a workshop. A remote map reader never refreshes terrain.
    private readonly Dictionary<Vector2i, bool> _sightBlocks = new();

    [SubscribeLocalEvent]
    private void OnChartRead(Entity<LongMarchStatusComponent> reader, ref MarchChartReadEvent args)
    {
        if (reader.Comp.Waiting || !TryComp<ActorComponent>(reader, out var actor) ||
            !MapReader(actor.PlayerSession, out var match, out _) || match.Grid != args.Grid)
            return;

        match.Atlas.Import(args.Chart);
        args.Shared = true;
    }

    private void Explore(LongMarchRuleComponent match)
    {
        if (!TryComp<MapGridComponent>(match.Grid, out var grid))
            return;

        var plan = CompOrNull<InfiniteBuildingComponent>(match.Grid)?.March;
        _sightBlocks.Clear();
        var radius = match.MentalMap.Radius;
        foreach (var member in match.Members.Values)
        {
            if (member.Body is not { } body || member.ReconnectUntil != null || !CanLead(match, member, body) ||
                _containers.IsEntityOrParentInContainer(body) || !HasComp<ActorComponent>(body))
                continue;

            var origin = _transform.GetWorldPosition(body).Floored();
            for (var y = -radius; y <= radius; y++)
            for (var x = -radius; x <= radius; x++)
            {
                if (x * x + y * y > radius * radius)
                    continue;

                // Integer line from the observer to the tile. Include the blocking face itself.
                var dx = Math.Abs(x);
                var dy = Math.Abs(y);
                var error = dx - dy;
                var cell = origin;
                var target = origin + new Vector2i(x, y);
                while (true)
                {
                    if (!_sightBlocks.TryGetValue(cell, out var blocked))
                    {
                        blocked = ObserveCell(match.Atlas, plan, (match.Grid, grid), cell);
                        _sightBlocks.Add(cell, blocked);
                    }
                    if (cell == target || blocked && cell != origin)
                        break;
                    var twice = 2 * error;
                    if (twice > -dy)
                    {
                        error -= dy;
                        cell.X += Math.Sign(x);
                    }
                    if (twice < dx)
                    {
                        error += dx;
                        cell.Y += Math.Sign(y);
                    }
                }
            }
        }
    }

    private bool ObserveCell(MarchAtlas atlas, MarchPlan? plan, Entity<MapGridComponent> grid, Vector2i cell)
    {
        if (_map.GetTileRef(grid, cell).Tile.IsEmpty)
            return true;

        var terrain = MarchMapTile.Passage;
        var opaque = false;
        foreach (var uid in _map.GetAnchoredEntities(grid, cell))
        {
            opaque |= TryComp<OccluderComponent>(uid, out var occluder) && occluder.Enabled;
            if (HasComp<DoorComponent>(uid))
                terrain = MarchMapTile.Door;
            else if (HasComp<WallComponent>(uid))
                terrain = MarchMapTile.Wall;
            else if (TryComp<PhysicsComponent>(uid, out var body) && body.CanCollide &&
                     (body.CollisionLayer & (int) CollisionGroup.Impassable) != 0)
                terrain = (body.CollisionLayer & (int) CollisionGroup.Opaque) == 0 ? MarchMapTile.Window : MarchMapTile.Wall;
            else if (terrain == MarchMapTile.Passage && (HasComp<MachineComponent>(uid) ||
                     HasComp<PortableGeneratorComponent>(uid) || HasComp<LatheComponent>(uid)))
                terrain = MarchMapTile.Machine;
        }
        if (terrain == MarchMapTile.Passage && plan != null)
            terrain = plan.RoomFloor(cell);
        atlas.Remember(cell, terrain);
        return opaque;
    }
}
