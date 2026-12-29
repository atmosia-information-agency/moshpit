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
    [DataField, AutoNetworkedField] public Color Color = Color.White;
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
        Dirty(item);
        var ev = new ItemTintChangedEvent();
        RaiseLocalEvent(item, ref ev);
    }
}
