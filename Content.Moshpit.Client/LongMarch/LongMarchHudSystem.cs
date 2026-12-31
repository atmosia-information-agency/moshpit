using System;
using Content.Moshpit.Shared.LongMarch;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.Moshpit.Client.LongMarch;

public sealed partial class LongMarchHudSystem : EntitySystem
{
    [Dependency] private IUserInterfaceManager _ui = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IGameTiming _timing = default!;

    private Label? _label;
    private (int Seconds, bool Waiting) _displayed;

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        if (!TryComp<LongMarchStatusComponent>(_players.LocalEntity, out var status))
        {
            _label?.Orphan();
            _label = null;
            return;
        }

        var seconds = (int) Math.Max(0, Math.Ceiling((status.NextDawn - _timing.CurTime).TotalSeconds));
        var current = (seconds, status.Waiting);
        if (_label != null && _displayed == current)
            return;

        if (_label == null)
        {
            _label = new Label
            {
                MouseFilter = Control.MouseFilterMode.Ignore,
                Align = Label.AlignMode.Center,
                OutlineThicknessOverride = 1,
                OutlineColorOverride = Color.Black,
            };
            LayoutContainer.SetAnchorPreset(_label, LayoutContainer.LayoutPreset.CenterTop);
            LayoutContainer.SetGrowHorizontal(_label, LayoutContainer.GrowDirection.Both);
            LayoutContainer.SetMarginTop(_label, 8);
            _ui.WindowRoot.AddChild(_label);
        }

        _displayed = current;
        var time = $"{seconds / 60}:{seconds % 60:00}";
        _label.Text = Loc.GetString(status.Waiting ? "long-march-hud-respawn" : "long-march-hud-dawn", ("time", time));
    }

    public override void Shutdown()
    {
        _label?.Orphan();
        base.Shutdown();
    }
}
