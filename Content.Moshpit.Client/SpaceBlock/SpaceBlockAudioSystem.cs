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
        if (player.Comp.Music is not { } music)
            return;

        var song = ProtoMan.Index(music.Song);
        args = new GetScheduledMusicEvent(song.Path.ToString(), music.Start, song.Volume, (float) song.FadeIn.TotalSeconds);
    }
}
