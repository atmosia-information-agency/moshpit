using Content.Client.Audio;
using Content.Moshpit.Shared.SpaceBlock;
using Robust.Shared.GameObjects;

namespace Content.Moshpit.Client.SpaceBlock;

public sealed partial class SpaceBlockAudioSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SpaceBlockStatusComponent, GetScheduledMusicEvent>(OnMusic);
    }

    private void OnMusic(Entity<SpaceBlockStatusComponent> player, ref GetScheduledMusicEvent args)
    {
        var music = player.Comp.Music;
        var (path, volume) = music.Recording;
        args = new GetScheduledMusicEvent(path, music.Start, volume, music.Finale ? 1f : 10f);
    }
}
