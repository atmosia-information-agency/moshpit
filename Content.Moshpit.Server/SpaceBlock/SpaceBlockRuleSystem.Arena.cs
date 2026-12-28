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
        var center = RobustRandom.NextVector2Box(500, 500);
        var offset = RobustRandom.NextVector2(layout.MinSeparation, layout.MaxSeparation) / 2;
        SetUpBase(match.Red, layout, center + offset);
        SetUpBase(match.Blue, layout, center - offset);
        _wrecks.SetUp(Comp<SpaceBlockWrecksComponent>(rule), layout, center, offset);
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
