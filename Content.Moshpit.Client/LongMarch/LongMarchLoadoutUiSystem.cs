using System.Numerics;
using Content.Client.Lobby.UI;
using Content.Moshpit.Client.SpaceBlock;
using Content.Moshpit.Shared.LongMarch;
using Content.Shared.Station.Systems;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Maths;
using Robust.Shared.Player;

namespace Content.Moshpit.Client.LongMarch;

public sealed partial class LongMarchLoadoutUiSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprites = default!;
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
        var icon = new TextureRect
        {
            Texture = _sprites.Frame0(_loadouts.Catalog.Icon),
            TextureScale = new Vector2(2),
            VerticalAlignment = Control.VAlignment.Center,
        };
        var (row, _, button) = HumanoidProfileEditor.CreateRoleRow(name,
            Loc.GetString("long-march-loadout-hint"), icon, showPriority: false);
        button.Name = "LongMarchExplorerLoadout";
        button.OnPressed += _ =>
        {
            if (editor.Profile is not { } profile || _players.LocalSession is not { } session)
                return;

            var outfit = _loadouts.GetOutfit(profile, session);
            var role = ProtoMan.Index(outfit.Role);
            editor.OpenLoadout(null, outfit, role, name, uid => _spawning.EquipRoleLoadout(uid, outfit, role));
        };

        args.List.AddChild(row);
    }
}
