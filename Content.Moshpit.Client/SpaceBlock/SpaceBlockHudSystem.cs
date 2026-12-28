using System;
using System.Linq;
using Content.Client.Gameplay;
using Content.Client.RoundEnd;
using Content.Client.UserInterface.Systems.Guidebook;
using Content.Moshpit.Shared.SpaceBlock;
using Robust.Client.Player;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Moshpit.Client.SpaceBlock;

[CVarDefs]
public static class SpaceBlockClientCVars
{
    public static readonly CVarDef<bool> GuideSeen =
        CVarDef.Create("spaceblock.guide_seen", false, CVar.CLIENTONLY | CVar.ARCHIVE);
}

public sealed partial class SpaceBlockHudSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IStateManager _state = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IGameTiming _timing = default!;

    private Label? _label;
    private TimeSpan _nextUpdate;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SpaceBlockPlayerComponent, LocalPlayerAttachedEvent>(OnAttached);
    }

    private void OnAttached(Entity<SpaceBlockPlayerComponent> player, ref LocalPlayerAttachedEvent args)
    {
        foreach (var summary in _ui.WindowRoot.Children.OfType<RoundEndSummaryWindow>().ToArray())
            summary.Close();
        _nextUpdate = TimeSpan.Zero;
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        if (!TryComp<SpaceBlockPlayerComponent>(_players.LocalEntity, out var player) ||
            !TryComp<SpaceBlockStatusComponent>(_players.LocalEntity, out var status))
        {
            _label?.Orphan();
            _label = null;
            return;
        }

        if (_timing.CurTime < _nextUpdate && _label != null)
            return;
        _nextUpdate = _timing.CurTime + TimeSpan.FromSeconds(0.2);

        // The local body can arrive before the gameplay Guidebook window has been created.
        if (player.Team != null && !player.Watching && _state.CurrentState is GameplayState &&
            !_config.GetCVar(SpaceBlockClientCVars.GuideSeen))
        {
            _ui.GetUIController<GuidebookUIController>().OpenGuidebook(selected: "SpaceBlock");
            _config.SetCVar(SpaceBlockClientCVars.GuideSeen, true);
            _config.SaveToFile();
        }

        if (_label == null)
        {
            _label = new Label
            {
                MouseFilter = Control.MouseFilterMode.Ignore,
                Align = Label.AlignMode.Center,
            };
            _ui.WindowRoot.AddChild(_label);
        }

        var team = Loc.GetString(player.Team switch
        {
            SpaceBlockTeam.Red => "spaceblock-red",
            SpaceBlockTeam.Blue => "spaceblock-blue",
            _ => "spaceblock-observer",
        });
        var objective = status.Deadline is { } end
            ? Loc.GetString(status.RedLost && status.BlueLost ? "spaceblock-sudden-timer" :
                status.RedLost ? "spaceblock-red-timer" : "spaceblock-blue-timer", ("time", Remaining(end)))
            : Loc.GetString("spaceblock-objective");
        if (status.RespawnAt is { } respawn)
            team = Loc.GetString("spaceblock-respawn", ("team", team), ("time", Remaining(respawn)));
        else if (player.Watching && player.Team != null)
            team = Loc.GetString("spaceblock-out", ("team", team));

        var homeLost = player.Team == SpaceBlockTeam.Red ? status.RedLost : status.BlueLost;
        if (!player.Watching && !homeLost && status.HomeIntegrity < 100)
            team = Loc.GetString("spaceblock-integrity", ("team", team), ("percent", status.HomeIntegrity));

        var text = $"{team}\n{objective}";
        if (TryComp<SpaceBlockExposureComponent>(_players.LocalEntity, out var exposure) && exposure.OpenMeters > 0)
            text += "\n" + Loc.GetString("spaceblock-open-space", ("distance", exposure.OpenMeters));
        if (_label.Text == text)
            return;

        _label.Text = text;
        LayoutContainer.SetAnchorAndMarginPreset(_label, LayoutContainer.LayoutPreset.CenterTop, margin: 8);
    }

    private string Remaining(TimeSpan end)
    {
        var seconds = (int) Math.Max(0, Math.Ceiling((end - _timing.CurTime).TotalSeconds));
        return $"{seconds / 60}:{seconds % 60:00}";
    }

    public override void Shutdown()
    {
        _label?.Orphan();
        base.Shutdown();
    }
}
