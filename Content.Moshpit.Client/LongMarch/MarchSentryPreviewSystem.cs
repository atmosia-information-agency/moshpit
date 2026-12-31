using System.Numerics;
using Content.Moshpit.Shared.LongMarch;
using Content.Shared.Hands.EntitySystems;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Shared.Enums;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Maths;

namespace Content.Moshpit.Client.LongMarch;

public sealed partial class MarchSentryPreviewSystem : EntitySystem
{
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IInputManager _input = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private MarchSentryPlacementSystem _placement = default!;

    public override void Initialize()
    {
        base.Initialize();
        _overlays.AddOverlay(new Preview(this));
    }

    public override void Shutdown()
    {
        _overlays.RemoveOverlay<Preview>();
        base.Shutdown();
    }

    private sealed class Preview(MarchSentryPreviewSystem system) : Overlay
    {
        public override OverlaySpace Space => OverlaySpace.WorldSpace;
        private const int Segments = 32;
        private readonly Vector2[] _fan = new Vector2[Segments + 2];

        protected override void Draw(in OverlayDrawArgs args)
        {
            if (args.Viewport.Eye != system._eye.CurrentEye || system._players.LocalEntity is not { } user ||
                !system._hands.TryGetActiveItem(user, out var item) || !system.TryComp<MarchSentryKitComponent>(item, out var kit))
                return;

            var cursor = system._eye.PixelToMap(system._input.MouseScreenPosition);
            if (args.MapId != cursor.MapId || !system._placement.TryGetPlacement(user, cursor, out var center, out var facing))
                return;

            var sentry = kit.Sentry.Get(system.ProtoMan, system.Factory);
            var direction = facing + system._transform.GetWorldRotation(center.EntityId);
            _fan[0] = system._transform.ToMapCoordinates(center).Position;
            for (var i = 0; i <= Segments; i++)
            {
                var angle = direction + new Angle(sentry.Arc.Theta * ((double) i / Segments - 0.5));
                _fan[i + 1] = _fan[0] + angle.ToWorldVec() * sentry.Range;
            }
            var handle = args.WorldHandle;
            handle.DrawPrimitives(DrawPrimitiveTopology.TriangleFan, _fan, Color.Cyan.WithAlpha(0.13f));
            handle.DrawPrimitives(DrawPrimitiveTopology.LineLoop, _fan, Color.Cyan);
            handle.DrawCircle(_fan[0], 0.4f, Color.Cyan, false);
        }
    }
}
