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

    public static readonly ProtoId<RoleLoadoutPrototype> Role = "SpaceBlock";
    public static readonly ProtoId<LoadoutGroupPrototype> Shades = "SpaceBlockShade";

    // Only the shade ID is saved. The assigned team always supplies the hue.
    public static readonly IReadOnlyDictionary<ProtoId<LoadoutPrototype>, (Color Red, Color Blue)> Palette =
        new Dictionary<ProtoId<LoadoutPrototype>, (Color, Color)>
        {
            ["SpaceBlockClassic"] = (Color.FromHex("#eb0c07"), Color.FromHex("#52aecc")),
            ["SpaceBlockDeep"] = (Color.FromHex("#ae1533"), Color.FromHex("#3150be")),
            ["SpaceBlockBold"] = (Color.FromHex("#fa244e"), Color.FromHex("#177bff")),
            ["SpaceBlockBright"] = (Color.FromHex("#ff4430"), Color.FromHex("#00baff")),
            ["SpaceBlockLight"] = (Color.FromHex("#ff7171"), Color.FromHex("#78bfff")),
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

    public RoleLoadout GetOutfit(HumanoidCharacterProfile profile, ICommonSession? session)
    {
        var outfit = profile.Loadouts.TryGetValue(Role, out var saved) ? saved.Clone() : new RoleLoadout(Role);
        outfit.SetDefault(profile, session, ProtoMan);
        return outfit;
    }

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
        var pair = Palette[Choice(outfit, Shades)!.Value];
        var color = team == SpaceBlockTeam.Red ? pair.Red : pair.Blue;
        foreach (var group in ProtoMan.Index(Role).Groups)
        {
            if (group == Shades || Choice(outfit, group) is not { } choice)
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
