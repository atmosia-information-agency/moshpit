using System;
using System.Numerics;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;

namespace Content.Moshpit.Shared.Maps;

/// <summary>Trace through cells in grid axes. A corner crossing advances both axes together.</summary>
public static class TileRay
{
    /// <summary>Find the first occupied or empty cell. A unit direction gives distance in metres.</summary>
    public static (TileRef Tile, float Distance)? Cast(SharedMapSystem map, Entity<MapGridComponent> grid,
        Vector2 origin, Vector2 velocity, float range, bool empty = false, Vector2i? firstCell = null)
    {
        origin /= grid.Comp.TileSize;
        velocity /= grid.Comp.TileSize;
        var cell = firstCell ?? new Vector2i((int) MathF.Floor(origin.X), (int) MathF.Floor(origin.Y));
        var stepX = Math.Sign(velocity.X);
        var stepY = Math.Sign(velocity.Y);
        var deltaX = MathF.Abs(1 / velocity.X);
        var deltaY = MathF.Abs(1 / velocity.Y);
        var nextX = FirstBoundary(origin.X - cell.X, stepX, deltaX);
        var nextY = FirstBoundary(origin.Y - cell.Y, stepY, deltaY);
        var distance = 0f;
        while (distance <= range)
        {
            var tile = map.GetTileRef(grid, cell);
            if (tile.Tile.IsEmpty == empty)
                return (tile, distance);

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
        return null;
    }

    private static float FirstBoundary(float fraction, int step, float delta) =>
        step == 0 ? float.PositiveInfinity : (step > 0 ? 1 - fraction : fraction) * delta;
}
