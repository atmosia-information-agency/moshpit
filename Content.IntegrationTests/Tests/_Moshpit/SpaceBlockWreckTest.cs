#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Moshpit.Server.SpaceBlock;
using Content.Server.GameTicking;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using static Content.Moshpit.Server.SpaceBlock.SpaceBlockWreckField;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed class SpaceBlockWreckTest : GameTest
{
    public override PoolSettings PoolSettings => new() { InLobby = true, Dirty = true, Map = "" };

    private SpaceBlockRuleComponent Match => SEntMan.AllEntities<SpaceBlockRuleComponent>().Single().Comp;
    private EntityUid Player => Match.Members[Pair.Player!.UserId].Body!.Value;

    private void AssertGuardCount(UnvisitedWreck site)
    {
        var guards = SEntMan.AllEntities<WreckGuardComponent>().Count(e => e.Comp.Home.EntityId == site.Grid);
        Assert.That(guards, Is.EqualTo(site.Site.Guarded ? Match.Wrecks[site.Site.Kind].Guards : 0));
    }

    private async Task Start()
    {
        var ticker = Server.System<ServerGameTicker>();
        await Server.WaitPost(() =>
        {
            ticker.SetGamePreset("MoshpitSpaceBlock");
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
        });
        await Pair.RunTicksSync(36);
    }

    [Test]
    public async Task GuardDistribution()
    {
        await Start();
        await Server.WaitAssertion(() =>
        {
            var field = Match.Field;
            var expected = Match.Wrecks.Where(p => field.StarterGuarded(p.Key)).Sum(p => p.Key switch
            {
                WreckKind.Armory => p.Value.Guards,
                WreckKind.SignalBox or WreckKind.Checkpoint => 0,
                _ => 2 * p.Value.Guards,
            });
            Assert.That(SEntMan.AllEntities<WreckGuardComponent>().Count(), Is.EqualTo(expected));
            var sites = Enumerable.Range(0, 10000).Select(x => field.SiteFor(new Vector2i(x, 0))).ToArray();
            foreach (var kind in Enum.GetValues<WreckKind>())
            {
                var group = sites.Where(site => site.Kind == kind).ToArray();
                Assert.That(group.Length, Is.GreaterThan(1000));
                Assert.That(group.Count(site => site.Guarded) / (double) group.Length, Is.InRange(0.65, 0.85));
            }
        });
    }

    [Test]
    public async Task ConnectedLayouts()
    {
        await Start();
        await Server.WaitAssertion(() =>
        {
            var tiles = Server.ResolveDependency<ITileDefinitionManager>();
            foreach (var kind in Enum.GetValues<WreckKind>())
            {
                var profile = Match.Wrecks[kind];
                Assert.That(tiles[profile.Deck].ID, Is.EqualTo(profile.Deck.Id));
                Assert.That(tiles[profile.Stripe].ID, Is.EqualTo(profile.Stripe.Id));
                var items = profile.Cargo.Select(c => c.Item).Concat(profile.Extras).Concat(profile.Fixtures);
                Assert.That(items.Any(item => SProtoMan.Index(item).Components.ContainsKey("Jetpack")), Is.False);
                var layouts = new HashSet<string>();
                for (var seed = 0; seed < 100; seed++)
                {
                    var plan = new SpaceBlockWreckPlan(kind, profile, seed);
                    var cells = plan.Tiles.Select(t => t.Cell).ToHashSet();
                    layouts.Add(string.Join(" ", cells));
                    Assert.That(cells.Count, Is.EqualTo(plan.Tiles.Count));
                    Assert.That(plan.Contents.All(item => cells.Contains(item.Cell)), Is.True);
                    Assert.That(plan.Contents.All(item => item.Cell != SpaceBlockWreckPlan.Center), Is.True);
                    Assert.That(plan.Contents.Select(o => o.Cell), Is.Unique);
                    Assert.That(plan.Contents.Where(o => profile.Cargo.Any(c => c.Item == o.Item))
                        .All(o => Math.Abs(o.Cell.X - SpaceBlockWreckPlan.Center.X) == 1), Is.True);
                    Assert.That(profile.Cargo.All(cargo => plan.Contents.Any(o => o.Item == cargo.Item)), Is.True);
                    var pending = new Stack<Vector2i>();
                    pending.Push(SpaceBlockWreckPlan.Center);
                    while (pending.TryPop(out var cell))
                    {
                        if (!cells.Remove(cell))
                            continue;
                        pending.Push(cell + Vector2i.Up);
                        pending.Push(cell - Vector2i.Up);
                        pending.Push(cell + Vector2i.Right);
                        pending.Push(cell - Vector2i.Right);
                    }
                    Assert.That(cells, Is.Empty, $"Detached tiles in {kind} seed {seed}");
                }
                Assert.That(layouts.Count, Is.GreaterThan(80));
            }
        });
    }

    [Test]
    public async Task ExploreAndReturn()
    {
        await Start();
        var transform = Server.System<SharedTransformSystem>();
        var original = Vector2.Zero;
        UnvisitedWreck[] first = [];
        await Server.WaitAssertion(() =>
        {
            original = transform.GetWorldPosition(Player);
            first = Match.Field.Loaded.Values.OrderByDescending(w => w.Site.Guarded ? Match.Wrecks[w.Site.Kind].Guards : 0).ToArray();
            Assert.That(first.Length, Is.GreaterThanOrEqualTo(2));
            // Remove an item at range, without triggering a visit in person.
            SEntMan.DeleteEntity(first[0].Objects[0].Uid);
            transform.SetWorldPosition(Player, new Vector2(2200, -1800));
        });
        await Pair.RunTicksSync(45);
        await Server.WaitAssertion(() =>
        {
            var field = Match.Field;
            Assert.That(SEntMan.Deleted(first[0].Grid), Is.False);
            Assert.That(field.Visited, Does.Contain(first[0].Site.Sector));
            AssertGuardCount(first[0]);
            foreach (var wreck in first.Skip(1))
            {
                Assert.That(SEntMan.Deleted(wreck.Grid), Is.True, $"Leaked {wreck.Site.Kind} at {wreck.Site.Position}");
                Assert.That(wreck.Objects.All(o => SEntMan.Deleted(o.Uid)), Is.True);
            }
            Assert.That(field.Loaded.Count, Is.GreaterThan(4));
            Assert.That(field.Loaded.Values.All(w => w.Site.Sector.X > 0 && w.Site.Sector.Y < 0), Is.True);
            transform.SetWorldPosition(Player, original);
        });
        await Pair.RunTicksSync(45);
        await Server.WaitAssertion(() =>
        {
            var field = Match.Field;
            Assert.That(field.Loaded.ContainsKey(first[0].Site.Sector), Is.False);
            Assert.That(field.Visited.Count, Is.EqualTo(1));
            foreach (var wreck in first.Skip(1))
            {
                var rebuilt = field.Loaded[wreck.Site.Sector];
                Assert.That(rebuilt.Site, Is.EqualTo(wreck.Site));
                Assert.That(rebuilt.Rotation, Is.EqualTo(wreck.Rotation));
                Assert.That(rebuilt.Objects.Select(o => (o.Cell, o.Count)), Is.EqualTo(wreck.Objects.Select(o => (o.Cell, o.Count))));
            }
        });
    }

    [Test]
    public async Task UntouchedSectorsUnloadDuringLongTrips()
    {
        await Start();
        var transform = Server.System<SharedTransformSystem>();
        // Long journeys require a ship. Stay on deck while moving between distant regions.
        for (var i = 1; i <= 12; i++)
        {
            await Server.WaitPost(() => transform.SetWorldPosition(SComp<TransformComponent>(Player).GridUid!.Value,
                new Vector2(i * 500, -1200)));
            await Pair.RunTicksSync(36);
            await Server.WaitAssertion(() =>
            {
                var field = Match.Field;
                Assert.That(field.Loaded.Count, Is.InRange(4, 25));
                Assert.That(field.Visited, Is.Empty);
                var map = transform.GetMapCoordinates(Player).MapId;
                var grids = SEntMan.AllEntities<MapGridComponent>().Count(e => transform.GetMapCoordinates(e.Owner).MapId == map);
                Assert.That(grids, Is.EqualTo(11 + field.Loaded.Count));
            });
        }
    }

    [Test]
    public async Task ClaimedWreckLeavesItsSector()
    {
        await Start();
        var transform = Server.System<SharedTransformSystem>();
        UnvisitedWreck site = default;
        await Server.WaitPost(() =>
        {
            site = Match.Field.Loaded.Values.First();
            transform.SetCoordinates(Player, new EntityCoordinates(site.Grid, 7.5f, 7.5f));
        });
        await Pair.RunTicksSync(16);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Match.Field.Visited, Does.Contain(site.Site.Sector));
            AssertGuardCount(site);
            Assert.That(Match.Field.Loaded.ContainsKey(site.Site.Sector), Is.False);
            transform.SetWorldPosition(site.Grid, new Vector2(-1900, 1300));
        });
        await Pair.RunTicksSync(32);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(site.Grid), Is.False);
            Assert.That(SComp<TransformComponent>(Player).GridUid, Is.EqualTo(site.Grid));
            Assert.That(Match.Field.Loaded.Count, Is.GreaterThan(4));
            transform.SetWorldPosition(Player, site.Site.Position + new Vector2(45, 0));
        });
        await Pair.RunTicksSync(36);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(site.Grid), Is.False);
            Assert.That(Match.Field.Loaded.ContainsKey(site.Site.Sector), Is.False);
        });
    }
}
