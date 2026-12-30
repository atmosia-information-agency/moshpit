using System.Collections.Generic;
using Content.Moshpit.Shared.SpaceBlock;
using Content.Shared.Stacks;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.Moshpit.Client.SpaceBlock;

public sealed class SpaceBlockHubBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private readonly List<Button> _buttons = new();
    private DefaultWindow? _window;
    private Label? _stock;
    private BoxContainer? _body;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindowCenteredLeft<DefaultWindow>();
        _window.Title = Loc.GetString("spaceblock-hub-title");
        _body = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 6 };
        _window.Contents.AddChild(_body);
        _stock = new Label { FontColorOverride = Color.LightSkyBlue };
        _body.AddChild(_stock);
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is not SpaceBlockStock stock || _stock == null || _body == null || _window == null)
            return;

        _stock.Text = Loc.GetString("spaceblock-stock", ("points", stock.Points), ("capacity", stock.Capacity));
        if (stock.SecondsPerPoint is { } interval)
            _stock.Text += "     " + Loc.GetString("spaceblock-stock-income", ("seconds", interval.ToString("0.##")));
        if (_buttons.Count == 0)
        {
            var prototypes = IoCManager.Resolve<IPrototypeManager>();
            if (stock.DepositExample is { } example && stock.ExampleValue is { } value)
            {
                _body.AddChild(new Label { Text = Loc.GetString("spaceblock-shop-example",
                    ("item", prototypes.Index(example).Name), ("points", value)) });
            }
            var items = new BoxContainer { SeparationOverride = 8 };
            var building = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 3 };
            var equipment = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, SeparationOverride = 3 };
            items.AddChild(building);
            items.AddChild(equipment);
            _body.AddChild(items);
            for (var i = 0; i < stock.Products.Length; i++)
            {
                var index = i;
                var product = stock.Products[index];
                var proto = prototypes.Index(product.Item);
                proto.TryComp<StackComponent>(out var stack, EntMan.ComponentFactory);
                var count = product.Count ?? stack?.Count ?? 1;
                var name = product.Name is { } label ? Loc.GetString(label) : proto.Name;
                var button = new Button { MinWidth = 250, ToolTip = proto.Description };
                var row = new BoxContainer { HorizontalExpand = true, SeparationOverride = 6 };
                var icon = new EntityPrototypeView { SetSize = new(32), Stretch = SpriteView.StretchMode.Fill };
                icon.SetPrototype(proto);
                row.AddChild(icon);
                row.AddChild(new Label
                {
                    Text = count == 1 ? name : $"{count} × {name}",
                    HorizontalExpand = true,
                });
                row.AddChild(new Label { Text = product.Cost.ToString(), FontColorOverride = Color.LightSkyBlue });
                button.AddChild(row);
                button.OnPressed += _ => SendMessage(new SpaceBlockOrder(index));
                (i < (stock.Products.Length + 1) / 2 ? building : equipment).AddChild(button);
                _buttons.Add(button);
            }
            _body.AddChild(new Label { Text = Loc.GetString("spaceblock-collect") });
            // The product list arrives after Open, so the initial window only measured the title.
            _window.Measure(Vector2Helpers.Infinity);
            _window.RecenterWindow(new(0.25f, 0.5f));
        }

        for (var i = 0; i < _buttons.Count; i++)
            _buttons[i].Disabled = stock.Products[i].Cost > stock.Points;
    }
}
