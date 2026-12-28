using System;
using System.Collections.Generic;
using Content.Client.Stylesheets;
using Content.Client.UserInterface.Controls;
using Content.Moshpit.Shared.Construction;
using Content.Shared.Mobs.Systems;
using Robust.Client.GameObjects;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Moshpit.Client.Construction;

public sealed partial class BuildChoiceSystem : EntitySystem
{
    [Dependency] private IUserInterfaceManager _ui = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private MobStateSystem _mobs = default!;

    private const int PageSize = 8;
    private (Guid Token, PanelContainer Panel, Label Label)? _status;
    private SimpleRadialMenu? _menu;
    private bool _prompted;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<BuildStatusEvent>(OnStatus);
        SubscribeNetworkEvent<BuildChoiceEvent>(OnChoice);
        SubscribeLocalEvent<LocalPlayerDetachedEvent>(_ => Dismiss());
    }

    public override void Shutdown()
    {
        Dismiss();
        base.Shutdown();
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        if (_status != null && !CanBuild())
            Dismiss();
    }

    private bool CanBuild() => _players.LocalEntity is { } user && !_mobs.IsDead(user);

    private void Dismiss()
    {
        // Clear ownership before Close: only closing the current wheel by hand sends a response.
        var menu = _menu;
        _menu = null;
        menu?.Close();
        _status?.Panel.Orphan();
        _status = null;
        _prompted = false;
    }

    private void OnStatus(BuildStatusEvent message)
    {
        if (message.Count <= 0 || string.IsNullOrEmpty(message.Label) || !CanBuild())
        {
            Dismiss();
            return;
        }

        var token = message.Token;
        if (_status is not { } status || status.Token != token)
        {
            Dismiss();
            var label = new Label { Margin = new(8, 0, 0, 0) };
            var cancel = new Button { Text = Loc.GetString("moshpit-build-cancel") };
            cancel.OnPressed += _ =>
            {
                if (_status?.Token != token)
                    return;

                Dismiss();
                RaiseNetworkEvent(new BuildCancelEvent(token));
            };
            var row = new BoxContainer { SeparationOverride = 8, Children = { label, cancel } };
            var panel = new PanelContainer { Name = "QuickBuildStatus", StyleClasses = { StyleClass.PanelDark }, Children = { row } };
            LayoutContainer.SetAnchorPreset(panel, LayoutContainer.LayoutPreset.CenterTop);
            LayoutContainer.SetGrowHorizontal(panel, LayoutContainer.GrowDirection.Both);
            LayoutContainer.SetMarginTop(panel, 64);
            _ui.WindowRoot.AddChild(panel);
            status = (token, panel, label);
            _status = status;
        }

        status.Label.Text = Loc.GetString("moshpit-build-status", ("name", message.Label), ("count", message.Count));
    }

    private void OnChoice(BuildChoiceEvent message)
    {
        if (_status?.Token != message.Token || _prompted || !CanBuild())
            return;

        _prompted = true;
        var parts = new List<Part>();
        for (var i = 0; i < message.Items.Length; i++)
        {
            var item = message.Items[i];
            if (TryGetEntityData(item, out var uid, out var meta) && HasComp<SpriteComponent>(uid))
                parts.Add(new Part(item, meta.EntityName, new RadialMenuEntityIconSpecifier(uid.Value)));
            else if (i < message.Prototypes.Length && ProtoMan.TryIndex<EntityPrototype>(message.Prototypes[i], out var proto))
            {
                var name = i < message.Names.Length && message.Names[i].Length > 0 ? message.Names[i] : proto.Name;
                parts.Add(new Part(item, name, new RadialMenuEntityPrototypeIconSpecifier(proto)));
            }
        }

        if (parts.Count == 0)
        {
            RaiseNetworkEvent(new BuildSelectionEvent(message.Token, null));
            return;
        }

        ShowPage(message.Token, parts, 0);
    }

    private void ShowPage(Guid token, List<Part> parts, int start)
    {
        var menu = new SimpleRadialMenu();
        // The default outer button intercepts clicks anywhere on screen, including the status cancel button.
        menu.MenuOuterAreaButton.MouseFilter = Control.MouseFilterMode.Ignore;
        menu.ContextualButton.ToolTip = Loc.GetString("moshpit-build-cancel");
        NetEntity? selected = null;
        int? nextPage = null;
        var buttons = new List<RadialMenuOptionBase>();
        var end = Math.Min(start + PageSize, parts.Count);
        for (var i = start; i < end; i++)
        {
            var part = parts[i];
            buttons.Add(new RadialMenuActionOption<NetEntity>(item => selected = item, part.Item)
            {
                Order = i,
                ToolTip = part.Name,
                IconSpecifier = part.Icon,
            });
        }

        if (start > 0)
            AddPageButton(start - PageSize, "moshpit-build-previous", "left");
        if (end < parts.Count)
            AddPageButton(end, "moshpit-build-next", "right");

        menu.SetButtons(buttons);
        menu.OnClose += () =>
        {
            // SimpleRadialMenu closes after running the button action, including page changes.
            if (_menu != menu)
                return;

            _menu = null;
            if (nextPage is { } offset)
                ShowPage(token, parts, offset);
            else
                RaiseNetworkEvent(new BuildSelectionEvent(token, selected));
        };
        _menu = menu;
        menu.OpenCentered();

        void AddPageButton(int offset, string tooltip, string direction)
        {
            var texture = new SpriteSpecifier.Texture(new($"/Textures/Interface/Default/{direction}_arrow.svg.192dpi.png"));
            buttons.Add(new RadialMenuActionOption<int>(page => nextPage = page, offset)
            {
                Order = offset,
                ToolTip = Loc.GetString(tooltip),
                IconSpecifier = RadialMenuIconSpecifier.With(texture),
            });
        }
    }

    private sealed record Part(NetEntity Item, string Name, RadialMenuIconSpecifier Icon);
}
