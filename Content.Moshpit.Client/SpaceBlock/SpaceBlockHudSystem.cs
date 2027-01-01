using System;
using Content.Client.Gameplay;
using Content.Client.UserInterface.Systems.Guidebook;
using Content.Moshpit.Shared.SpaceBlock;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.StatusIcon.Components;
using Robust.Client.GameObjects;
using Robust.Client.Player;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Maths;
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
    [Dependency] private SpriteSystem _sprites = default!;
    [Dependency] private SpaceBlockLoadoutSystem _loadouts = default!;

    private EntityUid? _markedHub;
    private Label? _label;
    private TimeSpan _nextUpdate;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SpaceBlockPlayerComponent, LocalPlayerAttachedEvent>(OnAttached);
    }

    private void OnAttached(Entity<SpaceBlockPlayerComponent> player, ref LocalPlayerAttachedEvent args)
    {
        _nextUpdate = TimeSpan.Zero;
    }

    [SubscribeLocalEvent]
    private void OnGetStatusIcons(Entity<SpaceBlockPlayerComponent> player, ref GetStatusIconsEvent args)
    {
        if (player.Comp.Watching || player.Comp.Team is not { } team ||
            !TryComp<MobStateComponent>(player, out var mob) || mob.CurrentState is not (MobState.Alive or MobState.Critical))
            return;

        args.StatusIcons.Add(_loadouts.Catalog.TeamDots[team]);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        if (!TryComp<SpaceBlockPlayerComponent>(_players.LocalEntity, out var player) ||
            !TryComp<SpaceBlockStatusComponent>(_players.LocalEntity, out var status))
        {
            UpdateShopSign(null);
            _label?.Orphan();
            _label = null;
            return;
        }

        UpdateShopSign(player.Watching ? null : status);
        if (_timing.CurTime < _nextUpdate && _label != null)
            return;
        _nextUpdate = _timing.CurTime + TimeSpan.FromSeconds(0.2);

        // The local body can arrive before the gameplay Guidebook window has been created.
        if (status.Guide is { } guide && player.Team != null && !player.Watching && _state.CurrentState is GameplayState &&
            !_config.GetCVar(SpaceBlockClientCVars.GuideSeen))
        {
            _ui.GetUIController<GuidebookUIController>().OpenGuidebook(selected: guide.Id);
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
        if (status.NearBoundary && !player.Watching)
            text += "\n" + Loc.GetString("spaceblock-boundary");
        if (_label.Text == text)
            return;

        _label.Text = text;
        LayoutContainer.SetAnchorAndMarginPreset(_label, LayoutContainer.LayoutPreset.CenterTop, margin: 8);
    }

    private void UpdateShopSign(SpaceBlockStatusComponent? status)
    {
        const float fadeSeconds = 2f;
        EntityUid? hub = null;
        var alpha = 0f;
        if (status?.ShopHub is { } target)
        {
            var elapsed = (float) (_timing.CurTime - status.ShopSignFadeAt).TotalSeconds;
            alpha = Math.Clamp(1f - elapsed / fadeSeconds, 0f, 1f);
            if (alpha > 0)
                TryGetEntity(target, out hub);
        }

        // The hub can outlive the local body or leave view before the timer expires.
        if (_markedHub != hub && _markedHub is { } previous && TryComp<SpriteComponent>(previous, out var oldSprite))
            _sprites.LayerSetVisible((previous, oldSprite), "shopSign", false);

        _markedHub = hub;
        if (hub is { } uid && TryComp<SpriteComponent>(uid, out var sprite) &&
            _sprites.TryGetLayer((uid, sprite), "shopSign", out var sign, false))
        {
            _sprites.LayerSetVisible(sign, true);
            _sprites.LayerSetColor(sign, Color.White.WithAlpha(alpha));
        }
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
