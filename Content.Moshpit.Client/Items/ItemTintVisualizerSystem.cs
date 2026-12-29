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
    private const string PaintShader = "MoshpitPaint";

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
        var tint = item.Comp;
        if (TryComp<SpriteComponent>(item, out var sprite) &&
            _sprites.TryGetLayer((item, sprite), tint.Layer, out var layer, false))
        {
            // Never replace a custom shader or a light. Only undo our own changes.
            if (layer.ShaderPrototype?.Id == PaintShader)
                sprite.LayerSetShader(tint.Layer, null, null);
            if (layer.ShaderPrototype == null && layer.Shader == null)
            {
                tint.OriginalSpriteColor ??= layer.Color;
                if (tint.UsePaintShader)
                    sprite.LayerSetShader(tint.Layer, PaintShader);
                _sprites.LayerSetColor(layer, tint.Paint ?? tint.Color ?? tint.OriginalSpriteColor.Value);
            }
        }
        _items.VisualsChanged(item.Owner);
    }

    private static void TintLayer(ItemTintComponent tint, PrototypeLayerData layer)
    {
        if (!string.IsNullOrEmpty(layer.Shader))
            return;

        if (tint.UsePaintShader)
            layer.Shader = PaintShader;
        layer.Color = tint.Paint ?? tint.Color ?? layer.Color;
    }

    private void OnWorn(Entity<ItemTintComponent> item, ref GetEquipmentVisualsEvent args)
    {
        if ((uint)item.Comp.Layer < args.Layers.Count)
            TintLayer(item.Comp, args.Layers[item.Comp.Layer].Item2);
    }

    private void OnHeld(EntityUid uid, ItemTintComponent item, GetInhandVisualsEvent args)
    {
        var index = item.Layer;
        if ((uint)index >= args.Layers.Count)
            return;

        // Unlike clothing, explicit in-hand layers can be shared with the item's prototype.
        var (key, layer) = args.Layers[index];
        var copy = _serialization.CreateCopy(layer, notNullableOverride: true);
        TintLayer(item, copy);
        args.Layers[index] = (key, copy);
    }
}
