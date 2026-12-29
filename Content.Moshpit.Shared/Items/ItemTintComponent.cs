using Robust.Shared.Analyzers;
using Robust.Shared.GameObjects;
using Robust.Shared.GameStates;
using Robust.Shared.Maths;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Moshpit.Shared.Items;

/// <summary>One dyeable layer on the item and its corresponding held and worn visuals.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class ItemTintComponent : Component
{
    [DataField] public int Layer;
    [DataField] public bool Brighten;
    public bool UsePaintShader => Paint != null || Brighten && Color != null;
    [DataField, AutoNetworkedField] public Color? Color;

    // Paint is a removable coat over an item's original tint, including its issued team shade.
    [AutoNetworkedField] public Color? Paint;

    // Client-only snapshot for restoring a sprite with a pre-colored base layer.
    public Color? OriginalSpriteColor;
}

[ByRefEvent]
public readonly record struct ItemTintChangedEvent;

public sealed partial class ItemTintSystem : EntitySystem
{
    public void SetColor(Entity<ItemTintComponent> item, Color color)
    {
        if (item.Comp.Color == color)
            return;

        item.Comp.Color = color;
        Changed(item);
    }

    public bool Paint(EntityUid uid, Color? color)
    {
        if (!TryComp<ItemTintComponent>(uid, out var tint))
        {
            if (color == null)
                return false;
            tint = AddComp<ItemTintComponent>(uid);
        }

        if (tint.Paint == color)
            return false;

        tint.Paint = color;
        Changed((uid, tint));
        return true;
    }

    private void Changed(Entity<ItemTintComponent> item)
    {
        Dirty(item);
        var ev = new ItemTintChangedEvent();
        RaiseLocalEvent(item, ref ev);
    }
}
