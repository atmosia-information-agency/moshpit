using System.Numerics;
using Content.Client.Lobby.UI;
using Content.Moshpit.Shared.SpaceBlock;
using Content.Shared.Preferences;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Maths;
using Robust.Shared.Player;
using static Content.Moshpit.Shared.SpaceBlock.SpaceBlockLoadoutSystem;

namespace Content.Moshpit.Client.SpaceBlock;

public sealed partial class SpaceBlockLoadoutUiSystem : EntitySystem
{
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
        var button = new Button
        {
            Name = "SpaceBlockLoadout",
            Text = Loc.GetString("spaceblock-loadout-button"),
            Margin = new Thickness(0, 0, 0, 8),
        };
        button.OnPressed += _ => Open(editor);
        args.List.AddChild(button);
    }

    private void Open(HumanoidProfileEditor editor)
    {
        if (editor.Profile is not { } profile)
            return;

        var outfit = _outfits.GetOutfit(profile, _players.LocalSession);
        var team = profile.TeamPreference == TeamPreference.Blue ? SpaceBlockTeam.Blue : SpaceBlockTeam.Red;
        var header = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            Margin = new Thickness(10),
        };
        header.AddChild(new Label { Text = Loc.GetString("spaceblock-loadout-shade-hint") });
        var buttons = new ButtonGroup();
        StyleBoxFlat? selected = null;
        void Highlight(StyleBoxFlat style)
        {
            if (selected != null)
                selected.BorderThickness = default;
            selected = style;
            selected.BorderThickness = new Thickness(3);
        }

        foreach (var side in new[] { SpaceBlockTeam.Red, SpaceBlockTeam.Blue })
        {
            var row = new BoxContainer();
            header.AddChild(row);
            row.AddChild(new Label
            {
                Text = Loc.GetString(side == SpaceBlockTeam.Red ? "spaceblock-loadout-preview-red" : "spaceblock-loadout-preview-blue"),
                MinSize = new Vector2(130, 0),
            });
            foreach (var shade in ProtoMan.Index(Shades).Loadouts)
            {
                var pair = Palette[shade];
                var swatch = new Button
                {
                    Name = $"{shade.Id}{side}",
                    ToggleMode = true,
                    Group = buttons,
                    Pressed = team == side && _outfits.Choice(outfit, Shades) == shade,
                    HorizontalExpand = true,
                };
                var style = new StyleBoxFlat(side == SpaceBlockTeam.Red ? pair.Red : pair.Blue)
                {
                    BorderColor = Color.White,
                };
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
                    team = side;
                    if (_outfits.Choice(outfit, Shades) == shade)
                    {
                        editor.ReloadPreview();
                        return;
                    }

                    outfit.AddLoadout(Shades, shade, ProtoMan);
                    editor.UpdateLoadout(outfit);
                };
                row.AddChild(swatch);
            }
        }

        editor.OpenLoadout(null, outfit, ProtoMan.Index(Role), "SpaceBlock",
            uid => _outfits.Equip(uid, outfit, team), header);
    }
}
