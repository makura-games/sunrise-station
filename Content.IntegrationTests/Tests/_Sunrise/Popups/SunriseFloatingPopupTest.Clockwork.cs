#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server._Sunrise.ClockworkCult;
using Content.Server._Sunrise.ClockworkCult.GameRule;
using Content.Server.GameTicking;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.FactionWorkshop;
using Content.Shared._Sunrise.Popups;
using Content.Shared.Buckle;
using Content.Shared.GameTicking;
using Content.Shared.Mind;
using Content.Shared.Popups;
using Robust.Shared;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.Popups;

public sealed partial class SunriseFloatingPopupTest
{
    private static readonly EntProtoId PowerPopupRule = "ClockworkCult";

    [TestCase("ClockworkPowerUsesGoldenPlate")]
    [TestCase("PassivePowerAggregatesPerSource")]
    [TestCase("AltarPowerIsImmediate")]
    [TestCase("RefundAndConsumptionProduceNoPlate")]
    [TestCase("NearbyNonCultistReceivesNothing")]
    [TestCase("DistantCultistReceivesNothing")]
    [TestCase("DeletedSourcesAreDiscarded")]
    [TestCase("RuleChangeClearsPendingPower")]
    [TestCase("RoundRestartClearsPendingPower")]
    [TestCase("OrdinaryTextPopupsStillWork")]
    public async Task ClockworkPowerProducer(string scenario)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var network = (IEntityNetworkManager)pair.Client.EntMan;
        var received = new List<SunriseFloatingPopupEvent>();
        var oldNumbers = new List<PopupEntityEvent>();
        var textPopups = new List<PopupEntityEvent>();

        void OnMessage(object? sender, object message)
        {
            if (message is SunriseFloatingPopupEvent popup &&
                popup.Entries.Any(entry => entry.Style.Id == "SunriseFloatingPopupClockworkPower"))
                received.Add(popup);
            if (message is not PopupEntityEvent text)
                return;
            if (text.Message.StartsWith('+'))
                oldNumbers.Add(text);
            if (text.Message == "Sunrise popup check")
                textPopups.Add(text);
        }

        var oldPvs = server.CfgMan.GetCVar(CVars.NetPVS);
        var map = await pair.CreateTestMap();
        var ticker = server.System<GameTicker>();
        var rules = new List<EntityUid>();
        EntityUid actor = default, source = default, other = default, victim = default, mind = default;
        ClockworkCultRuleComponent rule = default!;
        var expected = new List<(NetEntity Source, int Amount)>();
        await pair.Client.WaitPost(() => network.ReceivedSystemMessage += OnMessage);
        try
        {
            await server.WaitAssertion(() =>
            {
                // Пул по умолчанию отключает PVS; проверяем реальный фильтр дальности.
                server.CfgMan.SetCVar(CVars.NetPVS, true);
                var ruleUid = ticker.AddGameRule(PowerPopupRule);
                rules.Add(ruleUid);
                ticker.StartGameRule(ruleUid);
                rule = entities.GetComponent<ClockworkCultRuleComponent>(ruleUid);
                actor = entities.SpawnEntity("MobHuman", map.GridCoords);
                if (scenario != "NearbyNonCultistReceivesNothing")
                    Assert.That(server.System<ClockworkCultistSystem>()
                            .TryConvertCultist(actor, giveConversionItem: false, rule: rule, silent: true),
                        Is.True);
                server.PlayerMan.SetAttachedEntity(pair.Player!, actor);
                source = entities.SpawnEntity(null, map.GridCoords);
                other = entities.SpawnEntity(null, map.GridCoords.Offset(new Vector2(0.5f, 0)));
                if (scenario == "DistantCultistReceivesNothing")
                    server.System<SharedTransformSystem>()
                        .SetCoordinates(actor,
                            new EntityCoordinates(map.Grid, 1000, 0));
            });
            await pair.RunTicksSync(10);
            await pair.Client.WaitPost(() =>
            {
                received.Clear();
                oldNumbers.Clear();
                textPopups.Clear();
            });

            var power = server.System<ClockworkPowerPopupSystem>();
            switch (scenario)
            {
                case "ClockworkPowerUsesGoldenPlate":
                    await server.WaitPost(() => power.ShowPopup(source, 10));
                    expected.Add((entities.GetNetEntity(source), 10));
                    break;
                case "PassivePowerAggregatesPerSource":
                    var initialPower = rule.ClockworkPower;
                    var pulse = server.System<ClockworkPowerPulseSystem>();
                    await server.WaitPost(() =>
                    {
                        pulse.QueuePower(3, source);
                        pulse.QueuePower(4, source);
                        pulse.QueuePower(2, other);
                    });
                    await pair.RunTicksSync(1);
                    await server.WaitAssertion(() => Assert.That(rule.ClockworkPower, Is.EqualTo(initialPower + 9)));
                    await pair.RunSeconds(1);
                    await pair.Client.WaitAssertion(() => Assert.That(received, Is.Empty));
                    await server.WaitPost(() => pulse.QueuePower(1, source));
                    await pair.RunSeconds(1.2f);
                    await server.WaitAssertion(() => Assert.That(rule.ClockworkPower, Is.EqualTo(initialPower + 10)));
                    expected.Add((entities.GetNetEntity(source), 8));
                    expected.Add((entities.GetNetEntity(other), 2));
                    break;
                case "AltarPowerIsImmediate":
                    var beforeAltar = rule.ClockworkPower;
                    var reward = 0;
                    await server.WaitAssertion(() =>
                    {
                        entities.DeleteEntity(source);
                        source = entities.SpawnEntity("SunriseAltarCredence", map.GridCoords);
                        victim = entities.SpawnEntity("MobHuman", map.GridCoords);
                        var minds = server.System<SharedMindSystem>();
                        (mind, _) = minds.CreateMind(null, "Popup altar test");
                        minds.TransferTo(mind, victim);
                        Assert.That(server.System<SharedBuckleSystem>().TryBuckle(victim, actor, source), Is.True);
                        var altar = entities.GetComponent<ClockworkAltarComponent>(source);
                        altar.RitualVictim = victim;
                        altar.RitualSeconds = altar.ConvertThresholdSeconds - 1;
                        altar.NextSecond = TimeSpan.Zero;
                        reward = altar.ConvertPower;
                    });
                    await pair.RunTicksSync(1);
                    await server.WaitAssertion(() =>
                    {
                        Assert.That(entities.HasComponent<ClockworkCultistComponent>(victim), Is.True);
                        Assert.That(rule.ClockworkPower, Is.EqualTo(beforeAltar + reward));
                    });
                    expected.Add((entities.GetNetEntity(source), reward));
                    break;
                case "RefundAndConsumptionProduceNoPlate":
                    await server.WaitAssertion(() =>
                    {
                        var ruleSystem = server.System<ClockworkCultRuleSystem>();
                        ruleSystem.AdjustClockworkPower(20, rule);
                        var consume = new TryConsumeFactionWorkshopPowerEvent(rule.WorkshopFactionId, 5);
                        entities.EventBus.RaiseEvent(EventSource.Local, ref consume);
                        Assert.That(consume.Success, Is.True);
                        Assert.That(rule.ClockworkPower, Is.EqualTo(15));
                        var refund = new RefundFactionWorkshopPowerEvent(rule.WorkshopFactionId, 5);
                        entities.EventBus.RaiseEvent(EventSource.Local, ref refund);
                        Assert.That(rule.ClockworkPower, Is.EqualTo(20));
                        power.ShowPopup(source, 0);
                        power.ShowPopup(source, -5);
                        power.QueuePopup(source, 0, rule);
                        power.QueuePopup(source, -5, rule);
                    });
                    await pair.RunSeconds(2.2f);
                    break;
                case "NearbyNonCultistReceivesNothing":
                case "DistantCultistReceivesNothing":
                    await server.WaitPost(() => power.ShowPopup(source, 10));
                    break;
                case "DeletedSourcesAreDiscarded":
                    await server.WaitPost(() =>
                    {
                        power.QueuePopup(source, 3, rule);
                        entities.DeleteEntity(source);
                        power.ShowPopup(source, 10);
                        entities.QueueDeleteEntity(other);
                        power.ShowPopup(other, 10);
                        power.QueuePopup(other, 5, rule);
                    });
                    await pair.RunSeconds(2.2f);
                    break;
                case "RuleChangeClearsPendingPower":
                    await server.WaitPost(() =>
                    {
                        power.QueuePopup(source, 3, rule);
                        ticker.EndGameRule(rules[0]);
                        var next = ticker.AddGameRule(PowerPopupRule);
                        rules.Add(next);
                        ticker.StartGameRule(next);
                        var nextRule = entities.GetComponent<ClockworkCultRuleComponent>(next);
                        power.QueuePopup(other, 5, nextRule);
                    });
                    await pair.RunSeconds(2.2f);
                    expected.Add((entities.GetNetEntity(other), 5));
                    break;
                case "RoundRestartClearsPendingPower":
                    await server.WaitPost(() =>
                    {
                        power.QueuePopup(source, 3, rule);
                        entities.EventBus.RaiseEvent(EventSource.Local, new RoundRestartCleanupEvent());
                    });
                    await pair.RunSeconds(2.2f);
                    break;
                case "OrdinaryTextPopupsStillWork":
                    await server.WaitPost(() => server.System<SharedPopupSystem>()
                        .PopupEntity(
                            "Sunrise popup check",
                            source,
                            Filter.SinglePlayer(pair.Player!),
                            false,
                            PopupType.Small));
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(scenario));
            }

            await pair.RunTicksSync(10);
            await pair.Client.WaitAssertion(() =>
            {
                Assert.That(received, Has.Count.EqualTo(expected.Count), scenario);
                foreach (var (uid, amount) in expected)
                {
                    var popup = received.Single(group => group.Source == uid);
                    Assert.That(popup.Entries,
                        Is.EqualTo(new SunriseFloatingPopupEntry[]
                        {
                            new("SunriseFloatingPopupClockworkPower", amount),
                        }));
                }

                Assert.That(oldNumbers, Is.Empty, "Золотая плашка не должна дублироваться старым числом");
                Assert.That(textPopups, Has.Count.EqualTo(scenario == "OrdinaryTextPopupsStillWork" ? 1 : 0));
                var style = pair.Client.System<SunriseFloatingPopupStyleSystem>()
                    .ResolveStyle("SunriseFloatingPopupClockworkPower");
                Assert.That(style.AccentColor, Is.EqualTo(Color.FromHex("#FFD166")));
                Assert.That(style.Glyph, Is.EqualTo(SunriseFloatingPopupGlyph.Gear));
                if (scenario == "ClockworkPowerUsesGoldenPlate")
                {
                    var row = pair.Client.System<Content.Client._Sunrise.Popups.SunriseFloatingPopupSystem>()
                        .Groups.SelectMany(group => group.Rows)
                        .Single(row => row.Entry.Style.Id == "SunriseFloatingPopupClockworkPower");
                    Assert.That(row.Text, Is.EqualTo("+10"));
                    Assert.That(row.Label, Is.Null);
                }
            });
        }
        finally
        {
            await pair.Client.WaitPost(() => network.ReceivedSystemMessage -= OnMessage);
            await server.WaitPost(() =>
            {
                server.PlayerMan.SetAttachedEntity(pair.Player!, null);
                foreach (var uid in new[] { source, other, victim, actor, mind })
                {
                    if (uid != default && !entities.Deleted(uid))
                        entities.DeleteEntity(uid);
                }

                foreach (var uid in rules)
                {
                    ticker.EndGameRule(uid);
                    entities.DeleteEntity(uid);
                }

                server.CfgMan.SetCVar(CVars.NetPVS, oldPvs);
            });
        }

        await pair.CleanReturnAsync();
    }
}
