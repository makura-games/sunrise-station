#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Pair;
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
using ClientPopups = Content.Client._Sunrise.Popups.SunriseFloatingPopupSystem;

namespace Content.IntegrationTests.Tests._Sunrise.Popups;

public sealed partial class SunriseFloatingPopupTest
{
    private static readonly EntProtoId PowerPopupRule = "ClockworkCult";

    [Test]
    public async Task ClockworkPowerUsesGoldenPlate()
    {
        await using var ctx = await CreateClockworkPowerContext();
        await ctx.Pair.Server.WaitPost(() => ctx.Power.ShowPopup(ctx.Source, 10));
        await ctx.Pair.RunTicksSync(10);

        await ctx.AssertReceived((ctx.Entities.GetNetEntity(ctx.Source), 10));
        await ctx.Pair.Client.WaitAssertion(() =>
        {
            var row = ctx.Pair.Client.System<ClientPopups>()
                .Groups.SelectMany(group => group.Rows)
                .Single(r => r.Entry.Style.Id == "SunriseFloatingPopupClockworkPower");
            Assert.That(row.Text, Is.EqualTo("+10"));
            Assert.That(row.Icon, Is.Not.Null);
        });
    }

    [Test]
    public async Task PassivePowerAggregatesPerSource()
    {
        await using var ctx = await CreateClockworkPowerContext();
        var initialPower = ctx.Rule.ClockworkPower;
        var pulse = ctx.Pair.Server.System<ClockworkPowerPulseSystem>();

        await ctx.Pair.Server.WaitPost(() =>
        {
            pulse.QueuePower(3, ctx.Source);
            pulse.QueuePower(4, ctx.Source);
            pulse.QueuePower(2, ctx.Other);
        });
        await ctx.Pair.RunTicksSync(1);
        await ctx.Pair.Server.WaitAssertion(() => Assert.That(ctx.Rule.ClockworkPower, Is.EqualTo(initialPower + 9)));

        await ctx.Pair.RunSeconds(1);
        await ctx.Pair.Client.WaitAssertion(() => Assert.That(ctx.Received, Is.Empty));

        await ctx.Pair.Server.WaitPost(() => pulse.QueuePower(1, ctx.Source));
        await ctx.Pair.RunSeconds(1.2f);
        await ctx.Pair.RunTicksSync(10);

        await ctx.Pair.Server.WaitAssertion(() => Assert.That(ctx.Rule.ClockworkPower, Is.EqualTo(initialPower + 10)));
        await ctx.AssertReceived(
            (ctx.Entities.GetNetEntity(ctx.Source), 8),
            (ctx.Entities.GetNetEntity(ctx.Other), 2));
    }

    [Test]
    public async Task AltarPowerPopupIsImmediate()
    {
        await using var ctx = await CreateClockworkPowerContext();
        var beforeAltar = ctx.Rule.ClockworkPower;
        var reward = 0;
        var buckled = false;

        await ctx.Pair.Server.WaitPost(() =>
        {
            ctx.Entities.DeleteEntity(ctx.Source);
            ctx.Source = ctx.Entities.SpawnEntity("SunriseAltarCredence", ctx.MapGridCoords);
            ctx.Victim = ctx.Entities.SpawnEntity("MobHuman", ctx.MapGridCoords);
            var minds = ctx.Pair.Server.System<SharedMindSystem>();
            (ctx.Mind, _) = minds.CreateMind(null, "Popup altar test");
            minds.TransferTo(ctx.Mind, ctx.Victim);
            buckled = ctx.Pair.Server.System<SharedBuckleSystem>().TryBuckle(ctx.Victim, ctx.Actor, ctx.Source);
            var altar = ctx.Entities.GetComponent<ClockworkAltarComponent>(ctx.Source);
            altar.RitualVictim = ctx.Victim;
            altar.RitualSeconds = altar.ConvertThresholdSeconds - 1;
            altar.NextSecond = TimeSpan.Zero;
            reward = altar.ConvertPower;
        });
        await ctx.Pair.RunTicksSync(10);

        await ctx.Pair.Server.WaitAssertion(() =>
        {
            Assert.That(buckled, Is.True);
            Assert.That(ctx.Entities.HasComponent<ClockworkCultistComponent>(ctx.Victim), Is.True);
            Assert.That(ctx.Rule.ClockworkPower, Is.EqualTo(beforeAltar + reward));
        });
        await ctx.AssertReceived((ctx.Entities.GetNetEntity(ctx.Source), reward));
    }

    [Test]
    public async Task RefundAndConsumptionProduceNoPowerPlate()
    {
        await using var ctx = await CreateClockworkPowerContext();
        var consumeSuccess = false;
        var powerAfterConsume = 0;
        var powerAfterRefund = 0;

        await ctx.Pair.Server.WaitPost(() =>
        {
            var ruleSystem = ctx.Pair.Server.System<ClockworkCultRuleSystem>();
            ruleSystem.AdjustClockworkPower(20, ctx.Rule);
            var consume = new TryConsumeFactionWorkshopPowerEvent(ctx.Rule.WorkshopFactionId, 5);
            ctx.Entities.EventBus.RaiseEvent(EventSource.Local, ref consume);
            consumeSuccess = consume.Success;
            powerAfterConsume = ctx.Rule.ClockworkPower;

            var refund = new RefundFactionWorkshopPowerEvent(ctx.Rule.WorkshopFactionId, 5);
            ctx.Entities.EventBus.RaiseEvent(EventSource.Local, ref refund);
            powerAfterRefund = ctx.Rule.ClockworkPower;

            ctx.Power.ShowPopup(ctx.Source, 0);
            ctx.Power.ShowPopup(ctx.Source, -5);
            ctx.Power.QueuePopup(ctx.Source, 0, ctx.Rule);
            ctx.Power.QueuePopup(ctx.Source, -5, ctx.Rule);
        });
        await ctx.Pair.RunSeconds(2.2f);
        await ctx.Pair.RunTicksSync(10);

        await ctx.Pair.Server.WaitAssertion(() =>
        {
            Assert.That(consumeSuccess, Is.True);
            Assert.That(powerAfterConsume, Is.EqualTo(15));
            Assert.That(powerAfterRefund, Is.EqualTo(20));
        });
        await ctx.AssertReceived();
    }

    [Test]
    public async Task NearbyNonCultistReceivesNoClockworkPowerPopup()
    {
        await using var ctx = await CreateClockworkPowerContext(convertActor: false);
        await ctx.Pair.Server.WaitPost(() => ctx.Power.ShowPopup(ctx.Source, 10));
        await ctx.Pair.RunTicksSync(10);
        await ctx.AssertReceived();
    }

    [Test]
    public async Task DistantCultistReceivesNoClockworkPowerPopup()
    {
        await using var ctx = await CreateClockworkPowerContext(distantActor: true);
        await ctx.Pair.Server.WaitPost(() => ctx.Power.ShowPopup(ctx.Source, 10));
        await ctx.Pair.RunTicksSync(10);
        await ctx.AssertReceived();
    }

    [Test]
    public async Task DeletedPowerSourcesAreDiscarded()
    {
        await using var ctx = await CreateClockworkPowerContext();
        await ctx.Pair.Server.WaitPost(() =>
        {
            ctx.Power.QueuePopup(ctx.Source, 3, ctx.Rule);
            ctx.Entities.DeleteEntity(ctx.Source);
            ctx.Power.ShowPopup(ctx.Source, 10);
            ctx.Entities.QueueDeleteEntity(ctx.Other);
            ctx.Power.ShowPopup(ctx.Other, 10);
            ctx.Power.QueuePopup(ctx.Other, 5, ctx.Rule);
        });
        await ctx.Pair.RunSeconds(2.2f);
        await ctx.Pair.RunTicksSync(10);
        await ctx.AssertReceived();
    }

    [Test]
    public async Task RuleChangeClearsPendingPowerPopups()
    {
        await using var ctx = await CreateClockworkPowerContext();
        await ctx.Pair.Server.WaitPost(() =>
        {
            ctx.Power.QueuePopup(ctx.Source, 3, ctx.Rule);
            ctx.Ticker.EndGameRule(ctx.Rules[0]);
            var next = ctx.Ticker.AddGameRule(PowerPopupRule);
            ctx.Rules.Add(next);
            ctx.Ticker.StartGameRule(next);
            var nextRule = ctx.Entities.GetComponent<ClockworkCultRuleComponent>(next);
            ctx.Power.QueuePopup(ctx.Other, 5, nextRule);
        });
        await ctx.Pair.RunSeconds(2.2f);
        await ctx.Pair.RunTicksSync(10);
        await ctx.AssertReceived((ctx.Entities.GetNetEntity(ctx.Other), 5));
    }

    [Test]
    public async Task RoundRestartClearsPendingPowerPopups()
    {
        await using var ctx = await CreateClockworkPowerContext();
        await ctx.Pair.Server.WaitPost(() =>
        {
            ctx.Power.QueuePopup(ctx.Source, 3, ctx.Rule);
            ctx.Entities.EventBus.RaiseEvent(EventSource.Local, new RoundRestartCleanupEvent());
        });
        await ctx.Pair.RunSeconds(2.2f);
        await ctx.Pair.RunTicksSync(10);
        await ctx.AssertReceived();
    }

    [Test]
    public async Task OrdinaryTextPopupsStillWorkUnderClockworkRule()
    {
        await using var ctx = await CreateClockworkPowerContext();
        await ctx.Pair.Server.WaitPost(() => ctx.Pair.Server.System<SharedPopupSystem>()
            .PopupEntity(
                "Sunrise popup check",
                ctx.Source,
                Filter.SinglePlayer(ctx.Pair.Player!),
                false,
                PopupType.Small));
        await ctx.Pair.RunTicksSync(10);
        await ctx.AssertReceived(expectTextPopup: true);
    }

    private async Task<ClockworkPowerPopupContext> CreateClockworkPowerContext(
        bool convertActor = true,
        bool distantActor = false)
    {
        var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var entities = server.EntMan;
        var network = (IEntityNetworkManager) pair.Client.EntMan;
        var ticker = server.System<GameTicker>();
        var map = await pair.CreateTestMap();
        var oldPvs = server.CfgMan.GetCVar(CVars.NetPVS);

        var ctx = new ClockworkPowerPopupContext(pair, entities, network, ticker, map, oldPvs);
        await pair.Client.WaitPost(() => network.ReceivedSystemMessage += ctx.OnMessage);

        var converted = true;
        await server.WaitPost(() =>
        {
            // Пул по умолчанию отключает PVS; проверяем реальный фильтр дальности.
            server.CfgMan.SetCVar(CVars.NetPVS, true);
            var ruleUid = ticker.AddGameRule(PowerPopupRule);
            ctx.Rules.Add(ruleUid);
            ticker.StartGameRule(ruleUid);
            ctx.Rule = entities.GetComponent<ClockworkCultRuleComponent>(ruleUid);
            ctx.Actor = entities.SpawnEntity("MobHuman", map.GridCoords);
            if (convertActor)
                converted = server.System<ClockworkCultistSystem>()
                    .TryConvertCultist(ctx.Actor, giveConversionItem: false, rule: ctx.Rule, silent: true);

            server.PlayerMan.SetAttachedEntity(pair.Player!, ctx.Actor);
            ctx.Source = entities.SpawnEntity(null, map.GridCoords);
            ctx.Other = entities.SpawnEntity(null, map.GridCoords.Offset(new Vector2(0.5f, 0)));
            if (distantActor)
                server.System<SharedTransformSystem>().SetCoordinates(ctx.Actor, new EntityCoordinates(map.Grid, 1000, 0));
        });
        await server.WaitAssertion(() => Assert.That(converted, Is.True));
        await pair.RunTicksSync(10);
        await pair.Client.WaitPost(ctx.ClearCaptured);
        return ctx;
    }

    private sealed class ClockworkPowerPopupContext : IAsyncDisposable
    {
        public readonly TestPair Pair;
        public readonly IEntityManager Entities;
        private readonly IEntityNetworkManager _network;
        public readonly GameTicker Ticker;
        private readonly TestMapData _map;
        private readonly bool _oldPvs;
        public EntityCoordinates MapGridCoords => _map.GridCoords;
        public ClockworkPowerPopupSystem Power => Pair.Server.System<ClockworkPowerPopupSystem>();

        public readonly List<EntityUid> Rules = [];
        public readonly List<SunriseFloatingPopupEvent> Received = [];
        private readonly List<PopupEntityEvent> _oldNumbers = [];
        private readonly List<PopupEntityEvent> _textPopups = [];

        public EntityUid Actor;
        public EntityUid Source;
        public EntityUid Other;
        public EntityUid Victim;
        public EntityUid Mind;
        public ClockworkCultRuleComponent Rule = default!;

        public ClockworkPowerPopupContext(
            TestPair pair,
            IEntityManager entities,
            IEntityNetworkManager network,
            GameTicker ticker,
            TestMapData map,
            bool oldPvs)
        {
            Pair = pair;
            Entities = entities;
            _network = network;
            Ticker = ticker;
            _map = map;
            _oldPvs = oldPvs;
        }

        public void OnMessage(object? sender, object message)
        {
            if (message is SunriseFloatingPopupEvent popup &&
                popup.Entries.Any(entry => entry.Style.Id == "SunriseFloatingPopupClockworkPower"))
                Received.Add(popup);

            if (message is not PopupEntityEvent text)
                return;

            if (text.Message.StartsWith('+'))
                _oldNumbers.Add(text);
            if (text.Message == "Sunrise popup check")
                _textPopups.Add(text);
        }

        public void ClearCaptured()
        {
            Received.Clear();
            _oldNumbers.Clear();
            _textPopups.Clear();
        }

        public async Task AssertReceived(params (NetEntity Source, int Amount)[] expected)
        {
            await AssertReceived(expectTextPopup: false, expected);
        }

        public async Task AssertReceived(bool expectTextPopup, params (NetEntity Source, int Amount)[] expected)
        {
            await Pair.Client.WaitAssertion(() =>
            {
                Assert.That(Received, Has.Count.EqualTo(expected.Length));
                foreach (var (uid, amount) in expected)
                {
                    var popup = Received.Single(group => group.Source == uid);
                    Assert.That(popup.Entries,
                        Is.EqualTo(new SunriseFloatingPopupEntry[]
                        {
                            new("SunriseFloatingPopupClockworkPower", amount),
                        }));
                }

                Assert.That(_oldNumbers, Is.Empty, "Золотая плашка не должна дублироваться старым числом");
                Assert.That(_textPopups, Has.Count.EqualTo(expectTextPopup ? 1 : 0));
                var style = Pair.Client.System<SunriseFloatingPopupStyleSystem>()
                    .ResolveStyle("SunriseFloatingPopupClockworkPower");
                Assert.That(style.AccentColor, Is.EqualTo(Color.FromHex("#FFD166")));
            });
        }

        public async ValueTask DisposeAsync()
        {
            try
            {
                await Pair.Client.WaitPost(() => _network.ReceivedSystemMessage -= OnMessage);
                await Pair.Server.WaitPost(() =>
                {
                    Pair.Server.PlayerMan.SetAttachedEntity(Pair.Player!, null);
                    foreach (var uid in new[] { Source, Other, Victim, Actor, Mind })
                    {
                        if (uid != default && !Entities.Deleted(uid))
                            Entities.DeleteEntity(uid);
                    }

                    foreach (var uid in Rules)
                    {
                        Ticker.EndGameRule(uid);
                        if (!Entities.Deleted(uid))
                            Entities.DeleteEntity(uid);
                    }

                    Pair.Server.System<SharedMapSystem>().DeleteMap(_map.MapId);
                    Pair.Server.CfgMan.SetCVar(CVars.NetPVS, _oldPvs);
                });
            }
            finally
            {
                await Pair.CleanReturnAsync();
            }
        }
    }
}
