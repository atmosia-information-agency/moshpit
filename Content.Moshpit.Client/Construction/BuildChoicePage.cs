using System;
using System.Collections.Generic;
using Content.Client.UserInterface.Controls;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Utility;

namespace Content.Moshpit.Client.Construction;

internal sealed record BuildPart(NetEntity Item, string Name, RadialMenuIconSpecifier Icon);

internal sealed class BuildChoicePage
{
    private const int PageSize = 8;
    public SimpleRadialMenu Menu { get; } = new();
    public NetEntity? Selection { get; private set; }
    public int? NextPage { get; private set; }

    public BuildChoicePage(List<BuildPart> parts, int start)
    {
        // The default outer button intercepts clicks anywhere on screen, including the status cancel button.
        Menu.MenuOuterAreaButton.MouseFilter = Control.MouseFilterMode.Ignore;
        Menu.ContextualButton.ToolTip = Loc.GetString("moshpit-build-cancel");
        var buttons = new List<RadialMenuOptionBase>();
        var end = Math.Min(start + PageSize, parts.Count);
        for (var i = start; i < end; i++)
        {
            var part = parts[i];
            buttons.Add(new RadialMenuActionOption<NetEntity>(item => Selection = item, part.Item)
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

        Menu.SetButtons(buttons);

        void AddPageButton(int offset, string tooltip, string direction)
        {
            var texture = new SpriteSpecifier.Texture(new($"/Textures/Interface/Default/{direction}_arrow.svg.192dpi.png"));
            buttons.Add(new RadialMenuActionOption<int>(page => NextPage = page, offset)
            {
                Order = offset,
                ToolTip = Loc.GetString(tooltip),
                IconSpecifier = RadialMenuIconSpecifier.With(texture),
            });
        }
    }
}
