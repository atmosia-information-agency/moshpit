using System;
using Robust.Shared.GameObjects;
using Robust.Shared.Serialization;

namespace Content.Moshpit.Shared.Construction;

[Serializable, NetSerializable]
public sealed class BuildChoiceEvent(int token, NetEntity[] items, string[] names, string[] prototypes) : EntityEventArgs
{
    public readonly int Token = token;
    public readonly NetEntity[] Items = items;

    // Parallel display data for parts inside containers the client cannot see.
    public readonly string[] Names = names;
    public readonly string[] Prototypes = prototypes;
}

[Serializable, NetSerializable]
public sealed class BuildSelectionEvent(int token, NetEntity? item) : EntityEventArgs
{
    public readonly int Token = token;
    public readonly NetEntity? Item = item;
}

[Serializable, NetSerializable]
public sealed class BuildStatusEvent(int token, string label, int count) : EntityEventArgs
{
    public readonly int Token = token;
    public readonly string Label = label;
    public readonly int Count = count;
}

[Serializable, NetSerializable]
public sealed class BuildCancelEvent(int token) : EntityEventArgs
{
    public readonly int Token = token;
}
