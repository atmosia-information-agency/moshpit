using System.Numerics;
using Content.Client.Resources;
using Content.Client.Shuttles.UI;
using Content.Shared.Shuttles.Components;
using Content.Shared.Shuttles.UI.MapObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.ResourceManagement;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;

namespace Content.Client.Shuttles.Systems;

/// <summary>Raised on the viewer and then the mass scanner. Null means unrestricted range.</summary>
[ByRefEvent]
public record struct GetRadarRangeEvent(RadarRangeLimitComponent Limit, float? Radius, bool IsViewer);

public sealed partial class ShuttleSystem
{
    [Dependency] private IResourceCache _resource = default!;
    [Dependency] private IPlayerManager _players = default!;

    public readonly record struct RadarRange(MapCoordinates Center, EntityUid? OwnGrid, float Radius);

    public RadarRange? GetRadarRange(EntityCoordinates? origin, EntityUid? massScanner = null)
    {
        if (origin is not { } coords || !TryComp(coords.EntityId, out TransformComponent? source) ||
            !TryComp<RadarRangeLimitComponent>(source.MapUid, out var limit))
            return null;

        var ev = new GetRadarRangeEvent(limit, limit.Range, true);
        if (_players.LocalEntity is { } viewer)
            RaiseLocalEvent(viewer, ref ev);
        if (ev.Radius != null && massScanner is { } scanner)
        {
            ev.IsViewer = false;
            RaiseLocalEvent(scanner, ref ev);
        }

        return ev.Radius is { } radius
            ? new RadarRange(XformSystem.ToMapCoordinates(coords), source.GridUid, radius)
            : null;
    }

    public bool CanDetectGrid(RadarRange? range, EntityUid grid) => CanDetectGrid(range, grid, out _);

    /// <summary>
    /// On range-limited maps, measure to the nearest point of any occupied tile on the other grid.
    /// Leave the usual center-distance label in place when there is no range limit.
    /// </summary>
    public bool CanDetectGrid(RadarRange? range, EntityUid grid, out float? tileDistance)
    {
        tileDistance = null;
        if (range is not { } scan || grid == scan.OwnGrid)
            return true;

        if (!TryComp(grid, out TransformComponent? target) || target.MapID != scan.Center.MapId ||
            !TryComp<MapGridComponent>(grid, out var mapGrid))
            return false;

        // Work in tile coordinates so rotated grids and empty corners get the same circular cutoff.
        var origin = Maps.WorldToLocal(grid, mapGrid, scan.Center.Position) / mapGrid.TileSize;
        var radius = scan.Radius / mapGrid.TileSize;
        var bounds = mapGrid.LocalAABB;
        var lowerBound = Vector2.DistanceSquared(origin, bounds.ClosestPoint(origin));
        if (lowerBound > radius * radius)
            return false;

        // The tile enumerator excludes boxes that only touch the query boundary. Include the
        // next row on each side so a tile exactly at maximum range still registers.
        var extent = new Vector2(radius + 1);
        var area = bounds.Intersect(new Box2(origin - extent, origin + extent));
        var nearest = float.PositiveInfinity;
        foreach (var tile in Maps.GetLocalTilesIntersecting(grid, mapGrid, area))
        {
            var min = (Vector2) tile.GridIndices;
            var closest = Vector2.Clamp(origin, min, min + Vector2.One);
            nearest = MathF.Min(nearest, Vector2.DistanceSquared(origin, closest));
            if (nearest <= lowerBound)
                break;
        }

        if (nearest > radius * radius)
            return false;

        tileDistance = MathF.Sqrt(nearest) * mapGrid.TileSize;
        return true;
    }

    /// <summary>
    /// Gets the parallax to use for the specified map or uses the fallback if not available.
    /// </summary>
    public Texture GetTexture(Entity<ShuttleMapParallaxComponent?> entity)
    {
        if (!Resolve(entity, ref entity.Comp, false))
        {
            return _resource.GetTexture(ShuttleMapParallaxComponent.FallbackTexture);
        }

        return _resource.GetTexture(entity.Comp.TexturePath);
    }

    /// <summary>
    /// Gets the map coordinates of a map object.
    /// </summary>
    public MapCoordinates GetMapCoordinates(IMapObject mapObj)
    {
        switch (mapObj)
        {
            case ShuttleBeaconObject beacon:
                return XformSystem.ToMapCoordinates(GetCoordinates(beacon.Coordinates));
            case ShuttleExclusionObject exclusion:
                return XformSystem.ToMapCoordinates(GetCoordinates(exclusion.Coordinates));
            case GridMapObject grid:
                var gridXform = Transform(grid.Entity);

                if (HasComp<MapComponent>(grid.Entity))
                {
                    return new MapCoordinates(gridXform.LocalPosition, gridXform.MapID);
                }

                Entity<PhysicsComponent?, TransformComponent?> gridEnt = (grid.Entity, null, gridXform);
                return new MapCoordinates(Maps.GetGridPosition(gridEnt), gridXform.MapID);
            default:
                throw new ArgumentOutOfRangeException();
        }
    }
}
