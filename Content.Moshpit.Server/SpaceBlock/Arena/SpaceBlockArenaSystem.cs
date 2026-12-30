using System;
using System.Collections.Generic;
using System.Numerics;
using Content.Server.Destructible;
using Content.Server.Destructible.Thresholds;
using Content.Server.Destructible.Thresholds.Behaviors;
using Content.Server.GameTicking;
using Content.Server.Shuttles.Systems;
using Content.Shared.Destructible;
using Content.Shared.Destructible.Thresholds.Triggers;
using Content.Shared.Shuttles.Components;
using Content.Shared.Spawners.Components;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Player;
using Robust.Shared.Random;

namespace Content.Moshpit.Server.SpaceBlock;

/// <summary>The owning hub grid supplies the variant for this map marker.</summary>
[RegisterComponent]
public sealed partial class SpaceBlockTeamMarkerComponent : Component;

/// <summary>Both bases are in place. Optional arena features share the original geometry.</summary>
[ByRefEvent]
public readonly record struct SpaceBlockArenaReadyEvent(SpaceBlockLayout Layout, Vector2 Center, Vector2 Offset)
{
    public float Radius => Offset.Length() * 2;
}

public sealed partial class SpaceBlockArenaSystem : EntitySystem
{
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private ITileDefinitionManager _tiles = default!;
    [Dependency] private SpaceBlockSentrySystem _sentries = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private ISharedPlayerManager _players = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private DestructibleSystem _destructible = default!;
    [Dependency] private ShuttleSystem _shuttles = default!;
    [Dependency] private ServerGameTicker _ticker = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    [SubscribeLocalEvent]
    private void OnLoadingMaps(LoadingMapsEvent args)
    {
        // A development map override can bypass the preset pool. This rule requires both starting grids.
        foreach (var rule in _ticker.GetAddedGameRules<SpaceBlockRuleComponent>())
        {
            args.Maps[0] = ProtoMan.Index(rule.Comp.Arena);
            break;
        }
    }

    public void SetUp(Entity<SpaceBlockRuleComponent> rule)
    {
        var match = rule.Comp;
        // The map is loaded but paused until after rules start. Place the platforms before players spawn.
        var hubs = AllEntityQuery<SpaceBlockHubComponent, TransformComponent>();
        while (hubs.MoveNext(out var uid, out var hub, out var xform))
        {
            if (xform.GridUid is not { } grid || xform.MapID != _ticker.DefaultMap)
                continue;

            var home = match.Base(hub.Team);
            if (home.Hub.IsValid())
                throw new InvalidOperationException($"Duplicate {hub.Team} SpaceBlock hub");
            home.Hub = uid;
            hub.Rule = rule.Owner;
            home.Grid = grid;
            home.HubPosition = xform.LocalPosition;
            if (_config.GetCVar(SpaceBlockCVars.FixedBases))
                FixGrid(grid);
        }

        if (!match.Red.Hub.IsValid() || !match.Blue.Hub.IsValid() || match.Red.Grid == match.Blue.Grid)
            throw new InvalidOperationException("SpaceBlock needs two separate platforms with one hub each.");

        ApplyVariants(match.Red);
        ApplyVariants(match.Blue);

        var sentries = AllEntityQuery<SpaceBlockSentryComponent, TransformComponent>();
        while (sentries.MoveNext(out var uid, out var sentry, out var xform))
        {
            if (xform.GridUid == match.Red.Grid)
                _sentries.Connect((uid, sentry), match.Red);
            else if (xform.GridUid == match.Blue.Grid)
                _sentries.Connect((uid, sentry), match.Blue);
        }

        var spawns = AllEntityQuery<SpawnPointComponent, TransformComponent>();
        while (spawns.MoveNext(out _, out var point, out var transform))
        {
            if (point.SpawnType is not (SpawnPointType.LateJoin or SpawnPointType.Job))
                continue;
            if (transform.GridUid == match.Red.Grid)
                match.Red.SpawnPoints.Add(transform.LocalPosition);
            else if (transform.GridUid == match.Blue.Grid)
                match.Blue.SpawnPoints.Add(transform.LocalPosition);
        }
        if (match.Red.SpawnPoints.Count == 0 || match.Blue.SpawnPoints.Count == 0)
            throw new InvalidOperationException("Each SpaceBlock platform needs spawn points.");

        SetUpArena(rule.Owner, match, _players.PlayerCount);
    }

    // Resolve only the markers on this platform. Ordinary mapped entities keep their data and links.
    private void ApplyVariants(SpaceBlockBase home)
    {
        if (home.Tiles.Count != 0)
        {
            var grid = Comp<MapGridComponent>(home.Grid);
            var changes = new List<(Vector2i, Tile)>();
            foreach (var cell in _map.GetAllTiles(home.Grid, grid))
            {
                var tile = cell.Tile;
                if (!home.Tiles.TryGetValue(_tiles[tile.TypeId].ID, out var replacement))
                    continue;

                changes.Add((cell.GridIndices, new Tile(_tiles[replacement].TileId, tile.Flags,
                    rotationMirroring: tile.RotationMirroring)));
            }
            _map.SetTiles(home.Grid, grid, changes);
        }

        var markers = new List<EntityUid>();
        var children = Transform(home.Grid).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (HasComp<SpaceBlockTeamMarkerComponent>(child))
                markers.Add(child);
        }

        foreach (var marker in markers)
        {
            if (MetaData(marker).EntityPrototype is not { } prototype ||
                !home.Markers.TryGetValue(prototype.ID, out var replacement))
                throw new InvalidOperationException($"No replacement for {ToPrettyString(marker)} at {ToPrettyString(home.Hub)}.");

            var transform = Transform(marker);
            SpawnAttachedTo(replacement, transform.Coordinates, rotation: transform.LocalRotation);
            Del(marker);
        }
    }

    private void FixGrid(EntityUid grid)
    {
        // ShuttleSystem enables every grid at startup, even when the map specified static physics.
        if (TryComp<ShuttleComponent>(grid, out var shuttle) && shuttle.Enabled)
            _shuttles.Toggle(grid, shuttle);
    }

    private void SetUpArena(EntityUid rule, SpaceBlockRuleComponent match, int players)
    {
        // Freeze both teams' settings before any players spawn. Late joins never move a built base.
        var layout = Array.Find(match.Layouts, tier => players <= tier.MaxPlayers)
            ?? throw new InvalidOperationException($"No SpaceBlock layout for {players} connected players.");
        var (center, offset) = RollHubPlacement(layout, _random, match.Placement);
        SetUpBase(match.Red, layout, center + offset);
        SetUpBase(match.Blue, layout, center - offset);
        var readyEvent = new SpaceBlockArenaReadyEvent(layout, center, offset);
        RaiseLocalEvent(rule, ref readyEvent);
    }

    public static (Vector2 Center, Vector2 Offset) RollHubPlacement(SpaceBlockLayout layout, IRobustRandom random,
        SpaceBlockPlacement placement)
    {
        var spread = placement.CenterSpread;
        var maxOffset = placement.MaxLateralOffset;
        if (!(spread >= 0 && float.IsFinite(spread) && placement.AlignmentChance is >= 0 and <= 1 &&
              maxOffset >= 0 && layout.MaxSeparation < int.MaxValue &&
              layout.MinSeparation > 2f * maxOffset && layout.MaxSeparation >= layout.MinSeparation))
            throw new InvalidOperationException("Invalid SpaceBlock arena placement bounds.");

        // A narrow range may fit only some lateral offsets. Validate before the alignment roll
        // so an impossible tier always fails, even when this round would get a random bearing.
        var feasible = new List<(int Lateral, int Min, int Max)>();
        if (placement.AlignmentChance > 0)
        {
            for (var side = -maxOffset; side <= maxOffset; side++)
            {
                double Along(double distance) => Math.Sqrt(distance * distance / 4 - (double)side * side);
                var min = (int) Math.Ceiling(Along(layout.MinSeparation));
                var max = (int) Math.Floor(Along(layout.MaxSeparation));
                if (min <= max)
                    feasible.Add((side, min, max));
            }
            if (feasible.Count == 0)
                throw new InvalidOperationException("No whole-tile offset fits the selected hub separation.");
        }

        var center = random.NextVector2Box(spread, spread);
        if (!random.Prob(placement.AlignmentChance))
            return (center, random.NextVector2(layout.MinSeparation, layout.MaxSeparation) / 2);

        // Both hubs and the armory sit on tile centers. Keep one row or column through all three decks.
        center = new Vector2(MathF.Floor(center.X) + 0.5f, MathF.Floor(center.Y) + 0.5f);
        var (lateral, minimum, maximum) = random.Pick(feasible);
        var along = random.Next(minimum, maximum + 1);
        if (random.Prob(0.5f))
            along = -along;
        var offset = random.Prob(0.5f) ? new Vector2(along, lateral) : new Vector2(lateral, along);
        return (center, offset);
    }

    private void SetUpBase(SpaceBlockBase home, SpaceBlockLayout layout, Vector2 position)
    {
        _transform.SetWorldPosition(home.Grid, position - home.HubPosition);
        _destructible.AddThreshold(home.Hub, new DamageThreshold
        {
            Trigger = new DamageTrigger { Damage = layout.HubHealth },
            Behaviors = { new DoActsBehavior { Acts = ThresholdActs.Destruction } },
        }, null);

        foreach (var supply in layout.Supplies)
            SpawnAtPosition(supply.Item, new EntityCoordinates(home.Grid, home.HubPosition + supply.Offset));
    }
}
