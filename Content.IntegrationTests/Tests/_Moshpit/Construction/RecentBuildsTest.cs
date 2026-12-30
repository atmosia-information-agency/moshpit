#nullable enable
using System.Linq;
using Content.Client.Construction;
using Content.IntegrationTests.Fixtures;
using Robust.Shared.ContentPack;
using Robust.Shared.Network;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed class RecentBuildsTest : GameTest
{
    public override PoolSettings PoolSettings => new() { InLobby = true, Dirty = true, Map = "" };

    private static string Recipe(int index) => $"TestRecentBuild{index}";

    [TestPrototypes]
    private static readonly string Prototypes = """
        - type: entity
          id: TestRecentBuildOutput
          components:
          - type: Construction
            graph: TestRecentBuildGraph
            node: result

        - type: constructionGraph
          id: TestRecentBuildGraph
          graph:
          - node: start
            edges:
            - to: result
              steps:
              - component: Item
                name: construction-graph-tag-manipulator
          - node: result
            entity: TestRecentBuildOutput

        """ + string.Join("\n", Enumerable.Range(0, ConstructionSystem.RecentBuildLimit + 1).Select(i => $"""
        - type: construction
          id: {Recipe(i)}
          hide: true
          graph: TestRecentBuildGraph
          targetNode: result
        """));

    [Test]
    public async Task WheelSurvivesReconnection()
    {
        var userData = Client.ResolveDependency<IResourceManager>().UserData;
        var path = new ResPath("/moshpit-recent-builds.txt");
        userData.TryReadAllText(path, out var previous);
        var net = Client.ResolveDependency<IClientNetManager>();
        try
        {
            // The pool can retain a previous builder's pins. Start with an empty wheel.
            if (previous != null)
            {
                await Client.WaitPost(() => userData.Delete(path));
                await Reconnect();
            }
            var original = Client.System<ConstructionSystem>();
            await Client.WaitAssertion(() =>
            {
                original.RecordBuild(Recipe(0));
                original.RecordBuild(Recipe(1));
                original.ToggleBuildPin(1);
                var limit = original.RecentBuilds.Count;
                for (var i = 2; i <= limit; i++)
                    original.RecordBuild(Recipe(i));

                Assert.That(original.RecentBuilds[1], Is.EqualTo((Recipe(0), true)));
                Assert.That(original.RecentBuilds.Where(slot => !slot.Pinned).Select(slot => slot.PrototypeId),
                    Is.EqualTo(Enumerable.Range(2, limit - 1).Reverse().Select(Recipe)));
                Assert.That(userData.Exists(path));
            });
            await Reconnect();
            await Client.WaitAssertion(() =>
            {
                var restored = Client.System<ConstructionSystem>();
                Assert.That(restored, Is.Not.SameAs(original));
                Assert.That(restored.RecentBuilds, Is.EqualTo(original.RecentBuilds));
                userData.WriteAllText(path, $"*MissingRecipe\n*{Recipe(0)}\n-invalid\n-{Recipe(2)}\n-{Recipe(2)}\n-{Recipe(1)}\n");
            });
            await Reconnect();
            await Client.WaitAssertion(() =>
            {
                var restored = Client.System<ConstructionSystem>();
                Assert.That(restored.RecentBuilds.Count(s => s.PrototypeId != null), Is.EqualTo(3));
                Assert.That(restored.RecentBuilds[1], Is.EqualTo((Recipe(0), true)));
                restored.RecordBuild(Recipe(1));
                Assert.That(restored.RecentBuilds[0], Is.EqualTo((Recipe(1), false)));
                Assert.That(restored.RecentBuilds[2], Is.EqualTo((Recipe(2), false)));
            });
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                if (previous != null)
                    userData.WriteAllText(path, previous);
                else if (userData.Exists(path))
                    userData.Delete(path);
            });
        }

        async Task Reconnect()
        {
            await Client.WaitPost(() => net.ClientDisconnect("Testing local wheel persistence"));
            await RunTicksSync(20);
            Client.SetConnectTarget(Server);
            await Client.WaitPost(() => net.ClientConnect(null!, 0, "WheelTest"));
            await RunTicksSync(20);
        }
    }
}
