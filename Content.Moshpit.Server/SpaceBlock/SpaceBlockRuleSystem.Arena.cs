using System;
using System.Numerics;
using Content.Server.Destructible.Thresholds;
using Content.Server.Destructible.Thresholds.Behaviors;
using Content.Shared.Destructible;
using Content.Shared.Destructible.Thresholds.Triggers;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Moshpit.Server.SpaceBlock;

public sealed partial class SpaceBlockRuleSystem
{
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
        SetUpBase(match.Red, layout, center + offset);
        SetUpBase(match.Blue, layout, center - offset);
        match.Field.Seed = RobustRandom.Next();
        match.Field.RedStart = center + offset;
        match.Field.BlueStart = center - offset;
        // Reserve room for the four local wrecks even after crews tow them away.
        match.Field.StartRadius = Math.Max(58, layout.WreckDistance) + 24;
        PlaceFlanks(match, layout, center + offset, axis, side);
        PlaceFlanks(match, layout, center - offset, -axis, side);

        // Both teams have the same distance to the armory. Leave the direct line between hubs clear.
        match.Field.Armory = center + side * (RobustRandom.Prob(0.5f) ? 1 : -1) * layout.WreckDistance * 0.55f;
        PlaceWreck(match, WreckKind.Armory, match.Field.Armory, RobustRandom.Next());
    }

    private void SetUpBase(SpaceBlockBase home, SpaceBlockLayout layout, Vector2 position)
    {
        _transform.SetWorldPosition(home.Grid, position - home.HubPosition);
        _destructible.AddThreshold(home.Hub, new DamageThreshold
        {
            Trigger = new DamageTrigger { Damage = layout.HubHealth },
            Behaviors = { new DoActsBehavior { Acts = ThresholdActs.Destruction } },
        }, null);

        SetUpDefenses(home);

        void Drop(EntProtoId id, int x, int y) =>
            SpawnAtPosition(id, new EntityCoordinates(home.Grid, home.HubPosition + new Vector2(x, y)));

        for (var i = 0; i < layout.Sledgehammers; i++)
        {
            var y = i - layout.Sledgehammers / 2;
            Drop("Sledgehammer", 5, y);
        }
        for (var i = 0; i < layout.Pistols; i++)
        {
            var x = i < 2 ? -1 : 1;
            var y = i % 2 == 0 ? -5 : 5;
            Drop("WeaponPistolMk58", 2 * x, y);
            Drop("MagazinePistol", x, y);
        }
    }

    private void PlaceFlanks(SpaceBlockRuleComponent match, SpaceBlockLayout layout, Vector2 position, Vector2 axis, Vector2 side)
    {
        var flank = side * layout.WreckDistance * (RobustRandom.Prob(0.5f) ? 1 : -1);
        PlaceWreck(match, WreckKind.Drydock, position + flank + axis * RobustRandom.NextFloat(-8, 8), RobustRandom.Next());
        PlaceWreck(match, WreckKind.Clinic, position - flank + axis * RobustRandom.NextFloat(-8, 8), RobustRandom.Next());

        // The guarded sites face away from the opposing hub, on separate bearings from the
        // two flanks. Even the farthest center (50 m out, 29 m across) is within 58 m.
        var across = RobustRandom.Prob(0.5f) ? side : -side;
        Vector2 Outward(Vector2 lateral) =>
            position + axis * RobustRandom.NextFloat(44, 50) + lateral * RobustRandom.NextFloat(23, 29);
        PlaceWreck(match, WreckKind.Freighter, Outward(across), RobustRandom.Next());
        PlaceWreck(match, WreckKind.Solar, Outward(-across), RobustRandom.Next());
    }
}
