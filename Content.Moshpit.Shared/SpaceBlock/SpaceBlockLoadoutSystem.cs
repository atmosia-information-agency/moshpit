using System.Collections.Generic;
using System.Linq;
using Content.Moshpit.Shared.Items;
using Content.Shared.Cargo;
using Content.Shared.Inventory;
using Content.Shared.Preferences;
using Content.Shared.Preferences.Loadouts;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Maths;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Moshpit.Shared.SpaceBlock;

/// <summary>Free wardrobe items do not contribute to the sudden-death wealth tiebreaker.</summary>
[RegisterComponent]
public sealed partial class SpaceBlockWardrobeComponent : Component;

/// <summary>Dress the character preview and each new body from the same wardrobe.</summary>
public sealed partial class SpaceBlockLoadoutSystem : EntitySystem
{
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private ItemTintSystem _tint = default!;

    // The lobby needs the same catalogue as the round before there is a game rule entity.
    private SpaceBlockLoadoutPrototype? _catalog;
    public SpaceBlockLoadoutPrototype Catalog =>
        _catalog ??= ProtoMan.EnumeratePrototypes<SpaceBlockLoadoutPrototype>().Single();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(_ => _catalog = null);
        SubscribeLocalEvent<SpaceBlockWardrobeComponent, PriceCalculationEvent>(OnPrice);
    }

    private void OnPrice(Entity<SpaceBlockWardrobeComponent> item, ref PriceCalculationEvent args)
    {
        args.Price = 0;
        args.Handled = true;
    }

    public JobPriority Priority(HumanoidCharacterProfile profile, SpaceBlockTeam team)
    {
        if (profile.Loadouts.TryGetValue(Catalog.Roles[team], out var saved) &&
            saved.SelectedLoadouts.TryGetValue(Catalog.PriorityGroup, out var choices) && choices.Count > 0)
        {
            foreach (var (priority, id) in Catalog.Priorities)
            {
                if (choices[0].Prototype == id)
                    return priority;
            }
        }

        // Older characters had one preferred team and a shared outfit.
        if (profile.TeamPreference == TeamPreference.None)
            return JobPriority.Medium;
        return (profile.TeamPreference == TeamPreference.Red) == (team == SpaceBlockTeam.Red)
            ? JobPriority.High : JobPriority.Low;
    }

    public void SetPriority(RoleLoadout outfit, JobPriority priority) =>
        outfit.SelectedLoadouts[Catalog.PriorityGroup] = new List<Loadout> { new() { Prototype = Catalog.Priorities[priority] } };

    public RoleLoadout GetOutfit(HumanoidCharacterProfile profile, ICommonSession? session, SpaceBlockTeam team)
    {
        var role = Catalog.Roles[team];
        if (!profile.Loadouts.TryGetValue(role, out var saved))
            profile.Loadouts.TryGetValue(Catalog.LegacyRole, out saved);
        var outfit = saved?.Clone() ?? new RoleLoadout(role);
        outfit.Role = role;
        outfit.SetDefault(profile, session, ProtoMan);
        SetPriority(outfit, Priority(profile, team));
        return outfit;
    }

    public Color OutfitColor(RoleLoadout outfit, SpaceBlockTeam team) =>
        Catalog.Shades[Choice(outfit, Catalog.ShadeGroup)!.Value].ColorFor(team);

    // A profile can be old, imported, or missing required choices while being edited.
    public ProtoId<LoadoutPrototype>? Choice(RoleLoadout outfit, ProtoId<LoadoutGroupPrototype> groupId)
    {
        var group = ProtoMan.Index(groupId);
        if (outfit.SelectedLoadouts.TryGetValue(groupId, out var choices) && choices.Count > 0 &&
            group.Loadouts.Contains(choices[0].Prototype))
            return choices[0].Prototype;

        if (group.MinLimit > 0)
            return group.Loadouts[0];

        return null;
    }

    public void Equip(EntityUid wearer, RoleLoadout outfit, SpaceBlockTeam team)
    {
        var color = OutfitColor(outfit, team);
        var catalog = Catalog;
        foreach (var group in ProtoMan.Index(catalog.Roles[team]).Groups)
        {
            if (group == catalog.ShadeGroup || group == catalog.PriorityGroup || Choice(outfit, group) is not { } choice)
                continue;

            foreach (var (slot, prototype) in ProtoMan.Index(choice).Equipment)
            {
                var item = SpawnAtPosition(prototype, Transform(wearer).Coordinates);
                EnsureComp<SpaceBlockWardrobeComponent>(item);
                if (TryComp<ItemTintComponent>(item, out var tint))
                    _tint.SetColor((item, tint), color);
                if (!_inventory.TryEquip(wearer, item, slot, silent: true, force: true))
                    Del(item);
            }
        }
    }
}
