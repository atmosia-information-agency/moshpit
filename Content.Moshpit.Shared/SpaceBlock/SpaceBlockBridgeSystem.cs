using System;
using Content.Shared.CombatMode;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Maps;
using Content.Shared.Tiles;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Serialization;

namespace Content.Moshpit.Shared.SpaceBlock;

[Serializable, NetSerializable]
public sealed class SpaceBlockBuildEvent(NetEntity grid, Vector2i cell) : EntityEventArgs
{
    public readonly NetEntity Grid = grid;
    public readonly Vector2i Cell = cell;
}

/// <summary>Repeat the normal floor interaction only on a connected, unfinished bridge tile.</summary>
public sealed partial class SpaceBlockBridgeSystem : EntitySystem
{
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedCombatModeSystem _combat = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private TurfSystem _turf = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeAllEvent<SpaceBlockBuildEvent>(OnBuild);
    }

    private void OnBuild(SpaceBlockBuildEvent message, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is not { } user ||
            !TryGetEntity(message.Grid, out var grid) || !TryComp<MapGridComponent>(grid, out var component))
            return;

        Build(user, (grid.Value, component), message.Cell);
    }

    public void Build(EntityUid user, Entity<MapGridComponent> grid, Vector2i cell)
    {
        if (CanBuild(user, grid, cell))
            _interaction.UserInteraction(user, _map.GridTileToLocal(grid, grid.Comp, cell), null);
    }

    public bool CanBuild(EntityUid user, Entity<MapGridComponent> grid, Vector2i cell)
    {
        if (!TryComp<SpaceBlockPlayerComponent>(user, out var player) || player.Watching ||
            Transform(user).GridUid != grid.Owner || _combat.IsInCombatMode(user) ||
            !_hands.TryGetActiveItem(user, out var held) ||
            !TryComp<FloorTileComponent>(held, out var floor) || floor.Outputs == null)
            return false;

        var center = _map.GridTileToWorldPos(grid, grid.Comp, cell);
        if ((center - _transform.GetWorldPosition(user)).LengthSquared() > SharedInteractionSystem.InteractionRangeSquared)
            return false;

        var tile = _map.GetTileRef(grid, cell);
        if (!tile.Tile.IsEmpty)
            return floor.Outputs.Contains("Plating") && _turf.GetContentTileDefinition(tile).ID == "Lattice";

        if (!floor.Outputs.Contains("Lattice"))
            return false;

        // The engine splits grids joined only at corners. Require at least one shared edge.
        return !_map.GetTileRef(grid, cell + Vector2i.Right).Tile.IsEmpty ||
               !_map.GetTileRef(grid, cell - Vector2i.Right).Tile.IsEmpty ||
               !_map.GetTileRef(grid, cell + Vector2i.Up).Tile.IsEmpty ||
               !_map.GetTileRef(grid, cell - Vector2i.Up).Tile.IsEmpty;
    }
}
