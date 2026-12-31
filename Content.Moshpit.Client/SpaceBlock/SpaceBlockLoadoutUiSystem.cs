using System.Collections.Generic;
using System.Numerics;
using Content.Client.Lobby.UI;
using Content.Client.Lobby.UI.Roles;
using Content.Moshpit.Shared.SpaceBlock;
using Content.Shared.Preferences;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Maths;
using Robust.Shared.Player;

namespace Content.Moshpit.Client.SpaceBlock;

public sealed partial class SpaceBlockLoadoutUiSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprites = default!;
    [Dependency] private SpaceBlockLoadoutSystem _outfits = default!;
    [Dependency] private ISharedPlayerManager _players = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PopulateRoleLoadoutsEvent>(OnPopulate);
    }

    private void OnPopulate(ref PopulateRoleLoadoutsEvent args)
    {
        var editor = args.Editor;
        if (editor.Profile is not { } profile)
            return;

        args.List.AddChild(new PanelContainer
        {
            PanelOverride = new StyleBoxFlat(Color.FromHex("#464966")),
            Children = { new Label { Text = Loc.GetString("spaceblock-title"), Margin = new Thickness(5, 0, 0, 0) } },
        });
        var selectors = new Dictionary<SpaceBlockTeam, RequirementsSelector>();
        foreach (var team in new[] { SpaceBlockTeam.Red, SpaceBlockTeam.Blue })
        {
            var outfit = _outfits.GetOutfit(profile, _players.LocalSession, team);
            var badge = new TextureRect
            {
                Texture = _sprites.Frame0(_outfits.Catalog.Badge),
                TextureScale = new Vector2(2),
                ModulateSelfOverride = _outfits.OutfitColor(outfit, team),
            };
            var icon = new PanelContainer
            {
                VerticalAlignment = Control.VAlignment.Center,
                Children =
                {
                    badge,
                    new TextureRect
                    {
                        Texture = _sprites.Frame0(_outfits.Catalog.Icons[team]),
                        TextureScale = new Vector2(2),
                    },
                },
            };
            var name = Loc.GetString(team == SpaceBlockTeam.Red ? "spaceblock-red" : "spaceblock-blue");
            var (row, selector, loadout) = HumanoidProfileEditor.CreateRoleRow(name, Loc.GetString("spaceblock-team-tooltip"), icon);
            selectors.Add(team, selector);
            selector.Name = $"SpaceBlock{team}Priority";
            selector.UnlockRequirements();
            selector.Select((int)_outfits.Priority(profile, team));
            selector.OnSelected += value =>
            {
                editor.RefreshLoadouts();
                foreach (var (side, control) in selectors)
                {
                    if (side != team && (value != (int)JobPriority.High || control.Selected != (int)JobPriority.High))
                        continue;
                    var priority = side == team ? (JobPriority)value : JobPriority.Medium;
                    control.Select((int)priority);
                    var current = _outfits.GetOutfit(editor.Profile!, _players.LocalSession, side);
                    _outfits.SetPriority(current, priority);
                    editor.Profile = editor.Profile!.WithLoadout(current);
                }
                editor.ReloadPreview();
            };
            loadout.Name = $"SpaceBlock{team}Loadout";
            loadout.OnPressed += _ => Open(editor, team, name, badge);
            args.List.AddChild(row);
        }
    }

    private void Open(HumanoidProfileEditor editor, SpaceBlockTeam team, string name, TextureRect badge)
    {
        if (editor.Profile is not { } profile)
            return;

        var outfit = _outfits.GetOutfit(profile, _players.LocalSession, team);
        var row = new BoxContainer { Margin = new Thickness(10) };
        row.AddChild(new Label { Text = Loc.GetString("spaceblock-loadout-shade"), Margin = new Thickness(0, 0, 10, 0) });
        var buttons = new ButtonGroup();
        StyleBoxFlat? selected = null;
        void Highlight(StyleBoxFlat style)
        {
            if (selected != null)
                selected.BorderThickness = default;
            selected = style;
            selected.BorderThickness = new Thickness(3);
            badge.ModulateSelfOverride = style.BackgroundColor;
        }

        var selectedShade = _outfits.Choice(outfit, _outfits.Catalog.ShadeGroup);
        var shades = _outfits.Catalog.Shades;
        foreach (var id in ProtoMan.Index(_outfits.Catalog.ShadeGroup).Loadouts)
        {
            var shade = shades[id];
            var swatch = new Button
            {
                Name = $"{id.Id}{team}",
                ToolTip = shade.NameFor(team),
                ToggleMode = true,
                Group = buttons,
                Pressed = selectedShade == id,
                HorizontalExpand = true,
            };
            var style = new StyleBoxFlat(shade.ColorFor(team)) { BorderColor = Color.White };
            if (swatch.Pressed)
                Highlight(style);
            swatch.AddChild(new PanelContainer
            {
                PanelOverride = style,
                MouseFilter = Control.MouseFilterMode.Ignore,
                MinSize = new Vector2(40, 26),
            });
            swatch.OnPressed += _ =>
            {
                Highlight(style);
                outfit.AddLoadout(_outfits.Catalog.ShadeGroup, id, ProtoMan);
                editor.UpdateLoadout(outfit);
            };
            row.AddChild(swatch);
        }

        editor.OpenLoadout(null, outfit, ProtoMan.Index(_outfits.Catalog.Roles[team]), name,
            uid => _outfits.Equip(uid, outfit, team), row);
    }
}
