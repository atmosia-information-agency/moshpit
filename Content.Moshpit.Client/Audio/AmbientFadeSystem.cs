using Content.Client.Audio;
using Content.Moshpit.Shared.Audio;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Timing;

namespace Content.Moshpit.Client.Audio;

public sealed partial class AmbientFadeSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;

    [SubscribeLocalEvent]
    private void OnPlaybackSample(Entity<AmbientFadeComponent> source, ref AmbientPlaybackSampleEvent args)
    {
        var fade = source.Comp;
        var now = _timing.CurTime;
        if (fade.LastSample is { } last && now > last)
        {
            var elapsed = (float) (now - last).TotalSeconds;
            var change = args.WasAudible ? elapsed / fade.FadeSeconds : -elapsed / fade.RecoverySeconds;
            fade.Exposure = Math.Clamp(fade.Exposure + change, 0f, 1f);
        }

        fade.LastSample = now;
    }

    [SubscribeLocalEvent]
    private void OnVolume(Entity<AmbientFadeComponent> source, ref GetAmbientVolumeEvent args)
    {
        args.Volume -= source.Comp.Exposure * source.Comp.Reduction;
        args.Refresh = true;
    }
}
