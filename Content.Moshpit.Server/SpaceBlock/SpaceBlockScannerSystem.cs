using System;
using System.Collections.Generic;
using System.Numerics;
using Content.Server.Popups;
using Content.Shared.Interaction;
using Content.Shared.Maps;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Serialization.Manager.Attributes;
using Robust.Shared.Timing;

namespace Content.Moshpit.Server.SpaceBlock;

[RegisterComponent]
public sealed partial class SpaceBlockScannerComponent : Component
{
    [DataField] public float Range = 40;
    [DataField] public TimeSpan Cooldown = TimeSpan.FromSeconds(0.6);
    public TimeSpan NextScan;
}

public sealed partial class SpaceBlockScannerSystem : EntitySystem
{
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private IGameTiming _timing = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SpaceBlockScannerComponent, AfterInteractEvent>(OnScan);
    }

    private void OnScan(Entity<SpaceBlockScannerComponent> scanner, ref AfterInteractEvent args)
    {
        if (args.Handled || scanner.Comp.NextScan > _timing.CurTime)
            return;

        var user = Transform(args.User);
        var start = _transform.GetMapCoordinates(user);
        var target = _transform.ToMapCoordinates(args.ClickLocation);
        if (start.MapId != target.MapId || start.Position == target.Position)
            return;

        args.Handled = true;
        scanner.Comp.NextScan = _timing.CurTime + scanner.Comp.Cooldown;
        var hit = Scan(start, user.GridUid, target.Position - start.Position, scanner.Comp.Range);
        var message = hit is { } result
            ? Loc.GetString("spaceblock-scan-hit", ("tile", Loc.GetString(result.Tile.Name)), ("distance", result.Distance.ToString("0.0")))
            : Loc.GetString("spaceblock-scan-miss", ("range", scanner.Comp.Range));
        _popup.PopupEntity(message, args.User, args.User);
    }

    public (ContentTileDefinition Tile, float Distance)? Scan(MapCoordinates start, EntityUid? skip, Vector2 aim, float range)
    {
        var direction = Vector2.Normalize(aim);
        if (!float.IsFinite(direction.X) || !float.IsFinite(direction.Y) || direction == Vector2.Zero)
            return null;

        var grids = new List<Entity<MapGridComponent>>();
        var bounds = Box2.FromTwoPoints(start.Position, start.Position + direction * range).Enlarged(0.001f);
        _map.FindGridsIntersecting(start.MapId, bounds, ref grids, approx: true, includeMap: false);
        ContentTileDefinition? nearest = null;
        foreach (var grid in grids)
        {
            if (grid.Owner == skip)
                continue;

            // Traverse grid boundaries in increasing distance, including short crossings at tile corners.
            // Measure along the ray in world metres even when the grid is rotated.
            var inverse = _transform.GetInvWorldMatrix(grid.Owner);
            var origin = Vector2.Transform(start.Position, inverse) / grid.Comp.TileSize;
            var velocity = Vector2.TransformNormal(direction, inverse) / grid.Comp.TileSize;
            var cell = new Vector2i((int) MathF.Floor(origin.X), (int) MathF.Floor(origin.Y));
            var stepX = Math.Sign(velocity.X);
            var stepY = Math.Sign(velocity.Y);
            var deltaX = MathF.Abs(1 / velocity.X);
            var deltaY = MathF.Abs(1 / velocity.Y);
            var nextX = FirstBoundary(origin.X - cell.X, stepX, deltaX);
            var nextY = FirstBoundary(origin.Y - cell.Y, stepY, deltaY);
            var distance = 0f;
            while (distance <= range)
            {
                // Lattice is exposed to space but still occupies a tile.
                var tile = _map.GetTileRef(grid, cell);
                if (!tile.Tile.IsEmpty)
                {
                    nearest = _turf.GetContentTileDefinition(tile);
                    range = distance;
                    break;
                }

                distance = MathF.Min(nextX, nextY);
                if (nextX == distance)
                {
                    cell.X += stepX;
                    nextX += deltaX;
                }
                if (nextY == distance)
                {
                    cell.Y += stepY;
                    nextY += deltaY;
                }
            }
        }

        return nearest == null ? null : (nearest, range);
    }

    private static float FirstBoundary(float fraction, int step, float delta) =>
        step == 0 ? float.PositiveInfinity : (step > 0 ? 1 - fraction : fraction) * delta;
}
