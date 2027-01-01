using System;
using System.IO;
using System.Numerics;
using Content.Shared.Interaction;
using Robust.Shared.GameObjects;
using Robust.Shared.GameStates;
using Robust.Shared.IoC;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Moshpit.Shared.LongMarch;

[RegisterComponent, NetworkedComponent]
public sealed partial class MarchSentryKitComponent : Component
{
    [DataField(required: true)] public EntProtoId<MarchSentryComponent> Sentry;
}

[RegisterComponent, NetworkedComponent, AutoGenerateComponentPause]
public sealed partial class MarchSentryComponent : Component, ISerializationHooks
{
    [DataField(required: true)] public float Range;
    [DataField(required: true)] public Angle Arc;
    [DataField(required: true)] public TimeSpan ScanInterval;
    [AutoPausedField] public TimeSpan NextScan;

    // Only deployed mounts have a kit to fold back into. Keep the original kit variant.
    [DataField] public EntProtoId<LongMarchMachineKitComponent>? OriginalKit;

    void ISerializationHooks.AfterDeserialization()
    {
        if (Range is not (> 0 and <= SharedInteractionSystem.MaxRaycastRange) ||
            Arc.Theta is not (> 0 and <= Math.Tau) || ScanInterval <= TimeSpan.Zero)
            throw new InvalidDataException("Invalid March sentry range, firing arc or scan interval.");
    }
}

/// <summary>Preview and deployment use the same floor tile and eight-way mounting direction.</summary>
public sealed partial class MarchSentryPlacementSystem : EntitySystem
{
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private MarchDefensePlacementSystem _placement = default!;

    public bool TryGetPlacement(EntityUid user, MapCoordinates cursor, out EntityCoordinates center, out Angle facing)
    {
        center = default;
        facing = default;
        var xform = Transform(user);
        if (cursor.MapId != xform.MapID || !float.IsFinite(cursor.X) || !float.IsFinite(cursor.Y) ||
            !TryComp<MapGridComponent>(xform.ParentUid, out var grid) ||
            !_interaction.InRangeUnobstructed(user, cursor))
            return false;

        var tile = _map.GetTileRef(xform.ParentUid, grid, cursor);
        center = _map.GridTileToLocal(xform.ParentUid, grid, tile.GridIndices);
        var offset = center.Position - xform.LocalPosition;
        if (offset == Vector2.Zero || !_interaction.InRangeUnobstructed(user, center) || !_placement.IsClear(center))
            return false;

        facing = offset.GetDir().ToAngle();
        return true;
    }
}
