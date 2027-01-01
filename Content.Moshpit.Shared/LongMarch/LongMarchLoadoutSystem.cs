using System.Linq;
using Content.Shared.Implants.Components;
using Content.Shared.Preferences;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Roles;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager.Attributes;
using Robust.Shared.Utility;

namespace Content.Moshpit.Shared.LongMarch;

/// <summary>The character editor needs the explorer role before a match exists.</summary>
[Prototype]
public sealed partial class LongMarchLoadoutPrototype : IPrototype
{
    [IdDataField] public string ID { get; private set; } = default!;
    [DataField(required: true)] public SpriteSpecifier Icon = default!;
    [DataField(required: true)] public ProtoId<RoleLoadoutPrototype> Role;
    [DataField(required: true)] public ProtoId<StartingGearPrototype> Gear;
    [DataField(required: true)] public EntProtoId<RadioImplantComponent> RadioImplant;
}

public sealed partial class LongMarchLoadoutSystem : EntitySystem
{
    [Dependency] private IDependencyCollection _dependencies = default!;

    public LongMarchLoadoutPrototype Catalog => ProtoMan.EnumeratePrototypes<LongMarchLoadoutPrototype>().Single();

    public RoleLoadout GetOutfit(HumanoidCharacterProfile profile, ICommonSession session)
    {
        var role = Catalog.Role;
        var outfit = profile.Loadouts.TryGetValue(role, out var saved) ? saved.Clone() : new RoleLoadout(role);
        outfit.Role = role;
        outfit.SetDefault(profile, session, ProtoMan);
        // Recheck saved choices, including species-specific breathing equipment, without editing the profile.
        outfit.EnsureValid(profile, session, _dependencies);
        return outfit;
    }
}
