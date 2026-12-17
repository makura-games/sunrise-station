using System.Linq;
using Content.Client.UserInterface.Systems.Chat;
using Content.Server._Sunrise.ClockworkCult;
using Content.Server.Administration.Managers;
using Content.Server.Chat.Systems;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.Abilities.Mime;
using Content.Shared.Chat;
using Content.Shared.Ghost.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.StatusEffectNew;
using Robust.Client.UserInterface;
using Robust.Server.Player;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.ClockworkCult;

[TestFixture]
public sealed class ClockworkCommunicationTest
{
    private static readonly EntProtoId Mute = "StatusEffectMuted";

    [Test]
    public async Task WhisperGestureAndChannelVisibility()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var client = pair.Client;
        var em = server.EntMan;
        var chat = server.System<ChatSystem>();
        var players = server.ResolveDependency<IPlayerManager>();
        var admins = server.ResolveDependency<IAdminManager>();
        var wasAdmin = false;
        var map = await pair.CreateTestMap();
        EntityUid speaker = default, listener = default;
        ChatUIController ui = default!;
        await client.WaitPost(() => ui = client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>());
        void Send(EntityUid uid) => chat.TrySendInGameICMessage(uid, "+ч Test message",
            InGameICChatType.CollectiveMind, ChatTransmitRange.Normal);
        var start = 0;
        int Count(ChatChannel channel) => ui.History.Skip(start).Count(entry => entry.Msg.Channel == channel);

        await server.WaitPost(() =>
        {
            var session = players.Sessions.First();
            wasAdmin = admins.ActiveAdmins.Contains(session);
            if (wasAdmin)
                admins.DeAdmin(session);
            listener = em.SpawnEntity("MobHuman", map.GridCoords);
            speaker = em.SpawnEntity("MobHuman", map.GridCoords);
            em.EnsureComponent<ClockworkCultistComponent>(speaker);
            players.SetAttachedEntity(players.Sessions.First(), listener);
        });
        try
        {
            await pair.RunTicksSync(5);
            await client.WaitPost(() => start = ui.History.Count);
            await server.WaitPost(() => Send(speaker));
            await pair.RunSeconds(0.5f);
            await client.WaitAssertion(() =>
            {
                Assert.That(Count(ChatChannel.Whisper), Is.EqualTo(1));
                Assert.That(Count(ChatChannel.CollectiveMind), Is.Zero);
            });
            await pair.RunSeconds(0.8f);
            await client.WaitAssertion(() =>
            {
                Assert.That(Count(ChatChannel.Whisper), Is.EqualTo(2));
                Assert.That(Count(ChatChannel.CollectiveMind), Is.Zero);
                start = ui.History.Count;
            });

            await server.WaitPost(() =>
            {
                var ghost = em.SpawnEntity("MobObserver", map.GridCoords);
                em.EnsureComponent<GhostHearingComponent>(ghost);
                players.SetAttachedEntity(players.Sessions.First(), ghost);
                Send(speaker);
            });
            await pair.RunSeconds(1.3f);
            await client.WaitAssertion(() =>
            {
                Assert.That(Count(ChatChannel.Whisper), Is.EqualTo(2));
                Assert.That(Count(ChatChannel.CollectiveMind), Is.Zero);
                start = ui.History.Count;
            });

            await server.WaitPost(() =>
            {
                players.SetAttachedEntity(players.Sessions.First(), listener);
                em.EnsureComponent<ClockworkCultistComponent>(listener);
                em.EnsureComponent<MimePowersComponent>(speaker);
                Send(speaker);
                var muted = em.SpawnEntity("MobHuman", map.GridCoords);
                em.EnsureComponent<ClockworkCultistComponent>(muted);
                server.System<StatusEffectsSystem>().TryAddStatusEffectDuration(muted, Mute, TimeSpan.FromSeconds(4));
                Send(muted);
            });
            await pair.RunSeconds(0.5f);
            await client.WaitAssertion(() =>
            {
                Assert.That(Count(ChatChannel.Emotes), Is.EqualTo(2));
                Assert.That(Count(ChatChannel.CollectiveMind), Is.Zero);
            });
            await pair.RunSeconds(0.8f);
            await client.WaitAssertion(() =>
            {
                Assert.That(Count(ChatChannel.Whisper), Is.Zero);
                Assert.That(Count(ChatChannel.CollectiveMind), Is.EqualTo(2));
                start = ui.History.Count;
            });
            await server.WaitPost(() =>
            {
                var borg = em.SpawnEntity("BorgChassisGeneric", map.GridCoords);
                em.EnsureComponent<ClockworkCultistComponent>(borg);
                Send(borg);
                var dying = em.SpawnEntity("MobHuman", map.GridCoords);
                em.EnsureComponent<ClockworkCultistComponent>(dying);
                em.EnsureComponent<MimePowersComponent>(dying);
                Send(dying);
                server.System<MobStateSystem>().ChangeMobState(dying, MobState.Dead);
                Send(speaker);
                server.System<ClockworkCultistSystem>().TryDeconvertCultist(speaker, silent: true);
            });
            await pair.RunSeconds(0.5f);
            await client.WaitAssertion(() =>
            {
                var message = ui.History.Skip(start).Single(entry => entry.Msg.Channel == ChatChannel.CollectiveMind);
                Assert.That(message.Msg.WrappedMessage, Does.Contain("Автоматон").Or.Contain("Automaton"));
            });
            await pair.RunSeconds(0.8f);
            await client.WaitAssertion(() =>
            {
                Assert.That(Count(ChatChannel.Whisper), Is.Zero);
                Assert.That(Count(ChatChannel.CollectiveMind), Is.EqualTo(1));
            });
        }
        finally
        {
            await server.WaitPost(() =>
            {
                var session = players.Sessions.First();
                players.SetAttachedEntity(session, null);
                if (wasAdmin)
                    admins.ReAdmin(session);
            });
        }
        await pair.CleanReturnAsync();
    }
}
