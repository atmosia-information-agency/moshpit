using System.Collections.Generic;
using System.Numerics;
using Content.Moshpit.Shared.LongMarch;
using Content.Shared.GameTicking;
using Robust.Client.Player;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Maths;
using Robust.Shared.Player;

namespace Content.Moshpit.Client.LongMarch;

public sealed partial class MentalMapSystem : EntitySystem
{
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private MentalMapWindow? _window;
    private (Vector2 Size, Vector2 Position, float Zoom)? _minimap;
    private NetEntity _grid;
    private readonly Dictionary<Vector2i, byte[]> _chunks = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeNetworkEvent<MarchMapFrame>(OnFrame);
        SubscribeNetworkEvent<MarchMapClose>(_ => Close());
        SubscribeNetworkEvent<RoundRestartCleanupEvent>(_ => Reset());
        SubscribeLocalEvent<LocalPlayerDetachedEvent>(_ => Close());
    }

    public override void Shutdown()
    {
        Reset();
        base.Shutdown();
    }

    [SubscribeLocalEvent]
    private void OnStatusShutdown(Entity<LongMarchStatusComponent> player, ref ComponentShutdown args)
    {
        if (_players.LocalEntity == player.Owner)
            Close();
    }

    private void Reset()
    {
        Close();
        _minimap = null;
        _chunks.Clear();
        _grid = default;
    }

    private void Close()
    {
        var window = _window;
        _window = null;
        window?.Close();
    }

    private void OnFrame(MarchMapFrame frame)
    {
        if (_grid != frame.Grid)
        {
            Reset();
            _grid = frame.Grid;
        }
        // A final batch can arrive after the player closed the window or changed bodies.
        foreach (var chunk in frame.Chunks)
            _chunks[chunk.Index] = chunk.Cells;

        if (_players.LocalEntity is not { } viewer || GetNetEntity(viewer) != frame.Viewer ||
            !HasComp<LongMarchStatusComponent>(viewer))
            return;

        if (frame.Open)
        {
            Close();
            var regularMap = frame.Source == null;
            var window = new MentalMapWindow();
            _window = window;
            window.Command += command => RaiseNetworkEvent(command);
            window.Navigate += (id, position) => RaiseNetworkEvent(new MarchMapTrack(id, position));
            window.OnClose += () =>
            {
                if (regularMap)
                    _minimap = window.MinimapView;
                if (_window != window)
                    return;
                _window = null;
                RaiseNetworkEvent(new MarchMapClose());
            };
            window.OpenMap(regularMap ? _minimap : null);
        }
        _window?.Refresh(frame, _chunks);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        // Use the predicted local body. The ghost follows a survivor, but its pin marks the death site.
        if (_window == null || _players.LocalEntity is not { } viewer ||
            !TryComp<LongMarchStatusComponent>(viewer, out var status) || status.Waiting)
            return;

        _window.MovePlayer(_transform.GetWorldPosition(viewer));
    }
}
