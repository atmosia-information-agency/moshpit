#nullable enable
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Chat.Systems;
using Content.Shared.CCVar;
using Content.Shared.Chat;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests.Moshpit;

public sealed partial class MoshpitChatTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Dirty = true };

    private sealed partial class SpeechListener : EntitySystem
    {
        public string? Message;

        public override void Initialize()
        {
            base.Initialize();
            SubscribeLocalEvent<EntitySpokeEvent>(ev => Message = ev.Message);
        }
    }

    [Test, RunOnSide(Side.Server)]
    public void PreserveSpeechAndRadioCase()
    {
        using var preset = Server.ResolveDependency<IResourceManager>().ContentFileRead("/ConfigPresets/Moshpit.toml");
        Server.CfgMan.LoadFromTomlStream(preset);
        Assert.That(Server.CfgMan.GetCVar(CCVars.ChatSanitizerEnabled), Is.False);
        Assert.That(Server.CfgMan.GetCVar(CCVars.ChatPunctuation), Is.False);

        var chat = Server.System<ChatSystem>();
        var listener = Server.System<SpeechListener>();
        var map = Server.System<SharedMapSystem>().CreateMap(out _);
        var user = SSpawnAtPosition("MobHuman", new EntityCoordinates(map, Vector2.Zero));
        const string text = "brb i need a jetpack :)";
        chat.TrySendInGameICMessage(user, text, InGameICChatType.Speak, hideChat: false, ignoreActionBlocker: true);
        Assert.That(listener.Message, Is.EqualTo(text));
        Assert.That(chat.TryProcessRadioMessage(user, ";" + text, out var radio, out var channel), Is.True);
        Assert.That(channel, Is.Not.Null);
        Assert.That(radio, Is.EqualTo(text));
        Server.CfgMan.SetCVar(CCVars.ChatSanitizerEnabled, true);
        Assert.That(chat.SanitizeMessageCapital("hello"), Is.EqualTo("Hello"));
    }
}
