using System;
using Robust.Shared.GameObjects;
using Robust.Shared.Serialization;

namespace Content.Moshpit.Shared.Construction;

[Serializable, NetSerializable]
public sealed class BuildChoiceEvent(Guid token, NetEntity[] items, string[] names, string[] prototypes) : EntityEventArgs
{
    public readonly Guid Token = token;
    public readonly NetEntity[] Items = items;

    // Parallel display data for parts inside containers the client cannot see.
    public readonly string[] Names = names;
    public readonly string[] Prototypes = prototypes;
}

[Serializable, NetSerializable]
public sealed class BuildSelectionEvent(Guid token, NetEntity? item) : EntityEventArgs
{
    public readonly Guid Token = token;
    public readonly NetEntity? Item = item;
}

[Serializable, NetSerializable]
public sealed class BuildStatusEvent(Guid token, string label, int count) : EntityEventArgs
{
    public readonly Guid Token = token;
    public readonly string Label = label;
    public readonly int Count = count;
}

[Serializable, NetSerializable]
public sealed class BuildCancelEvent(Guid token) : EntityEventArgs
{
    public readonly Guid Token = token;
}
