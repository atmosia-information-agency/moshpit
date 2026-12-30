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
    [DataField, AutoNetworkedField] public string? Shader;
    [DataField, AutoNetworkedField] public Color? Color;

    // Paint is a removable coat over an item's original tint, including its issued team shade.
    [AutoNetworkedField] public Color? Paint;

    [AutoNetworkedField] public string? PaintShader;
    public string? ActiveShader => Paint != null ? PaintShader : Color != null ? Shader : null;

    // Client-only snapshot. Other visualizers can replace either value while the item is tinted.
    public (Color OriginalColor, Color AppliedColor, string? AppliedShader)? SpriteTint;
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

    public bool Paint(EntityUid uid, Color? color, string? shader)
    {
        if (!TryComp<ItemTintComponent>(uid, out var tint))
        {
            if (color == null)
                return false;
            tint = AddComp<ItemTintComponent>(uid);
        }

        if (color == null)
            shader = null;
        if (tint.Paint == color && tint.PaintShader == shader)
            return false;

        tint.Paint = color;
        tint.PaintShader = shader;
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
