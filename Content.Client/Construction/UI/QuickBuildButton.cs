using Robust.Client.UserInterface.Controls;

namespace Content.Client.Construction.UI;

public sealed class QuickBuildButton : Button
{
    public QuickBuildButton()
    {
        ToggleMode = true;
        ToolTip = Loc.GetString("moshpit-construction-quickbuild-hint");
    }

    public void SetQuickBuild(bool enabled)
    {
        Pressed = enabled;
        Text = Loc.GetString(enabled ? "moshpit-construction-quickbuild-on" : "moshpit-construction-quickbuild-off");
    }
}
