using Content.Client.Clothing;
using Content.Client.Items.Systems;
using Content.Moshpit.Shared.Items;
using Content.Shared.Clothing;
using Content.Shared.Hands;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Maths;
using Robust.Shared.Serialization.Manager;

namespace Content.Moshpit.Client.Items;

public sealed partial class ItemTintVisualizerSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprites = default!;
    [Dependency] private ItemSystem _items = default!;
    [Dependency] private ISerializationManager _serialization = default!;

    [SubscribeLocalEvent]
    private void OnStartup(Entity<ItemTintComponent> item, ref ComponentStartup args) => Refresh(item);

    [SubscribeLocalEvent]
    private void OnShutdown(Entity<ItemTintComponent> item, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(item))
            Refresh(item);
    }

    [SubscribeLocalEvent]
    private void OnState(Entity<ItemTintComponent> item, ref AfterAutoHandleStateEvent args) => Refresh(item);

    [SubscribeLocalEvent]
    private void OnTintChanged(Entity<ItemTintComponent> item, ref ItemTintChangedEvent args) => Refresh(item);

    // VisualsChanged can request held and worn layers synchronously during ComponentShutdown.
    private static Color? GetColor(ItemTintComponent tint) =>
        tint.LifeStage < ComponentLifeStage.Stopping ? tint.Paint ?? tint.Color : null;

    private void Refresh(Entity<ItemTintComponent> item)
    {
        var tint = item.Comp;
        if (TryComp<SpriteComponent>(item, out var sprite) &&
            _sprites.TryGetLayer((item, sprite), tint.Layer, out var layer, false))
        {
            if (tint.SpriteTint is { } previous)
            {
                if (previous.AppliedShader != null && layer.ShaderPrototype?.Id == previous.AppliedShader)
                    sprite.LayerSetShader(tint.Layer, null, null);
                if (layer.Color == previous.AppliedColor)
                    _sprites.LayerSetColor(layer, previous.OriginalColor);
                tint.SpriteTint = null;
            }

            // Never replace a custom shader or a light.
            if (layer.ShaderPrototype == null && layer.Shader == null && GetColor(tint) is { } color)
            {
                tint.SpriteTint = (layer.Color, color, tint.ActiveShader);
                if (tint.ActiveShader is { } shader)
                    sprite.LayerSetShader(tint.Layer, shader);
                _sprites.LayerSetColor(layer, color);
            }
        }
        _items.VisualsChanged(item.Owner);
    }

    private static void TintLayer(ItemTintComponent tint, PrototypeLayerData layer)
    {
        if (!string.IsNullOrEmpty(layer.Shader) || GetColor(tint) is not { } color)
            return;

        layer.Shader = tint.ActiveShader;
        layer.Color = color;
    }

    [SubscribeLocalEvent(after: [typeof(ClientClothingSystem)])]
    private void OnWorn(Entity<ItemTintComponent> item, ref GetEquipmentVisualsEvent args)
    {
        if ((uint)item.Comp.Layer < args.Layers.Count)
            TintLayer(item.Comp, args.Layers[item.Comp.Layer].Item2);
    }

    [SubscribeLocalEvent(after: [typeof(ItemSystem)])]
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
