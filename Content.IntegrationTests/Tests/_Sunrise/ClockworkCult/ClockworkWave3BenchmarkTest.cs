using System;
using System.Collections.Generic;
using Stopwatch = System.Diagnostics.Stopwatch;
using System.Numerics;
using Content.Server._Sunrise.ClockworkCult;
using Content.Server._Sunrise.ClockworkCult.GameRule;
using Content.Server._Sunrise.ClockworkCult.Heart;
using Content.Server._Sunrise.WorldConversion;
using Content.Server.GameTicking;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Maps;
using Robust.Shared;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._Sunrise.ClockworkCult;

[TestFixture]
public sealed class ClockworkWave3BenchmarkTest
{
    /// <summary>
    /// Измеряет полные тики пары при обычном бюджете конверсии: 4096 тайлов, открытое подтверждение,
    /// восемь мастерских и восемь заполненных фабрикаторов. Время включает тестовую синхронизацию.
    /// </summary>
    [Test]
    public async Task LoadedCultAt25HzReportsTickTimes()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var cfg = server.ResolveDependency<IConfigurationManager>();
        var originalTickrate = cfg.GetCVar(CVars.NetTickrate);
        var map = await pair.CreateTestMap();
        var heart = server.System<HeartOfRatvarSystem>();
        var conversion = server.System<WorldConversionSystem>();
        var fabricators = new List<EntityUid>();
        EntityUid ruleUid = default;
        EntityUid altar = default;
        try
        {
            await server.WaitPost(() => cfg.SetCVar(CVars.NetTickrate, 25));
            await pair.RunTicksSync(25);
            var baseline = Stopwatch.StartNew();
            for (var i = 0; i < 100; i++)
                await pair.RunTicksSync(1);
            baseline.Stop();

            await server.WaitPost(() =>
            {
                Assert.That(server.ResolveDependency<IGameTiming>().TickRate, Is.EqualTo(25));
                var maps = server.System<SharedMapSystem>();
                var tiles = server.ResolveDependency<ITileDefinitionManager>();
                var plating = (ContentTileDefinition) tiles["Plating"];
                for (var x = -32; x < 32; x++)
                for (var y = -32; y < 32; y++)
                    maps.SetTile(map.Grid, new Vector2i(x, y), new Tile(plating.TileId));

                var ticker = server.System<GameTicker>();
                ruleUid = ticker.AddGameRule(new EntProtoId("ClockworkCult"));
                ticker.StartGameRule(ruleUid);
                var rule = em.GetComponent<ClockworkCultRuleComponent>(ruleUid);
                rule.Stage = ClockworkCultStage.NeedHeart;
                rule.RitualZones.Clear();
                var center = new EntityCoordinates(map.Grid, 0.5f, 0.5f);
                var user = em.SpawnEntity("MobHuman", center);
                Assert.That(server.System<ClockworkCultistSystem>().TryConvertCultist(user, giveConversionItem: false, rule: rule), Is.True);
                Assert.That(server.PlayerMan.SetAttachedEntity(pair.Player!, user), Is.True);
                altar = em.SpawnEntity("SunriseAltarCredence", center);
                var shard = em.SpawnEntity("SunriseStrangeShard", center);
                Assert.That(server.System<SharedHandsSystem>().TryPickupAnyHand(user, shard), Is.True);

                for (var i = 0; i < 8; i++)
                {
                    var workshop = em.SpawnEntity("SunriseRatvarWorkshop", new EntityCoordinates(map.Grid, -20 + 4 * i, 20));
                    Assert.That(em.GetComponent<TransformComponent>(workshop).Anchored, Is.True);
                    var coords = new EntityCoordinates(map.Grid, -20 + 4 * i, 16);
                    var fabricator = em.SpawnEntity("SunriseCogscarabFabricator", coords);
                    fabricators.Add(fabricator);
                    var comp = em.GetComponent<CogscarabFabricatorComponent>(fabricator);
                    comp.NextProduction = server.ResolveDependency<IGameTiming>().CurTime;
                    for (var slot = 0; slot < comp.MaxActiveDrones; slot++)
                    {
                        var shell = em.SpawnEntity("SunriseCogscarabShell", coords);
                        em.GetComponent<CogscarabShellComponent>(shell).Fabricator = fabricator;
                        comp.ProducedEntities.Add(shell);
                    }
                    Assert.That(em.GetComponent<TransformComponent>(fabricator).Anchored, Is.True);
                }

                Assert.That(heart.TryRequestSummonHeartOnAltar((altar, em.GetComponent<ClockworkAltarComponent>(altar)), shard, user), Is.True);
                conversion.StartStationConversionWave(map.MapId, Vector2.Zero, "ClockworkWorldConversion", 3f);
                Assert.That(conversion.HasPendingConversions, Is.True);
            });

            var samples = new double[100];
            var total = Stopwatch.StartNew();
            for (var i = 0; i < samples.Length; i++)
            {
                var tick = Stopwatch.StartNew();
                await pair.RunTicksSync(1);
                samples[i] = tick.Elapsed.TotalMilliseconds;
            }
            total.Stop();
            Array.Sort(samples);
            TestContext.Out.WriteLine($"Clockwork 25 Hz: baseline 100 ticks={baseline.Elapsed.TotalMilliseconds:F2} ms; loaded 100 ticks={total.Elapsed.TotalMilliseconds:F2} ms, mean={total.Elapsed.TotalMilliseconds / samples.Length:F3} ms, median={samples[50]:F3} ms, p95={samples[94]:F3} ms, max={samples[99]:F3} ms. Includes server/client synchronization; no timing threshold.");
            await server.WaitAssertion(() =>
            {
                Assert.That(heart.HasOpenConfirmDialog(altar), Is.True);
                foreach (var uid in fabricators)
                {
                    var comp = em.GetComponent<CogscarabFabricatorComponent>(uid);
                    Assert.That(comp.ProducedEntities.Count, Is.EqualTo(comp.MaxActiveDrones));
                }
                TestContext.Out.WriteLine($"Conversion still pending after sample: {conversion.HasPendingConversions}");
            });
        }
        finally
        {
            await server.WaitPost(() =>
            {
                heart.ForceCloseAltarConfirmDialog(altar);
                conversion.ClearPendingConversions();
                if (em.EntityExists(ruleUid))
                    server.System<GameTicker>().EndGameRule(ruleUid);
                cfg.SetCVar(CVars.NetTickrate, originalTickrate);
            });
        }
        await pair.CleanReturnAsync();
    }
}
