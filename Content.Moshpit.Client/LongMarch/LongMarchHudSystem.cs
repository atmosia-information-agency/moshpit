using System;
using System.Numerics;
using Content.Moshpit.Shared.LongMarch;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Enums;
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
    [Dependency] private IOverlayManager _overlays = default!;

    private Label? _label;
    private (int Seconds, int Nights, bool Night, bool Waiting, int? Charge, bool Charging) _displayed;

    public override void Initialize()
    {
        base.Initialize();
        _overlays.AddOverlay(new ChargeOverlay(this));
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        if (!TryComp<LongMarchStatusComponent>(_players.LocalEntity, out var status))
        {
            _label?.Orphan();
            _label = null;
            return;
        }

        var night = _timing.CurTime >= status.NextNight;
        var deadline = night || status.Waiting ? status.NextDawn : status.NextNight;
        var seconds = (int) Math.Max(0, Math.Ceiling((deadline - _timing.CurTime).TotalSeconds));
        var current = (seconds, status.Nights, night, status.Waiting, status.ChargeSecondsLeft, status.Charging);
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
        var key = status.Waiting ? "long-march-hud-respawn" : night ? "long-march-hud-dawn" : "long-march-hud-night";
        var text = Loc.GetString(key, ("time", time), ("number", status.Nights + 1));
        if (status.ChargeSecondsLeft is { } charge)
        {
            var progress = Loc.GetString(status.Charging ? "long-march-hud-charge" : "long-march-hud-paused",
                ("time", $"{charge / 60}:{charge % 60:00}"));
            text += "\n" + progress;
        }
        _label.Text = text;
    }

    public override void Shutdown()
    {
        _overlays.RemoveOverlay<ChargeOverlay>();
        _label?.Orphan();
        base.Shutdown();
    }

    private sealed class ChargeOverlay(LongMarchHudSystem system) : Overlay
    {
        public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowEntities;

        protected override void Draw(in OverlayDrawArgs args)
        {
            if (!system.HasComp<LongMarchStatusComponent>(system._players.LocalEntity))
                return;
            // Long March uses a single floor grid on the map entity. Render the very same cells
            // used for the server check, including changes when gates open and close.
            var query = system.EntityQueryEnumerator<MarchBeaconComponent, TransformComponent>();
            while (query.MoveNext(out var beacon, out var transform))
            {
                if (!transform.Anchored || transform.MapID != args.MapId)
                    continue;
                foreach (var cell in beacon.Floor)
                {
                    var min = (Vector2) cell;
                    args.WorldHandle.DrawRect(new Box2(min + new Vector2(0.035f), min + new Vector2(0.965f)),
                        new Color(0.24f, 1f, 0.52f, 0.22f));
                }
            }
        }
    }
}
