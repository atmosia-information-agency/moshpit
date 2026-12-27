using Robust.Shared.Map;
using Robust.Shared.Serialization;

namespace Content.Shared.Construction;

/// <summary>Requests a recipe, never a particular spawned entity or graph node.</summary>
[Serializable, NetSerializable]
public sealed class QuickBuildRequest(string recipe, int? ghost = null, NetCoordinates location = default,
    Direction direction = Direction.South) : EntityEventArgs
{
    public readonly string Recipe = recipe;
    public readonly int? Ghost = ghost;
    public readonly NetCoordinates Location = location;
    public readonly Direction Direction = direction;
}

[Serializable, NetSerializable]
public sealed class WithdrawGhost(int? ghost) : EntityEventArgs
{
    public readonly int? Ghost = ghost;
}

[Serializable, NetSerializable]
public sealed class RecipeBuiltEvent(string recipe) : EntityEventArgs
{
    public readonly string Recipe = recipe;
}
