using System;
using System.Collections.Generic;
using System.Numerics;
using Content.Moshpit.Shared.Interaction;
using Content.Shared.Interaction;
using Content.Shared.Tiles;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.Moshpit.Client.Interaction;

public sealed partial class FloorDragInputSystem : EntitySystem
{
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private FloorDragSystem _floors = default!;

    private static readonly TimeSpan BuildInterval = TimeSpan.FromSeconds(0.1);
    private readonly HashSet<(EntityUid Grid, Vector2i Cell)> _attempted = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<FloorTileComponent, HeldUseStartEvent>(OnStart);
        SubscribeLocalEvent<FloorTileComponent, HeldUseRepeatEvent>(OnRepeat);
    }

    private void OnStart(Entity<FloorTileComponent> item, ref HeldUseStartEvent args)
    {
        if (args.RepeatDelay != null)
            return;

        args.RepeatDelay = BuildInterval;
        _attempted.Clear();
        // Normal interaction owns the initial press. Record its actual coordinates before the
        // mouse moves, but don't skip a distant bridge cell that the player hasn't reached yet.
        var click = args.Coordinates.AlignWithClosestGridTile();
        if (TryComp<MapGridComponent>(click.EntityId, out var grid) &&
            _transform.InRange(Transform(args.User).Coordinates, args.Coordinates, SharedInteractionSystem.InteractionRange))
        {
            var cell = _map.CoordinatesToTile(click.EntityId, grid, click);
            _attempted.Add((click.EntityId, cell));
        }
    }

    private void OnRepeat(Entity<FloorTileComponent> item, ref HeldUseRepeatEvent args)
    {
        if (args.RepeatDelay != null)
            return;

        if (args.Aim.LengthSquared() <= SharedInteractionSystem.InteractionRangeSquared)
        {
            var target = _transform.ToCoordinates(args.Cursor).AlignWithClosestGridTile();
            if (TryComp<MapGridComponent>(target.EntityId, out var grid))
                Paint(item, (target.EntityId, grid), _map.CoordinatesToTile(target.EntityId, grid, target), ref args);
            return;
        }

        var xform = Transform(args.User);
        if (xform.GridUid is not { } current || !TryComp<MapGridComponent>(current, out var mapGrid))
            return;

        // Aim far ahead to build a straight path while walking, including on a moving grid.
        var local = Vector2.TransformNormal(args.Aim, _transform.GetInvWorldMatrix(current));
        var step = MathF.Abs(local.X) >= MathF.Abs(local.Y)
            ? new Vector2i(Math.Sign(local.X), 0)
            : new Vector2i(0, Math.Sign(local.Y));
        var cell = _transform.GetGridTilePositionOrDefault((args.User, xform), mapGrid) + step;
        Paint(item, (current, mapGrid), cell, ref args);
    }

    private void Paint(EntityUid item, Entity<MapGridComponent> grid, Vector2i cell, ref HeldUseRepeatEvent args)
    {
        var key = (grid.Owner, cell);
        // A use can consume the item without changing the turf, so remember attempts until release.
        if (_attempted.Contains(key) || !_floors.CanBuild(args.User, item, grid, cell, out var baseTile))
            return;

        _attempted.Add(key);
        args.RepeatDelay = BuildInterval;
        RaisePredictiveEvent(new FloorDragEvent(GetNetEntity(grid), cell, GetNetEntity(item), baseTile));
    }
}
