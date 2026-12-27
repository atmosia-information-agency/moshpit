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

    [Test]
    public async Task WheelSurvivesReconnection()
    {
        var userData = Client.ResolveDependency<IResourceManager>().UserData;
        var path = new ResPath("/moshpit-recent-builds.txt");
        var net = Client.ResolveDependency<IClientNetManager>();
        var original = Client.System<ConstructionSystem>();
        await Client.WaitAssertion(() =>
        {
            original.RecordBuild("Wall");
            original.RecordBuild("MetalRod");
            original.ToggleBuildPin(1);
            original.RecordBuild("Window");
            Assert.That(userData.Exists(path));
        });
        await Reconnect();
        await Client.WaitAssertion(() =>
        {
            var restored = Client.System<ConstructionSystem>();
            Assert.That(restored, Is.Not.SameAs(original));
            Assert.That(restored.RecentBuilds, Is.EqualTo(original.RecentBuilds));
            Assert.That(restored.RecentBuilds[1], Is.EqualTo(("Wall", true)));
            userData.WriteAllText(path, "*MissingRecipe\n*Wall\n-invalid\n-Window\n-Window\n-MetalRod\n");
        });
        await Reconnect();
        await Client.WaitAssertion(() =>
        {
            var restored = Client.System<ConstructionSystem>();
            Assert.That(restored.RecentBuilds.Count(s => s.PrototypeId != null), Is.EqualTo(3));
            Assert.That(restored.RecentBuilds[1], Is.EqualTo(("Wall", true)));
            restored.RecordBuild("MetalRod");
            Assert.That(restored.RecentBuilds[0], Is.EqualTo(("MetalRod", false)));
            Assert.That(restored.RecentBuilds[2], Is.EqualTo(("Window", false)));
        });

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
