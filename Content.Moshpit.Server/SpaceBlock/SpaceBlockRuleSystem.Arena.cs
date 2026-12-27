using System;
using System.Numerics;
using Content.Server.Destructible.Thresholds;
using Content.Server.Destructible.Thresholds.Behaviors;
using Content.Shared.Destructible;
using Content.Shared.Destructible.Thresholds.Triggers;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.IoC;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Utility;

namespace Content.Moshpit.Server.SpaceBlock;

public sealed partial class SpaceBlockRuleSystem
{
    [Dependency] private MapLoaderSystem _loader = default!;

    private void SetUpArena(SpaceBlockRuleComponent match, int ready)
    {
        // Freeze both teams' settings before any players spawn. Late joins never move a built base.
        var layout = ready switch
        {
            <= 2 => match.Duel,
            <= 4 => match.Small,
            _ => match.Standard,
        };
        var center = RobustRandom.NextVector2Box(500, 500);
        var offset = RobustRandom.NextVector2(layout.MinSeparation, layout.MaxSeparation) / 2;
        var axis = Vector2.Normalize(offset);
        var side = new Vector2(-axis.Y, axis.X);
        SetUpBase(match.Red, layout, center + offset, axis, side);
        SetUpBase(match.Blue, layout, center - offset, axis, side);

        // Both teams have the same distance to the armory. Leave the direct line between hubs clear.
        PlaceWreck("armory", center + side * (RobustRandom.Prob(0.5f) ? 1 : -1) * layout.WreckDistance * 0.55f);
    }

    private void SetUpBase(SpaceBlockBase home, SpaceBlockLayout layout, Vector2 position, Vector2 axis, Vector2 side)
    {
        _transform.SetWorldPosition(home.Grid, position - home.HubPosition);
        _destructible.AddThreshold(home.Hub, new DamageThreshold
        {
            Trigger = new DamageTrigger { Damage = layout.HubHealth },
            Behaviors = { new DoActsBehavior { Acts = ThresholdActs.Destruction } },
        }, null);

        void Drop(EntProtoId id, int x, int y) =>
            SpawnAtPosition(id, new EntityCoordinates(home.Grid, home.HubPosition + new Vector2(x, y)));

        for (var i = 0; i < layout.Kits; i++)
        {
            var y = i - layout.Kits / 2;
            Drop("JetpackBlueFilled", -5, y);
            Drop("Sledgehammer", 5, y);
        }
        for (var i = 0; i < layout.Pistols; i++)
        {
            var x = i < 2 ? -1 : 1;
            var y = i % 2 == 0 ? -5 : 5;
            Drop("WeaponPistolMk58", 2 * x, y);
            Drop("MagazinePistol", x, y);
        }

        // Independently swap the two flanks and vary their approach angles without overlapping bases.
        var flank = side * layout.WreckDistance * (RobustRandom.Prob(0.5f) ? 1 : -1);
        PlaceWreck("drydock", position + flank + axis * RobustRandom.NextFloat(-8, 8));
        PlaceWreck("clinic", position - flank + axis * RobustRandom.NextFloat(-8, 8));
    }

    private void PlaceWreck(string site, Vector2 center)
    {
        var path = new ResPath($"/Maps/_Moshpit/Wrecks/{site}.yml");
        var rotation = Angle.FromDegrees(90 * RobustRandom.Next(4));
        // Each salvage grid is authored around the middle tile of an 11 by 11 footprint.
        var origin = center - rotation.RotateVec(new Vector2(5.5f));
        if (!_loader.TryLoadGrid(_ticker.DefaultMap, path, out _, offset: origin, rot: rotation))
            throw new InvalidOperationException($"Failed to load SpaceBlock wreck {path}");
    }
}
