using Content.Client.Audio;
using Content.Moshpit.Shared.SpaceBlock;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Random;

namespace Content.Moshpit.Client.SpaceBlock;

public sealed partial class SpaceBlockAudioSystem : EntitySystem
{
    [Dependency] private IRobustRandom _random = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SpaceBlockPlayerComponent, AmbientMusicDelayEvent>(OnMusicDelay);
    }

    private void OnMusicDelay(Entity<SpaceBlockPlayerComponent> player, ref AmbientMusicDelayEvent args)
    {
        args.Delay = TimeSpan.FromSeconds(args.FirstTrack ? 4 : _random.Next(10, 21));
    }
}
