using System;
using Content.Shared.Preferences.Loadouts;
using Robust.Shared.Audio;
using Robust.Shared.GameObjects;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Moshpit.Shared.SpaceBlock;

[RegisterComponent, NetworkedComponent]
public sealed partial class SpaceBlockPaintSprayerComponent : Component
{
    [DataField] public SoundSpecifier? Sound;

    // Server-only. Null strips the top coat. The holder supplies the team on each use.
    public ProtoId<LoadoutPrototype>? Shade = "SpaceBlockClassic";
    public TimeSpan NextSpray;
}
