using Content.Client.Popups;
using Content.Moshpit.Shared.ButtonRace;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Localization;
using Robust.Shared.Player;

namespace Content.Moshpit.Client.ButtonRace;

public sealed partial class ButtonRaceSystem : EntitySystem
{
    [Dependency] private PopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ButtonRaceRunnerComponent, LocalPlayerAttachedEvent>(OnAttached);
    }

    private void OnAttached(Entity<ButtonRaceRunnerComponent> runner, ref LocalPlayerAttachedEvent args)
    {
        _popup.PopupEntity(Loc.GetString("moshpit-race-instructions"), runner.Owner);
    }
}
