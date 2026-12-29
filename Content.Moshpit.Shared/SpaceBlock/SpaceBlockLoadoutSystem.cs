using System.Collections.Generic;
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

    public static ProtoId<RoleLoadoutPrototype> Role(SpaceBlockTeam team) =>
        team == SpaceBlockTeam.Red ? "SpaceBlockRed" : "SpaceBlockBlue";

    private static readonly ProtoId<LoadoutGroupPrototype> PriorityGroup = "SpaceBlockPriority";
    private static readonly ProtoId<LoadoutPrototype>[] PriorityIds =
        ["SpaceBlockNever", "SpaceBlockLow", "SpaceBlockMedium", "SpaceBlockHigh"];
    public static readonly ProtoId<LoadoutGroupPrototype> Shades = "SpaceBlockShade";

    // Only the shade ID is saved. The assigned team always supplies the hue.
    public static readonly IReadOnlyDictionary<ProtoId<LoadoutPrototype>, (Color Red, Color Blue)> Palette =
        new Dictionary<ProtoId<LoadoutPrototype>, (Color, Color)>
        {
            ["SpaceBlockClassic"] = (Color.FromHex("#cd6963"), Color.FromHex("#619ac3")),
            ["SpaceBlockDeep"] = (Color.FromHex("#9e4851"), Color.FromHex("#455e96")),
            ["SpaceBlockBold"] = (Color.FromHex("#df4555"), Color.FromHex("#397cd8")),
            ["SpaceBlockBright"] = (Color.FromHex("#ff4430"), Color.FromHex("#00baff")),
            ["SpaceBlockLight"] = (Color.FromHex("#ef9791"), Color.FromHex("#9fc8eb")),
        };

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SpaceBlockWardrobeComponent, PriceCalculationEvent>(OnPrice);
    }

    private void OnPrice(Entity<SpaceBlockWardrobeComponent> item, ref PriceCalculationEvent args)
    {
        args.Price = 0;
        args.Handled = true;
    }

    public static JobPriority Priority(HumanoidCharacterProfile profile, SpaceBlockTeam team)
    {
        if (profile.Loadouts.TryGetValue(Role(team), out var saved) &&
            saved.SelectedLoadouts.TryGetValue(PriorityGroup, out var choices) && choices.Count > 0)
        {
            var index = System.Array.IndexOf(PriorityIds, choices[0].Prototype);
            if (index >= 0)
                return (JobPriority)index;
        }

        // Older characters had one preferred team and a shared outfit.
        if (profile.TeamPreference == TeamPreference.None)
            return JobPriority.Medium;
        return (profile.TeamPreference == TeamPreference.Red) == (team == SpaceBlockTeam.Red)
            ? JobPriority.High : JobPriority.Low;
    }

    public static void SetPriority(RoleLoadout outfit, JobPriority priority) =>
        outfit.SelectedLoadouts[PriorityGroup] = new List<Loadout> { new() { Prototype = PriorityIds[(int)priority] } };

    public RoleLoadout GetOutfit(HumanoidCharacterProfile profile, ICommonSession? session, SpaceBlockTeam team)
    {
        var role = Role(team);
        if (!profile.Loadouts.TryGetValue(role, out var saved))
            profile.Loadouts.TryGetValue("SpaceBlock", out saved);
        var outfit = saved?.Clone() ?? new RoleLoadout(role);
        outfit.Role = role;
        outfit.SetDefault(profile, session, ProtoMan);
        SetPriority(outfit, Priority(profile, team));
        return outfit;
    }

    public static Color TeamColor(ProtoId<LoadoutPrototype> shade, SpaceBlockTeam team) =>
        team == SpaceBlockTeam.Red ? Palette[shade].Red : Palette[shade].Blue;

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
        var color = TeamColor(Choice(outfit, Shades)!.Value, team);
        foreach (var group in ProtoMan.Index(Role(team)).Groups)
        {
            if (group == Shades || group == PriorityGroup || Choice(outfit, group) is not { } choice)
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
