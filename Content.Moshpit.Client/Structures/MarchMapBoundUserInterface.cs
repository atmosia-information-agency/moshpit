using System.Numerics;
using Content.Client.Pinpointer.UI;
using Content.Client.Stylesheets;
using Content.Moshpit.Shared.Structures;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Maths;

namespace Content.Moshpit.Client.Structures;

public sealed class MarchMapBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private StationMapWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<StationMapWindow>();
        _window.SetChartLoading(Loc.GetString("long-march-title"), Loc.GetString("march-map-loading"));
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is not MarchMapState map || _window == null)
            return;

        var chart = new MarchMapChart(map);
        var key = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            Margin = new Thickness(10, 8, 10, 0),
            Children =
            {
                new Label { Text = Loc.GetString("march-map-center"), StyleClasses = { StyleClass.LabelHeading } },
                new Label { Text = $"({map.Origin.X}, {map.Origin.Y})" },
            },
        };
        if (chart.Key.Count > 0)
        {
            key.AddChild(new Label
            {
                Text = Loc.GetString("march-map-key"),
                StyleClasses = { StyleClass.LabelHeading },
                Margin = new Thickness(0, 12, 0, 0),
            });
        }
        foreach (var (name, color) in chart.Key)
        {
            key.AddChild(new BoxContainer
            {
                Margin = new Thickness(0, 10, 0, 0),
                Children =
                {
                    new PanelContainer
                    {
                        PanelOverride = new StyleBoxFlat(color),
                        MinSize = new Vector2(24, 18),
                        VerticalAlignment = Control.VAlignment.Center,
                        Margin = new Thickness(0, 0, 6, 0),
                    },
                    new Label { Text = Loc.GetString(name) },
                },
            });
        }

        _window.SetChart(chart, key, Loc.GetString("march-map-sharing"));
    }
}
