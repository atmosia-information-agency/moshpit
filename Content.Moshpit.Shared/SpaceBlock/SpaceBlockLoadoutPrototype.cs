using System;
using System.Collections.Generic;
using System.IO;
using Content.Shared.Preferences;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.StatusIcon;
using Robust.Shared.Localization;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.Manager.Attributes;
using Robust.Shared.Utility;

namespace Content.Moshpit.Shared.SpaceBlock;

/// <summary>Profiles save ordinary loadout IDs. Their meaning is shared by the lobby and the match.</summary>
[Prototype]
public sealed partial class SpaceBlockLoadoutPrototype : IPrototype, ISerializationHooks
{
    [IdDataField] public string ID { get; private set; } = default!;
    [DataField(required: true)] public SpriteSpecifier Badge = default!;
    [DataField(required: true)] public Dictionary<SpaceBlockTeam, SpriteSpecifier> Icons = new();
    [DataField(required: true)] public Dictionary<SpaceBlockTeam, StatusIconData> TeamDots = new();
    [DataField(required: true)] public Dictionary<SpaceBlockTeam, ProtoId<RoleLoadoutPrototype>> Roles = new();
    [DataField(required: true)] public ProtoId<RoleLoadoutPrototype> LegacyRole;
    [DataField(required: true)] public ProtoId<LoadoutGroupPrototype> PriorityGroup;
    [DataField(required: true)] public ProtoId<LoadoutGroupPrototype> ShadeGroup;
    [DataField(required: true)] public Dictionary<JobPriority, ProtoId<LoadoutPrototype>> Priorities = new();
    [DataField(required: true)] public Dictionary<ProtoId<LoadoutPrototype>, SpaceBlockShade> Shades = new();

    void ISerializationHooks.AfterDeserialization()
    {
        foreach (var team in Enum.GetValues<SpaceBlockTeam>())
        {
            if (!Roles.ContainsKey(team) || !Icons.ContainsKey(team) || !TeamDots.ContainsKey(team))
                throw new InvalidDataException($"SpaceBlock loadout {ID} requires a role, lobby icon and team dot for {team}.");
        }
    }
}

[DataDefinition]
public sealed partial class SpaceBlockShade
{
    [DataField(required: true)] public LocId Name;
    [DataField(required: true)] public Color Red;
    [DataField(required: true)] public Color Blue;

    public Color ColorFor(SpaceBlockTeam team) => team == SpaceBlockTeam.Red ? Red : Blue;
    public string NameFor(SpaceBlockTeam team) => Loc.GetString(Name, ("team", team.ToString()));
}
