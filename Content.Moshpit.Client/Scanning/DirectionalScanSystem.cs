using System;
using System.Collections.Generic;
using System.Numerics;
using Content.Moshpit.Client.Interaction;
using Content.Moshpit.Shared.Scanning;
using Content.Shared.Hands.EntitySystems;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.Moshpit.Client.Scanning;

public sealed partial class DirectionalScanSystem : EntitySystem
{
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private readonly List<(DirectionalScanArc Arc, int Lane)> _signals = new();
    private EntityUid _user;
    private EntityUid _scanner;
    private MapId _map;
    private TimeSpan _expires;
    public IReadOnlyList<(DirectionalScanArc Arc, int Lane)> Signals => _signals;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<DirectionalScannerComponent, HeldUseStartEvent>(OnStart, before: [typeof(FloorDragInputSystem)]);
        SubscribeLocalEvent<DirectionalScannerComponent, HeldUseRepeatEvent>(OnRepeat, before: [typeof(FloorDragInputSystem)]);
        SubscribeNetworkEvent<DirectionalScanResult>(OnPulse);
        _overlays.AddOverlay(new ScanOverlay(this));
    }

    public override void Shutdown()
    {
        _overlays.RemoveOverlay<ScanOverlay>();
        base.Shutdown();
    }

    private void OnStart(Entity<DirectionalScannerComponent> scanner, ref HeldUseStartEvent args)
    {
        args.RepeatDelay ??= scanner.Comp.Cooldown;
    }

    private void OnRepeat(Entity<DirectionalScannerComponent> scanner, ref HeldUseRepeatEvent args)
    {
        if (args.RepeatDelay != null)
            return;

        args.RepeatDelay = scanner.Comp.Cooldown;
        RaiseNetworkEvent(new DirectionalScanEvent(args.Aim));
    }

    private void OnPulse(DirectionalScanResult pulse)
    {
        if (_players.LocalEntity is not { } user || GetNetEntity(user) != pulse.User ||
            !_hands.TryGetActiveItem(user, out var item) || GetNetEntity(item.Value) != pulse.Scanner ||
            !TryComp<DirectionalScannerComponent>(item, out var scanner))
            return;

        _user = user;
        _scanner = item.Value;
        _map = Transform(user).MapID;
        _expires = _timing.CurTime + scanner.Cooldown + scanner.ArcPersistence;
        _signals.Clear();

        // Keep the strongest return on the inside. Stack overlapping bearings on separate rings.
        Array.Sort(pulse.Arcs, (a, b) => b.Strength.CompareTo(a.Strength));
        foreach (var arc in pulse.Arcs)
        {
            var lane = 0;
            foreach (var (other, occupied) in _signals)
            {
                var delta = arc.Start - other.Start + (arc.Sweep - other.Sweep) / 2;
                if (MathF.Abs(MathF.IEEERemainder(delta, MathF.Tau)) <= (arc.Sweep + other.Sweep) / 2 + 0.02f)
                    lane = Math.Max(lane, occupied + 1);
            }
            _signals.Add((arc, lane));
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_signals.Count == 0 || !_timing.IsFirstTimePredicted)
            return;

        if (_timing.CurTime >= _expires || _players.LocalEntity != _user ||
            !_hands.TryGetActiveItem(_user, out var held) || held != _scanner || Transform(_user).MapID != _map)
            _signals.Clear();
    }

    private sealed class ScanOverlay(DirectionalScanSystem system) : Overlay
    {
        private const int Segments = 128;
        private readonly Vector2[] _vertices = new Vector2[2 * (Segments + 1)];

        protected override void Draw(in OverlayDrawArgs args)
        {
            if (system._signals.Count == 0 || args.ViewportControl is not { } viewport ||
                viewport != system._eye.MainViewport || args.MapId != system._map ||
                system._players.LocalEntity != system._user)
                return;

            var position = system._transform.GetWorldPosition(system._user);
            if (!args.WorldBounds.Contains(position))
                return;

            var matrix = viewport.GetWorldToScreenMatrix();
            var center = Vector2.Transform(position, matrix);
            var scale = (viewport as Control)?.UIScale ?? 1f;
            var fade = Math.Clamp((float) (system._expires - system._timing.CurTime).TotalSeconds / 0.25f, 0, 1);
            foreach (var (arc, lane) in system._signals)
            {
                var radius = (108 + 12 * lane) * scale;
                var width = (3 + 5 * arc.Strength) * scale;
                var color = new Color(0.25f + 0.55f * arc.Strength, 1f, 0.94f, (0.4f + 0.6f * arc.Strength) * fade);
                // Leave even a distant single tile visible. Project world directions through the
                // viewport so a rotating camera changes the bearing without changing ring radius.
                var sweep = MathF.Max(arc.Sweep, 3 * scale / radius);
                var start = arc.Start + (arc.Sweep - sweep) / 2;
                var steps = Math.Clamp((int) MathF.Ceiling(Segments * sweep / MathF.Tau), 1, Segments);
                for (var i = 0; i <= steps; i++)
                {
                    var angle = start + sweep * i / steps;
                    var direction = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
                    var normal = Vector2.Normalize(Vector2.TransformNormal(direction, matrix));
                    _vertices[2 * i] = center + normal * (radius - width / 2 - scale);
                    _vertices[2 * i + 1] = center + normal * (radius + width / 2 + scale);
                }
                var strip = _vertices.AsSpan(0, 2 * (steps + 1));
                args.ScreenHandle.DrawPrimitives(DrawPrimitiveTopology.TriangleStrip, strip, Color.Black.WithAlpha(0.7f * fade));
                for (var i = 0; i < strip.Length; i += 2)
                {
                    var inset = (strip[i + 1] - strip[i]) * (scale / (width + 2 * scale));
                    strip[i] += inset;
                    strip[i + 1] -= inset;
                }
                args.ScreenHandle.DrawPrimitives(DrawPrimitiveTopology.TriangleStrip, strip, color);
            }
        }
    }
}
