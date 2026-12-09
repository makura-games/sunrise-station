#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client._Sunrise.Guidebook;
using Content.Shared.Mind;
using Content.Client.Gameplay;
using Content.Client.Guidebook;
using Robust.Client.Player;
using Robust.Client.State;
using Content.Server._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.Disguise;
using Content.Shared.Guidebook;
using Content.Shared.Verbs;
using Robust.Shared.Localization;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.ClockworkCult;

[TestFixture]
public sealed class ClockworkGuidebookTest
{
    [TestCase("SunriseClockworkSlab")]
    [TestCase("SunriseAltarCredence")]
    public async Task DisguisedObjectsDoNotRevealCultGuideToCrew(string prototype)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        EntityUid user = default, target = default;
        await server.WaitPost(() =>
        {
            user = server.EntMan.SpawnEntity("MobHuman", map.GridCoords);
            target = server.EntMan.SpawnEntity(prototype, map.GridCoords);
            server.PlayerMan.SetAttachedEntity(pair.Player!, user);
        });
        await Check(true);

        await server.WaitPost(() =>
        {
            var disguise = server.EntMan.GetComponent<DisguisableComponent>(target);
            server.System<DisguiseSystem>().TryDisguise(target, disguise.DisguisePrototypes[0]);
        });
        await Check(false);

        await server.WaitPost(() =>
            server.System<ClockworkCultistSystem>().TryConvertCultist(user, giveConversionItem: false));
        await Check(true);

        await server.WaitPost(() =>
        {
            server.System<ClockworkCultistSystem>().TryDeconvertCultist(user, silent: true);
            server.System<DisguiseSystem>().TryRevealDisguise(target);
        });
        await Check(true);
        await pair.CleanReturnAsync();
        return;

        async Task Check(bool expected)
        {
            await pair.RunTicksSync(5);
            await pair.SyncTicks(targetDelta: 1);
            await client.WaitAssertion(() =>
            {
                var clientUser = client.EntMan.GetEntity(server.EntMan.GetNetEntity(user));
                var clientTarget = client.EntMan.GetEntity(server.EntMan.GetNetEntity(target));
                var ev = new GetVerbsEvent<ExamineVerb>(clientUser, clientTarget, null, null, true, true, true, []);
                client.EntMan.EventBus.RaiseLocalEvent(clientTarget, ev);
                var help = Loc.GetString("guide-help-verb");
                Assert.That(ev.Verbs.Any(v => v.Text == help), Is.EqualTo(expected));
            });
        }
    }

    [TestCase("MobHuman")]
    [TestCase("SunriseMobCogscarab")]
    [TestCase("SunriseMobClockworkMarauder")]
    [TestCase("SunriseMobClockworkGolem")]
    [TestCase("SunriseSoulVessel")]
    public async Task OpensForConversionAndOccupiedBodyOnce(string bodyPrototype)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        var cultists = server.System<ClockworkCultistSystem>();
        var minds = server.System<SharedMindSystem>();
        EntityUid human = default, mind = default;
        var opened = new List<ProtoId<GuideEntryPrototype>?>();

        void OnOpen(List<ProtoId<GuideEntryPrototype>> guides,
            List<ProtoId<GuideEntryPrototype>>? roots,
            ProtoId<GuideEntryPrototype>? root,
            bool children,
            ProtoId<GuideEntryPrototype>? selected)
        {
            opened.Add(selected);
        }

        await client.WaitPost(() =>
        {
            // DummyTicker не отправляет штатный переход из меню в игровое состояние.
            client.ResolveDependency<IStateManager>()
                .RequestStateChange<GameplayState>();
            client.System<GuidebookSystem>().OnGuidebookOpen += OnOpen;
        });
        try
        {
            await server.WaitPost(() =>
            {
                human = server.EntMan.SpawnEntity("MobHuman", map.GridCoords);
                mind = minds.GetOrCreateMind(pair.Player!.UserId).Owner;
                minds.TransferTo(mind, human);
                // Наличие праведника рядом не открывает справку обычному игроку.
                var other = server.EntMan.SpawnEntity("MobHuman", map.GridCoords);
                cultists.TryConvertCultist(other, giveConversionItem: false);
            });
            await Check(0);

            await server.WaitPost(() => cultists.TryConvertCultist(human, giveConversionItem: false));
            await Check(1);
            await Check(1);

            await server.WaitPost(() => cultists.TryDeconvertCultist(human, silent: true));
            await Check(1);
            await server.WaitPost(() => cultists.TryConvertCultist(human, giveConversionItem: false));
            await Check(2);

            await server.WaitPost(() =>
            {
                // Роль уже есть до вселения, как у стартового праведника и конструктов.
                var body = server.EntMan.SpawnEntity(bodyPrototype, map.GridCoords);
                cultists.TryConvertCultist(body, giveConversionItem: false);
                minds.TransferTo(mind, body);
            });
            await Check(3);
            await Check(3);
        }
        finally
        {
            await client.WaitPost(() => client.System<GuidebookSystem>().OnGuidebookOpen -= OnOpen);
        }

        await pair.CleanReturnAsync();
        return;

        async Task Check(int expected)
        {
            // Сначала доставляем компонент и смену управляемого тела на клиент.
            await pair.RunTicksSync(5);
            await pair.SyncTicks(targetDelta: 1);
            // Интеграционный цикл исполняет тики без кадров отрисовки.
            await client.WaitPost(() => client.System<AntagGuidebookSystem>().FrameUpdate(0f));
            await client.WaitAssertion(() =>
            {
                Assert.That(client.ResolveDependency<IStateManager>().CurrentState,
                    Is.TypeOf<GameplayState>());
                Assert.That(client.ResolveDependency<IPlayerManager>().LocalEntity, Is.Not.Null);
            });
            await client.WaitAssertion(() =>
            {
                Assert.That(opened, Has.Count.EqualTo(expected));
                Assert.That(opened, Is.All.EqualTo(new ProtoId<GuideEntryPrototype>("SunriseClockworkCult")));
            });
        }
    }
}
