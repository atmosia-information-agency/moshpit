using Content.Client.Lobby.UI;
using Content.Client.Stylesheets;
using Content.Moshpit.Client.SpaceBlock;
using Content.Moshpit.Shared.LongMarch;
using Content.Shared.Station.Systems;
using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Maths;
using Robust.Shared.Player;

namespace Content.Moshpit.Client.LongMarch;

public sealed partial class LongMarchLoadoutUiSystem : EntitySystem
{
    [Dependency] private LongMarchLoadoutSystem _loadouts = default!;
    [Dependency] private ISharedPlayerManager _players = default!;
    [Dependency] private StationSpawningSystem _spawning = default!;

    [SubscribeLocalEvent(after: [typeof(SpaceBlockLoadoutUiSystem)])]
    private void OnPopulate(ref PopulateRoleLoadoutsEvent args)
    {
        var editor = args.Editor;
        if (editor.Profile == null)
            return;

        args.List.AddChild(new PanelContainer
        {
            Margin = new Thickness(0, 10, 0, 0),
            PanelOverride = new StyleBoxFlat(Color.FromHex("#464966")),
            Children = { new Label { Text = Loc.GetString("long-march-loadout-title"), Margin = new Thickness(5, 0, 0, 0) } },
        });

        var name = Loc.GetString("long-march-loadout-explorer");
        var button = new Button { Name = "LongMarchExplorerLoadout", Text = Loc.GetString("loadout-window") };
        button.OnPressed += _ =>
        {
            if (editor.Profile is not { } profile || _players.LocalSession is not { } session)
                return;

            var outfit = _loadouts.GetOutfit(profile, session);
            var role = ProtoMan.Index(outfit.Role);
            editor.OpenLoadout(null, outfit, role, name, uid => _spawning.EquipRoleLoadout(uid, outfit, role));
        };

        // Everyone is an explorer. There is no priority to set for this role.
        args.List.AddChild(new BoxContainer
        {
            Margin = new Thickness(5, 3, 0, 0),
            Children =
            {
                new Label { Text = name, Margin = new Thickness(0, 0, 12, 0) },
                new Label
                {
                    Text = Loc.GetString("long-march-loadout-hint"),
                    StyleClasses = { StyleClass.LabelSubText },
                    HorizontalExpand = true,
                },
                button,
            },
        });
    }
}
