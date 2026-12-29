using System.Collections.Generic;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.Moshpit.Server.Structures;

public sealed partial class StructurePlacementSystem : EntitySystem
{
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private ITileDefinitionManager _tiles = default!;

    /// <summary>
    /// Replace only the planned floors. Every tile and fixture needs unoccupied ground on this grid.
    /// </summary>
    public bool TryPlace(Entity<MapGridComponent> grid, Vector2i center, StructurePlan plan)
    {
        var tiles = new List<(Vector2i, Tile)>(plan.Tiles.Count);
        foreach (var (offset, tile) in plan.Tiles)
        {
            var cell = center + offset;
            if (!IsClear(grid, cell) ||
                !_tiles.TryGetDefinition(tile, out var definition) ||
                definition.TileId == Tile.Empty.TypeId)
                return false;

            tiles.Add((cell, new Tile(definition.TileId)));
        }

        foreach (var (offset, fixture) in plan.Fixtures)
        {
            if (!ProtoMan.HasIndex(fixture) ||
                (!plan.Tiles.ContainsKey(offset) && !IsClear(grid, center + offset)))
                return false;
        }

        _map.SetTiles(grid, tiles);
        foreach (var (offset, fixture) in plan.Fixtures)
            SpawnAttachedTo(fixture, _map.GridTileToLocal(grid, grid.Comp, center + offset));

        return true;
    }

    private bool IsClear(Entity<MapGridComponent> grid, Vector2i cell)
    {
        if (_map.GetTileRef(grid, cell).Tile.IsEmpty)
            return false;

        // Use the engine's tile inset so a wall flush against the next cell doesn't block placement.
        var bounds = _lookup.GetLocalBounds(cell, grid.Comp.TileSize).Enlarged(EntityLookupSystem.TileEnlargementRadius);
        return !_lookup.AnyLocalEntitiesIntersecting(grid, bounds, LookupFlags.Uncontained);
    }
}
