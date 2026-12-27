using System.Linq;
using Content.Client.Popups;
using Content.Client.RoundEnd;
using Content.Moshpit.Shared.ButtonRace;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Player;

namespace Content.Moshpit.Client.ButtonRace;

public sealed partial class ButtonRaceSystem : EntitySystem
{
    [Dependency] private IUserInterfaceManager _ui = default!;
    [Dependency] private PopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ButtonRaceRunnerComponent, LocalPlayerAttachedEvent>(OnAttached);
    }

    private void OnAttached(Entity<ButtonRaceRunnerComponent> runner, ref LocalPlayerAttachedEvent args)
    {
        // Short lobbies can leave the last scoreboard covering the next race. Keep it available via the hotkey.
        foreach (var summary in _ui.WindowRoot.Children.OfType<RoundEndSummaryWindow>().ToArray())
            summary.Close();

        _popup.PopupEntity(Loc.GetString("moshpit-race-instructions"), runner.Owner);
    }
}
