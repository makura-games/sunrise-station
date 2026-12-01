using System.Collections.Generic;
using Content.Server._Sunrise.ClockworkCult.GameRule;
using Content.Server._Sunrise.ClockworkCult;
using Content.Server._Sunrise.ClockworkCult.Structures;
using Content.Server.GameTicking;
using Content.Server.Station.Systems;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.Disguise;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Station.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.ClockworkCult;

[TestFixture]
public sealed class HeraldsBeaconTest
{
    private static readonly EntProtoId GameRuleProtoId = "ClockworkCult";

    [Test]
    public async Task PowerPulsesEveryTwoSecondsWhileHealingWaitsSixSeconds()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var damageSystem = server.System<DamageableSystem>();
        ClockworkCultRuleComponent rule = default!;
        EntityUid beacon = default, cultist = default, ruleEntity = default;
        var initialPower = 0;

        await server.WaitPost(() =>
        {
            var station = em.SpawnEntity(null, map.GridCoords);
            em.AddComponent<StationDataComponent>(station);
            server.System<StationSystem>().AddGridToStation(station, map.Grid);
            var ticker = server.System<GameTicker>();
            ruleEntity = ticker.AddGameRule(GameRuleProtoId);
            ticker.StartGameRule(ruleEntity);
            rule = em.GetComponent<ClockworkCultRuleComponent>(ruleEntity);
            initialPower = rule.ClockworkPower;
            // Для проверки интервала исключаем физиологию человека и периодический урон от ран.
            cultist = em.SpawnEntity(null, map.GridCoords);
            em.AddComponent<DamageableComponent>(cultist);
            em.AddComponent<InjurableComponent>(cultist);
            em.AddComponent<ClockworkCultistComponent>(cultist);
            damageSystem.TryChangeDamage(cultist, new DamageSpecifier { DamageDict = { ["Slash"] = 50 } },
                ignoreResistances: true, ignoreVariance: true);
            beacon = em.SpawnEntity("SunriseHeraldsBeacon", map.GridCoords);
            server.System<HeraldsBeaconSystem>().Update(0);
            server.System<ClockworkPowerPulseSystem>().Update(0);
        });

        await server.WaitAssertion(() => AssertPulse(5, 40));
        await pair.RunSeconds(2.2f);
        await server.WaitAssertion(() => AssertPulse(10, 40));
        await pair.RunSeconds(4.1f);
        await server.WaitAssertion(() => AssertPulse(20, 30));

        await server.WaitPost(() =>
        {
            em.DeleteEntity(beacon);
            em.DeleteEntity(cultist);
            em.DeleteEntity(ruleEntity);
        });
        await pair.CleanReturnAsync();

        void AssertPulse(int power, int slash)
        {
            Assert.That(rule.ClockworkPower - initialPower, Is.EqualTo(power));
            var damage = damageSystem.GetPositiveDamage((cultist, em.GetComponent<DamageableComponent>(cultist)));
            var component = em.GetComponent<HeraldsBeaconComponent>(beacon);
            Assert.That(damage.DamageDict.GetValueOrDefault("Slash").Float(), Is.EqualTo(slash),
                $"next heal={component.NextHealPulse}; cultist={em.HasComponent<ClockworkCultistComponent>(cultist)}; " +
                $"cultist coordinates={em.GetComponent<TransformComponent>(cultist).Coordinates}");
        }
    }
    [Test]
    public async Task HealingUsesGroupBudgetsAndRestoresOnlyMissingBlood()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var beaconSystem = server.System<HeraldsBeaconSystem>();
        var damageSystem = server.System<DamageableSystem>();
        var solutions = server.System<SharedSolutionContainerSystem>();
        EntityUid beacon = default, wounded = default, healthy = default, fullBlood = default, ruleEntity = default;

        await server.WaitPost(() =>
        {
            var station = em.SpawnEntity(null, map.GridCoords);
            em.AddComponent<StationDataComponent>(station);
            server.System<StationSystem>().AddGridToStation(station, map.Grid);
            var ticker = server.System<GameTicker>();
            ruleEntity = ticker.AddGameRule(GameRuleProtoId);
            ticker.StartGameRule(ruleEntity);
            beacon = em.SpawnEntity("SunriseHeraldsBeacon", map.GridCoords);

            wounded = SpawnCultist();
            healthy = SpawnCultist();
            fullBlood = SpawnCultist();
            foreach (var uid in new[] { wounded, fullBlood })
            {
                damageSystem.TryChangeDamage(uid,
                    new DamageSpecifier { DamageDict = { ["Slash"] = 6, ["Piercing"] = 9, ["Cold"] = 6, ["Shock"] = 9 } },
                    ignoreResistances: true, ignoreVariance: true);
            }
            foreach (var uid in new[] { wounded, healthy })
            {
                server.System<BloodstreamSystem>().TryModifyBloodLevel(uid, -20);
            }

            beaconSystem.Update(0);

            EntityUid SpawnCultist()
            {
                var uid = em.SpawnEntity("MobHuman", map.GridCoords);
                em.EnsureComponent<ClockworkCultistComponent>(uid);
                return uid;
            }
        });

        await server.WaitAssertion(() =>
        {
            var damage = damageSystem.GetPositiveDamage((wounded, em.GetComponent<DamageableComponent>(wounded)));
            using (Assert.EnterMultipleScope())
            {
                Assert.That(damage.DamageDict.GetValueOrDefault("Slash").Float(), Is.Zero);
                Assert.That(damage.DamageDict["Piercing"].Float(), Is.EqualTo(5));
                Assert.That(damage.DamageDict.GetValueOrDefault("Cold").Float(), Is.Zero);
                Assert.That(damage.DamageDict["Shock"].Float(), Is.EqualTo(5));
                Assert.That(BloodVolume(wounded), Is.EqualTo(581));
                Assert.That(BloodVolume(healthy), Is.EqualTo(580));
                Assert.That(BloodVolume(fullBlood), Is.EqualTo(600));
            }

            float BloodVolume(EntityUid uid)
            {
                var blood = em.GetComponent<BloodstreamComponent>(uid);
                solutions.TryGetSolution(uid, blood.BloodSolutionName, out _, out var solution);
                return solution!.GetTotalPrototypeQuantity("Blood").Float();
            }
        });

        await server.WaitPost(() =>
        {
            em.DeleteEntity(beacon);
            em.DeleteEntity(wounded);
            em.DeleteEntity(healthy);
            em.DeleteEntity(fullBlood);
            em.DeleteEntity(ruleEntity);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task VisualStateTracksAreaOccupancyAndDisguise()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var system = server.System<HeraldsBeaconSystem>();
        var appearance = server.System<SharedAppearanceSystem>();
        var disguise = server.System<DisguiseSystem>();
        EntityUid first = default, duplicate = default, space = default, ruleEntity = default;

        await server.WaitPost(() =>
        {
            var station = em.SpawnEntity(null, map.GridCoords);
            em.AddComponent<StationDataComponent>(station);
            server.System<StationSystem>().AddGridToStation(station, map.Grid);
            var ticker = server.System<GameTicker>();
            ruleEntity = ticker.AddGameRule(GameRuleProtoId);
            ticker.StartGameRule(ruleEntity);
            first = em.SpawnEntity("SunriseHeraldsBeacon", map.GridCoords);
            duplicate = em.SpawnEntity("SunriseHeraldsBeacon", map.GridCoords);
            space = em.SpawnEntity("SunriseHeraldsBeacon", new EntityCoordinates(map.Grid, 30, 0));
            system.Update(0);
        });

        await server.WaitAssertion(() =>
        {
            AssertState(first, HeraldsBeaconVisualState.On);
            AssertState(duplicate, HeraldsBeaconVisualState.Off);
            AssertState(space, HeraldsBeaconVisualState.Off);
        });

        await server.WaitPost(() =>
        {
            var component = em.EnsureComponent<DisguisableComponent>(first);
            component.DisguisePrototypes.Add("TableBrass");
            disguise.TryDisguise((first, component), "TableBrass");
            system.Update(0);
        });

        await server.WaitAssertion(() =>
        {
            AssertState(first, HeraldsBeaconVisualState.Off);
            AssertState(duplicate, HeraldsBeaconVisualState.On);
        });

        await server.WaitPost(() =>
        {
            em.DeleteEntity(first);
            em.DeleteEntity(duplicate);
            em.DeleteEntity(space);
            em.DeleteEntity(ruleEntity);
        });
        await pair.CleanReturnAsync();

        void AssertState(EntityUid uid, HeraldsBeaconVisualState expected)
        {
            appearance.TryGetData<HeraldsBeaconVisualState>(uid, HeraldsBeaconVisuals.State, out var state);
            Assert.That(state, Is.EqualTo(expected));
        }
    }
}
