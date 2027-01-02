using System.Numerics;
using Content.Moshpit.Shared.Emoting;
using Content.Shared.Chat.Prototypes;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Maths;

namespace Content.Moshpit.Client.Emoting;

[RegisterComponent]
public sealed partial class EmotePlaybackComponent : Component
{
    public EmoteAnimation? Spin;
    public float SpinTime;
    public Direction PreviousDirection;

    public EmoteAnimation? Pose;
    public float PoseTime;
    public Angle BaseRotation;
    public Angle LastRotation;
    public Vector2 BaseOffset;
    public Vector2 LastOffset;
}

public sealed partial class EmoteAnimationSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprites = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private IEyeManager _eye = default!;

    public override void Initialize()
    {
        base.Initialize();
        UpdatesAfter.Add(typeof(AnimationPlayerSystem));
        SubscribeNetworkEvent<AnimateEmoteEvent>(OnEmote);
    }

    private void OnEmote(AnimateEmoteEvent ev)
    {
        if (!TryGetEntityData(ev.Source, out var entity, out var meta) || (meta.Flags & MetaDataFlags.Detached) != 0 ||
            !TryComp<SpriteComponent>(entity, out var sprite) ||
            !ProtoMan.Resolve(ev.Emote, out var emote) || emote.Animation is not { } animation)
            return;

        var playback = EnsureComp<EmotePlaybackComponent>(entity.Value);
        // Spin can accompany a flip or jump. Never interrupt another direction override.
        if (animation.Spins != 0 && playback.Spin == null && !sprite.EnableDirectionOverride)
        {
            playback.Spin = animation;
            playback.SpinTime = 0;
            playback.PreviousDirection = sprite.DirectionOverride;
        }

        if ((animation.Flips != 0 || animation.JumpHeight != 0) && playback.Pose == null)
        {
            playback.Pose = animation;
            playback.PoseTime = 0;
            playback.BaseRotation = playback.LastRotation = sprite.Rotation;
            playback.BaseOffset = playback.LastOffset = sprite.Offset;
        }
    }

    public override void FrameUpdate(float frameTime)
    {
        // Finish transient effects even if the speaker leaves view and gets paused.
        var query = AllEntityQuery<EmotePlaybackComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var playback, out var sprite))
        {
            if (playback.Spin is { } spin)
            {
                playback.SpinTime += frameTime;
                var t = playback.SpinTime / (float) spin.Duration.TotalSeconds;
                if (t >= 1)
                {
                    sprite.EnableDirectionOverride = false;
                    sprite.DirectionOverride = playback.PreviousDirection;
                    playback.Spin = null;
                }
                else
                {
                    // Match the facing in this viewport without ever rotating the gameplay transform.
                    var facing = _transform.GetWorldRotation(uid) + _eye.CurrentEye.Rotation;
                    sprite.DirectionOverride = (facing + new Angle(Math.Tau * spin.Spins * t)).GetCardinalDir();
                    sprite.EnableDirectionOverride = true;
                }
            }

            if (playback.Pose is { } pose)
            {
                playback.PoseTime += frameTime;
                var t = Math.Min(1, playback.PoseTime / (float) pose.Duration.TotalSeconds);
                // A fall can take over rotation mid-flip. Leave the new pose to the standing system.
                if (pose.Flips != 0 && sprite.Rotation == playback.LastRotation)
                {
                    playback.LastRotation = t == 1 ? playback.BaseRotation :
                        playback.BaseRotation + new Angle(Math.Tau * pose.Flips * t);
                    _sprites.SetRotation((uid, sprite), playback.LastRotation);
                }

                if (pose.JumpHeight != 0)
                {
                    // Floating and jitter can supply a new underlying offset every frame.
                    if (sprite.Offset != playback.LastOffset)
                        playback.BaseOffset = sprite.Offset;
                    var ascent = 2 * Math.Min(t, 1 - t);
                    var height = MathHelper.InterpolateCubic(0f, 0f, pose.JumpHeight, 0f, ascent);
                    playback.LastOffset = playback.BaseOffset + Vector2.UnitY * height;
                    _sprites.SetOffset((uid, sprite), playback.LastOffset);
                }

                if (t >= 1)
                    playback.Pose = null;
            }

            if (playback.Spin == null && playback.Pose == null)
                RemCompDeferred<EmotePlaybackComponent>(uid);
        }
    }
}
