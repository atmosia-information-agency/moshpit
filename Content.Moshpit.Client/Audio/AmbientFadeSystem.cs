using Content.Client.Audio;
using Content.Moshpit.Shared.Audio;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Timing;

namespace Content.Moshpit.Client.Audio;

public sealed partial class AmbientFadeSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<AmbientFadeComponent, GetAmbientVolumeEvent>(OnVolume);
    }

    private void OnVolume(Entity<AmbientFadeComponent> source, ref GetAmbientVolumeEvent args)
    {
        var fade = source.Comp;
        var now = _timing.CurTime;
        // On restart the gap since the last sample was spent away from this source.
        if (fade.LastHeard is { } last && now > last)
        {
            var elapsed = (float) (now - last).TotalSeconds;
            var recovering = args.Starting || float.IsNegativeInfinity(args.Volume);
            var change = recovering ? -elapsed / fade.RecoverySeconds : elapsed / fade.FadeSeconds;
            fade.Exposure = Math.Clamp(fade.Exposure + change, 0f, 1f);
        }

        fade.LastHeard = now;
        args.Volume -= fade.Exposure * fade.Reduction;
        args.Refresh = true;
    }
}
