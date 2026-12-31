using Content.Client.Pinpointer.UI;
using Content.Moshpit.Shared.Structures;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;

namespace Content.Moshpit.Client.Structures;

public sealed class MarchMapBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private StationMapWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<StationMapWindow>();
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is MarchMapState map)
            _window?.SetChart(EntMan.GetEntity(map.Grid), new MarchMapChart(map));
    }
}
