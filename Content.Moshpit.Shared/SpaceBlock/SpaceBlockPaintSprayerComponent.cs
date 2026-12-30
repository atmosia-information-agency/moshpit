using System;
using Content.Moshpit.Shared.Items;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Whitelist;
using Robust.Shared.Audio;
using Robust.Shared.GameObjects;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Moshpit.Shared.SpaceBlock;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentPause]
public sealed partial class SpaceBlockPaintSprayerComponent : Component
{
    [DataField(required: true)] public EntityWhitelist Whitelist = default!;
    [DataField] public EntityWhitelist? Blacklist;
    [DataField] public string? Shader;
    [DataField] public SoundSpecifier? Sound;
    [DataField(required: true)] public EntProtoId<ItemTintComponent> Mist;
    [DataField(required: true)] public TimeSpan Cooldown;

    // Null strips the top coat. The holder supplies the team on each use.
    [DataField] public ProtoId<LoadoutPrototype>? Shade;
    [AutoPausedField] public TimeSpan NextSpray;
}
