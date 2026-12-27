using System;
using Content.Shared.CombatMode;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Maps;
using Content.Shared.Tiles;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Serialization;

namespace Content.Moshpit.Shared.Interaction;

[Serializable, NetSerializable]
public sealed class FloorDragEvent(NetEntity grid, Vector2i cell, NetEntity item, int baseTile) : EntityEventArgs
{
    public readonly NetEntity Grid = grid;
    public readonly Vector2i Cell = cell;
    public readonly NetEntity Item = item;
    public readonly int BaseTile = baseTile;
}

/// <summary>Apply normal floor interactions to connected tiles along a drag.</summary>
public sealed partial class FloorDragSystem : EntitySystem
{
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedCombatModeSystem _combat = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private FloorTileSystem _floors = default!;
    [Dependency] private ITileDefinitionManager _tiles = default!;
    [Dependency] private TurfSystem _turf = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeAllEvent<FloorDragEvent>(OnBuild);
    }

    private void OnBuild(FloorDragEvent message, EntitySessionEventArgs args)
    {
        // A delayed sample must not place a different item or upgrade a newly changed surface.
        if (args.SenderSession.AttachedEntity is not { } user ||
            !TryGetEntity(message.Grid, out var grid) || !TryComp<MapGridComponent>(grid, out var component) ||
            !_hands.TryGetActiveItem(user, out var held) || GetNetEntity(held.Value) != message.Item ||
            !CanBuild(user, held.Value, (grid.Value, component), message.Cell, out var current) || current != message.BaseTile)
            return;

        _interaction.UserInteraction(user, _map.GridTileToLocal(grid.Value, component, message.Cell), null);
    }

    public bool CanBuild(EntityUid user, EntityUid item, Entity<MapGridComponent> grid, Vector2i cell, out int baseTile)
    {
        baseTile = default;
        if (Transform(user).MapID != Transform(grid).MapID || _combat.IsInCombatMode(user) ||
            !TryComp<FloorTileComponent>(item, out var floor) || floor.Outputs == null)
            return false;

        var center = _map.GridTileToWorldPos(grid, grid.Comp, cell);
        if ((center - _transform.GetWorldPosition(user)).LengthSquared() > SharedInteractionSystem.InteractionRangeSquared)
            return false;

        var tile = _map.GetTileRef(grid, cell);
        // Prevent disconnected grid fragments when extending a bridge into space.
        if (tile.Tile.IsEmpty && _map.GetTileRef(grid, cell + Vector2i.Right).Tile.IsEmpty &&
            _map.GetTileRef(grid, cell - Vector2i.Right).Tile.IsEmpty &&
            _map.GetTileRef(grid, cell + Vector2i.Up).Tile.IsEmpty &&
            _map.GetTileRef(grid, cell - Vector2i.Up).Tile.IsEmpty)
            return false;

        baseTile = tile.Tile.TypeId;
        var turf = _turf.GetContentTileDefinition(tile).ID;
        foreach (var output in floor.Outputs)
        {
            if (_floors.CanPlaceOn((ContentTileDefinition) _tiles[output], turf))
                return true;
        }
        return false;
    }
}
