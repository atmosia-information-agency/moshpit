using Content.Client.Clothing;
using Content.Client.Items.Systems;
using Content.Moshpit.Shared.Items;
using Content.Shared.Clothing;
using Content.Shared.Hands;
using Robust.Client.GameObjects;
using Robust.Shared.Analyzers;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Serialization.Manager;

namespace Content.Moshpit.Client.Items;

public sealed partial class ItemTintVisualizerSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprites = default!;
    [Dependency] private ItemSystem _items = default!;
    [Dependency] private ISerializationManager _serialization = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ItemTintComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<ItemTintComponent, AfterAutoHandleStateEvent>(OnState);
        SubscribeLocalEvent<ItemTintComponent, ItemTintChangedEvent>(OnTintChanged);
        SubscribeLocalEvent<ItemTintComponent, GetEquipmentVisualsEvent>(OnWorn, after: [typeof(ClientClothingSystem)]);
        SubscribeLocalEvent<ItemTintComponent, GetInhandVisualsEvent>(OnHeld, after: [typeof(ItemSystem)]);
    }

    private void OnStartup(Entity<ItemTintComponent> item, ref ComponentStartup args) => Refresh(item);
    private void OnState(Entity<ItemTintComponent> item, ref AfterAutoHandleStateEvent args) => Refresh(item);
    private void OnTintChanged(Entity<ItemTintComponent> item, ref ItemTintChangedEvent args) => Refresh(item);

    private void Refresh(Entity<ItemTintComponent> item)
    {
        if (_sprites.LayerExists(item.Owner, item.Comp.Layer))
            _sprites.LayerSetColor(item.Owner, item.Comp.Layer, item.Comp.Color);
        _items.VisualsChanged(item.Owner);
    }

    private void OnWorn(Entity<ItemTintComponent> item, ref GetEquipmentVisualsEvent args)
    {
        if ((uint)item.Comp.Layer < args.Layers.Count)
            args.Layers[item.Comp.Layer].Item2.Color = item.Comp.Color;
    }

    private void OnHeld(EntityUid uid, ItemTintComponent item, GetInhandVisualsEvent args)
    {
        var index = item.Layer;
        if ((uint)index >= args.Layers.Count)
            return;

        // Unlike clothing, explicit in-hand layers can be shared with the item's prototype.
        var (key, layer) = args.Layers[index];
        var copy = _serialization.CreateCopy(layer, notNullableOverride: true);
        copy.Color = item.Color;
        args.Layers[index] = (key, copy);
    }
}
