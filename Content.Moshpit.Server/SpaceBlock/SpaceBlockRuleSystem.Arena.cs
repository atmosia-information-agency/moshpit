using System;
using System.Numerics;
using Content.Server.Destructible.Thresholds;
using Content.Server.Destructible.Thresholds.Behaviors;
using Content.Shared.Destructible;
using Content.Shared.Destructible.Thresholds.Triggers;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Moshpit.Server.SpaceBlock;

public sealed partial class SpaceBlockRuleSystem
{
    [Dependency] private SpaceBlockWreckSystem _wrecks = default!;

    private void SetUpArena(EntityUid rule, SpaceBlockRuleComponent match, int ready)
    {
        // Freeze both teams' settings before any players spawn. Late joins never move a built base.
        var layout = ready switch
        {
            <= 2 => match.Duel,
            <= 4 => match.Small,
            _ => match.Standard,
        };
        var (center, offset) = RollHubPlacement(layout, RobustRandom);
        SetUpBase(match.Red, layout, center + offset);
        SetUpBase(match.Blue, layout, center - offset);
        _wrecks.SetUp(Comp<SpaceBlockWrecksComponent>(rule), layout, center, offset);
    }

    public static (Vector2 Center, Vector2 Offset) RollHubPlacement(SpaceBlockLayout layout, IRobustRandom random)
    {
        var center = random.NextVector2Box(500, 500);
        if (!random.Prob(0.85f))
            return (center, random.NextVector2(layout.MinSeparation, layout.MaxSeparation) / 2);

        // Both hubs and the armory sit on tile centers. Keep one row or column through all three decks.
        center = new Vector2(MathF.Floor(center.X) + 0.5f, MathF.Floor(center.Y) + 0.5f);
        var lateral = random.Next(-2, 3);
        // Bound the full hub-to-hub distance, not just its projection along the bridge.
        float Along(float separation) => MathF.Sqrt(separation * separation / 4 - lateral * lateral);
        var min = (int) MathF.Ceiling(Along(layout.MinSeparation));
        var max = (int) MathF.Floor(Along(layout.MaxSeparation));
        var along = random.Next(min, max + 1);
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
}
