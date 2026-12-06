using System.Collections.Generic;
using System.Linq;
using Content.Shared._Sunrise.AreaEffects;
using Content.Shared.EntityEffects;
using Content.Shared.EntityEffects.Effects.EntitySpawning;
using Content.Shared.Tag;
using Content.Server._Sunrise.ClockworkCult.GameRule;
using Content.Server._Sunrise.AreaEffects;
using Content.Shared._Sunrise.EntityEffects.Effects;
using Content.Shared._Sunrise.EntityEffects.Effects.Damage;
using Content.Shared.EntityEffects.Effects.Damage;
using Content.Shared.Whitelist;
using Content.Server._Sunrise.ClockworkCult;
using Content.Server._Sunrise.ClockworkCult.Structures;
using Content.Server.GameTicking;
using Content.Server.Station.Systems;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.Disguise;
using Content.Shared._Sunrise.RadialConstruction;
using Content.Shared.Maps;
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
using Robust.Shared.Localization;

namespace Content.IntegrationTests.Tests._Sunrise.ClockworkCult;

[TestFixture]
public sealed class HeraldsBeaconTest
{
    private static readonly EntProtoId GameRuleProtoId = "ClockworkCult";
    private static readonly ProtoId<TagPrototype> AreaMarkerTag = "Cigarette";
    private static readonly ProtoId<RadialStructureRecipePrototype> BeaconRecipe = "ClockworkRecipeHeraldsBeacon";

    [TestCase(19f, 0f, false)]
    [TestCase(20f, 0f, true)]
    [TestCase(21f, 0f, true)]
    [TestCase(14f, 14f, false)]
    [TestCase(15f, 15f, true)]
    public async Task BeaconSpacingIgnoresNavigationAreas(float x, float y, bool allowed)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid user = default, first = default;
        var target = map.GridCoords.Offset(new System.Numerics.Vector2(x, y));
        await server.WaitPost(() =>
        {
            var station = em.SpawnEntity(null, map.GridCoords);
            em.AddComponent<StationDataComponent>(station);
            server.System<StationSystem>().AddGridToStation(station, map.Grid);
            ClockworkTestSetup.EnsureFloor(server.System<SharedMapSystem>(),
                server.ResolveDependency<ITileDefinitionManager>(),
                map.Grid,
                map.GridCoords,
                25);
            var marker = em.SpawnEntity(null, map.GridCoords);
            em.AddComponent<Content.Shared.Warps.WarpPointComponent>(marker).Location = "clockwork-location-unknown";
            user = em.SpawnEntity("MobHuman", map.GridCoords);
            first = em.SpawnEntity("SunriseHeraldsBeacon", map.GridCoords);
            target = em.GetComponent<TransformComponent>(first).Coordinates.Offset(new System.Numerics.Vector2(x, y));
        });
        await server.WaitAssertion(() =>
        {
            var policy = server.System<ClockworkConstructionPolicySystem>();
            Assert.That(policy.CanPlaceBeacon(target, user, out _, quiet: true), Is.EqualTo(allowed));
        });
        if (allowed)
        {
            EntityUid second = default;
            await server.WaitPost(() => second = em.SpawnEntity("SunriseHeraldsBeacon", target));
            await server.WaitAssertion(() =>
            {
                var policy = server.System<ClockworkConstructionPolicySystem>();
                Assert.That(policy.IsActiveBeacon(first), Is.True);
                Assert.That(policy.IsActiveBeacon(second), Is.True);
            });
        }

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task MovedGhostCannotBuildNearBeacon()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var station = em.SpawnEntity(null, map.GridCoords);
            em.AddComponent<StationDataComponent>(station);
            server.System<StationSystem>().AddGridToStation(station, map.Grid);
            ClockworkTestSetup.EnsureFloor(server.System<SharedMapSystem>(),
                server.ResolveDependency<ITileDefinitionManager>(),
                map.Grid,
                map.GridCoords,
                25);
            var user = em.SpawnEntity("MobHuman", map.GridCoords);
            var occupied = new EntityCoordinates(map.Grid, 21, 0);
            var beacon = em.SpawnEntity("SunriseHeraldsBeacon", occupied);
            var radial = server.System<RadialConstructionSystem>();
            Assert.That(
                radial.TryReserveConstruction(user, "SunriseHeraldsBeacon", map.GridCoords, out var reservation),
                Is.True);
            using (reservation)
            {
                Assert.That(radial.CanCompleteReservation(reservation, occupied), Is.False);
                var ev = new RadialConstructionAttemptEvent(user,
                    "SunriseHeraldsBeacon",
                    occupied,
                    Recipe: server.ProtoMan.Index(BeaconRecipe));
                em.EventBus.RaiseEvent(EventSource.Local, ref ev);
                Assert.That(ev.Cancelled, Is.True);
                Assert.That(ev.Failure, Is.EqualTo((LocId?)"clockwork-beacon-too-close"));
                Assert.That(radial.CanCompleteReservation(reservation, map.GridCoords), Is.True);
                server.System<SharedTransformSystem>().Unanchor(beacon);
                Assert.That(radial.CanCompleteReservation(reservation, occupied), Is.True);
            }
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task TwoBuildersCannotReserveNearbyBeacons()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        await server.WaitAssertion(() =>
        {
            var station = em.SpawnEntity(null, map.GridCoords);
            em.AddComponent<StationDataComponent>(station);
            server.System<StationSystem>().AddGridToStation(station, map.Grid);
            ClockworkTestSetup.EnsureFloor(server.System<SharedMapSystem>(),
                server.ResolveDependency<ITileDefinitionManager>(),
                map.Grid,
                map.GridCoords,
                25);
            var marker = em.SpawnEntity(null, map.GridCoords);
            em.AddComponent<Content.Shared.Warps.WarpPointComponent>(marker).Location = "clockwork-location-unknown";
            var first = em.SpawnEntity("MobHuman", map.GridCoords);
            var second = em.SpawnEntity("MobHuman", map.GridCoords);
            var radial = server.System<RadialConstructionSystem>();
            Assert.That(
                radial.TryReserveConstruction(first, "SunriseHeraldsBeacon", map.GridCoords, out var reservation),
                Is.True);
            using (reservation)
            {
                Assert.That(radial.TryReserveConstruction(second, "SunriseHeraldsBeacon", map.GridCoords, out _),
                    Is.False);
                var policy = server.System<ClockworkConstructionPolicySystem>();
                Assert.That(policy.CanPlaceBeacon(map.GridCoords, second, out var failure, quiet: true), Is.False);
                Assert.That(failure, Is.EqualTo((LocId?)"clockwork-beacon-nearby-construction"));
                Assert.That(policy.CanPlaceBeacon(map.GridCoords.Offset(new System.Numerics.Vector2(-1, 0)),
                        second,
                        out _,
                        quiet: true),
                    Is.False);
                Assert.That(radial.TryReserveConstruction(second,
                        "SunriseHeraldsBeacon",
                        map.GridCoords.Offset(new System.Numerics.Vector2(20, 0)),
                        out var distant),
                    Is.True);
                distant.Dispose();
            }

            Assert.That(radial.TryReserveConstruction(second, "SunriseHeraldsBeacon", map.GridCoords, out var next),
                Is.True);
            next.Dispose();
            var policyAfterRelease = server.System<ClockworkConstructionPolicySystem>();
            Assert.That(policyAfterRelease.CanPlaceBeacon(new EntityCoordinates(map.Grid, 30, 0),
                    second,
                    out var invalidFailure,
                    quiet: true),
                Is.False);
            Assert.That(invalidFailure, Is.EqualTo((LocId?)"clockwork-beacon-invalid-area"));
        });
        await pair.CleanReturnAsync();
    }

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
            var component = em.GetComponent<HeraldsBeaconComponent>(beacon);
            Assert.That(rule.ClockworkPower - initialPower, Is.EqualTo(power),
                $"time={server.Timing.CurTime}; next power={component.NextPulse}; next heal={component.NextHealPulse}; " +
                $"active={server.System<ClockworkConstructionPolicySystem>().IsActiveBeacon(beacon)}");
            var damage = damageSystem.GetPositiveDamage((cultist, em.GetComponent<DamageableComponent>(cultist)));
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
                // Критическое кровотечение от подготовительного урона не должно менять исходный объём крови.
                var bloodstream = em.GetComponent<BloodstreamComponent>(uid);
                server.System<BloodstreamSystem>().TryRegulateBloodLevel(uid, bloodstream.BloodReferenceSolution.Volume);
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
    public async Task AutomaticAndManualHealingShareFiltersAndSupportOverlappingBudgets()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var healing = server.System<AreaEffectSystem>();
        var damage = server.System<DamageableSystem>();
        EntityUid source = default, target = default, outside = default;

        await server.WaitPost(() =>
        {
            source = SpawnTarget(map.GridCoords);
            target = SpawnTarget(map.GridCoords);
            outside = SpawnTarget(map.GridCoords.Offset(new System.Numerics.Vector2(20, 0)));
            var aura = em.AddComponent<AreaEffectComponent>(source);
            aura.Targeting.Radius = 2;
            aura.Targeting.IncludeSource = false;
            aura.Targeting.Whitelist = new EntityWhitelist { Components = ["Injurable"] };
            aura.Effects = [new HealthChange { Damage = new DamageSpecifier { DamageDict = { ["Slash"] = -5 } } }];

            EntityUid SpawnTarget(EntityCoordinates coordinates)
            {
                var uid = em.SpawnEntity(null, coordinates);
                em.AddComponent<DamageableComponent>(uid);
                em.AddComponent<InjurableComponent>(uid);
                damage.TryChangeDamage(uid,
                    new DamageSpecifier { DamageDict = { ["Slash"] = 50, ["Heat"] = 10, ["Shock"] = 10 } },
                    ignoreResistances: true, ignoreVariance: true);
                return uid;
            }
        });

        await pair.RunSeconds(2.2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(GetDamage(target, "Slash"), Is.LessThan(50));
            Assert.That(GetDamage(source, "Slash"), Is.EqualTo(50));
            Assert.That(GetDamage(outside, "Slash"), Is.EqualTo(50));
            var aura = em.GetComponent<AreaEffectComponent>(source);
            aura.Automatic = false;
            aura.Effects =
            [
                new SunrisePriorityHealing { Amount = 3, Types = ["Slash"] },
                new SunrisePriorityHealing { Amount = 100, Types = ["Slash"] },
                new SunrisePriorityHealing { Amount = 2, Types = ["Heat"] },
                new SunrisePriorityHealing { Amount = 4, Types = ["Shock"] },
            ];
            Assert.That(healing.TryPulse((source, aura)), Is.True);
            Assert.That(GetDamage(target, "Slash"), Is.Zero);
            Assert.That(GetDamage(target, "Heat"), Is.EqualTo(8));
            Assert.That(GetDamage(target, "Shock"), Is.EqualTo(6));
            Assert.That(GetDamage(source, "Slash"), Is.EqualTo(50));
            Assert.That(GetDamage(outside, "Slash"), Is.EqualTo(50));
            Assert.That(healing.TryPulse((source, aura), radius: -1), Is.False);

            // Площадной эффект работает и без компонента источника, и с целью без Damageable.
            var marker = em.SpawnEntity(null, map.GridCoords);
            server.System<TagSystem>().AddTag(marker, AreaMarkerTag);
            Assert.That(em.HasComponent<DamageableComponent>(marker), Is.False);
            var origin = em.SpawnEntity(null, map.GridCoords);
            Assert.That(em.HasComponent<AreaEffectComponent>(origin), Is.False);
            server.System<SharedEntityEffectsSystem>().TryApplyEffect(origin, new SunriseAreaEffect
            {
                Targets = new AreaEffectTargeting
                {
                    Radius = 2,
                    Whitelist = new EntityWhitelist { Tags = ["Cigarette"] },
                },
                Effects = [new SpawnEntity { Entity = "Paper" }],
            }, user: source);
            Assert.That(server.System<EntityLookupSystem>().GetEntitiesInRange(map.GridCoords, 2)
                .Any(uid => em.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID == "Paper"), Is.True);
        });

        await pair.CleanReturnAsync();

        float GetDamage(EntityUid uid, string type) =>
            damage.GetPositiveDamage((uid, em.GetComponent<DamageableComponent>(uid)))
                .DamageDict.GetValueOrDefault(type).Float();
    }

    [Test]
    public async Task VisualStateTracksBeaconSpacingAndDisguise()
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
