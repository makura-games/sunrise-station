using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Server.Administration.Logs;
using Content.Server._Sunrise.Cargo.Components;
using Content.Server._Sunrise.Research.Components;
using Content.Server._Sunrise.Research.Systems;
using Content.Server._Sunrise.Storyteller.Components;
using Content.Shared._Sunrise.Research;
using Content.Server.Cargo.Components;
using Content.Server.Stack;
using Content.Server.Power.Components;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared.Cargo.Components;
using Content.Shared.Construction.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Repairable;
using Content.Shared.Research.Components;
using Content.Shared.Research.Prototypes;
using Content.Shared.Research.TechnologyDisk.Components;
using Content.Shared.Shuttles.Components;
using Content.Shared.Stacks;
using Content.Shared.Station.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Spawners;
using Robust.Shared.Timing;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._Sunrise.Research;

#pragma warning disable RA0002 // Tests prepare isolated component state directly.
[TestFixture]
public sealed class PirateResearchDataSiphonTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false, Dirty = true };

    [Test]
    public async Task PrototypeHasRequiredConfiguration()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitPost(() =>
        {
            var siphon = SEntMan.SpawnEntity("SunriseResearchDataSiphonBeacon", map.GridCoords);
            var component = SEntMan.GetComponent<PirateResearchDataSiphonComponent>(siphon);
            var transform = SEntMan.GetComponent<TransformComponent>(siphon);
            var anchorable = SEntMan.GetComponent<AnchorableComponent>(siphon);

            Assert.Multiple(() =>
            {
                Assert.That(component.MaximumStationRange, Is.EqualTo(512f));
                Assert.That(component.CycleDuration, Is.EqualTo(TimeSpan.FromSeconds(300)));
                Assert.That(component.ToggleLockDuration, Is.EqualTo(TimeSpan.FromSeconds(180)));
                Assert.That(component.BatteryDuration, Is.EqualTo(TimeSpan.FromSeconds(300)));
                Assert.That(component.RechargeDuration, Is.EqualTo(TimeSpan.FromSeconds(60)));
                Assert.That(component.ActivePowerLoad, Is.EqualTo(2500f));
                Assert.That(component.IdlePowerLoad, Is.EqualTo(50f));
                Assert.That(component.DamageThreshold, Is.EqualTo(300));
                Assert.That(component.RepairPrices, Is.EqualTo(new[] { 7500, 15000, 25000 }));
                Assert.That(component.Charge, Is.EqualTo(1f));
                Assert.That(transform.Anchored, Is.True);
                Assert.That(anchorable.Flags, Is.EqualTo(AnchorableFlags.Anchorable));
                Assert.That(SEntMan.HasComponent<ApcPowerReceiverComponent>(siphon), Is.True);
                Assert.That(SEntMan.HasComponent<ResearchDataSiphonComponent>(siphon), Is.False);
            });
        });
    }

    [Test]
    public async Task ActivationValidatesAnchoringRangeAndEnergy()
    {
        var map = await Pair.CreateTestMap();
        var system = Server.System<PirateResearchDataSiphonSystem>();
        var transform = Server.System<SharedTransformSystem>();

        await Server.WaitPost(() =>
        {
            var (siphon, user) = CreateScenario(map, powered: false);
            var component = SEntMan.GetComponent<PirateResearchDataSiphonComponent>(siphon);
            component.Charge = 0f;

            Assert.That(system.CanActivate((siphon, component), user), Is.False);

            component.Charge = 1f;
            Assert.That(system.CanActivate((siphon, component), user), Is.True);

            transform.Unanchor(siphon);
            Assert.That(system.CanActivate((siphon, component), user), Is.False);

            transform.AnchorEntity(siphon);
            transform.SetWorldPosition(map.Grid, new Vector2(600f, 0f));
            Assert.That(system.CanActivate((siphon, component), user), Is.False);

            transform.SetWorldPosition(map.Grid, Vector2.Zero);
            component.Charge = 0f;
            SEntMan.GetComponent<ApcPowerReceiverComponent>(siphon).Powered = true;
            Assert.That(system.CanActivate((siphon, component), user), Is.True);
        });
    }

    [Test]
    public async Task ActivationWorksOnGridWithoutShuttle()
    {
        var map = await Pair.CreateTestMap();
        var system = Server.System<PirateResearchDataSiphonSystem>();

        await Server.WaitPost(() =>
        {
            var (siphon, user) = CreateScenario(map, powered: false);
            SEntMan.RemoveComponent<ShuttleComponent>(map.Grid);
            Assert.That(system.TryActivate(siphon, user), Is.True);
            Assert.That(SEntMan.HasComponent<ActivePirateResearchDataSiphonComponent>(siphon), Is.True);
        });
    }

    [Test]
    public async Task ActivationAllowsAnyUserAndLocksShuttle()
    {
        var map = await Pair.CreateTestMap();
        var system = Server.System<PirateResearchDataSiphonSystem>();

        await Server.WaitPost(() =>
        {
            var (siphon, _) = CreateScenario(map, powered: true);
            var arbitraryUser = SEntMan.SpawnEntity(null, map.GridCoords);

            Assert.That(system.TryActivate(siphon, arbitraryUser), Is.True);

            var active = SEntMan.GetComponent<ActivePirateResearchDataSiphonComponent>(siphon);
            var shuttle = SEntMan.GetComponent<ShuttleComponent>(map.Grid);
            var physics = SEntMan.GetComponent<PhysicsComponent>(map.Grid);
            var power = SEntMan.GetComponent<ApcPowerReceiverComponent>(siphon);
            Assert.Multiple(() =>
            {
                Assert.That(active.LockedGrid, Is.EqualTo(map.Grid.Owner));
                Assert.That(active.CycleEndsAt - Server.ResolveDependency<IGameTiming>().CurTime,
                    Is.EqualTo(TimeSpan.FromSeconds(300)));
                Assert.That(shuttle.Enabled, Is.False);
                Assert.That(physics.BodyType, Is.EqualTo(BodyType.Static));
                Assert.That(power.Load, Is.EqualTo(2500f));
            });
        });
    }

    [Test]
    public async Task CooldownRejectsEarlyManualOffAndResetsCycle()
    {
        var map = await Pair.CreateTestMap();
        var system = Server.System<PirateResearchDataSiphonSystem>();
        var timing = Server.ResolveDependency<IGameTiming>();

        await Server.WaitPost(() =>
        {
            var (siphon, user) = CreateScenario(map, powered: true);
            Assert.That(system.TryActivate(siphon, user), Is.True);
            Assert.That(system.TryDeactivate(siphon, user), Is.False);

            var active = SEntMan.GetComponent<ActivePirateResearchDataSiphonComponent>(siphon);
            active.ManualDisableAllowedAt = timing.CurTime;
            active.CycleEndsAt = timing.CurTime + TimeSpan.FromSeconds(12);
            Assert.That(system.TryDeactivate(siphon, user), Is.True);

            var cooldown = SEntMan.GetComponent<PirateResearchDataSiphonCooldownComponent>(siphon);
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.HasComponent<ActivePirateResearchDataSiphonComponent>(siphon), Is.False);
                Assert.That(cooldown.EndsAt - timing.CurTime, Is.EqualTo(TimeSpan.FromSeconds(180)));
                Assert.That(SEntMan.GetComponent<ShuttleComponent>(map.Grid).Enabled, Is.True);
                Assert.That(SEntMan.GetComponent<ApcPowerReceiverComponent>(siphon).Load, Is.EqualTo(50f));
                Assert.That(system.CanActivate(siphon, user), Is.False);
            });
        });
    }

    [Test]
    public async Task BatteryFullChargeLastsExactlyFiveUnpoweredMinutes()
    {
        var map = await Pair.CreateTestMap();
        var system = Server.System<PirateResearchDataSiphonSystem>();

        await Server.WaitPost(() =>
        {
            var (siphon, user) = CreateScenario(map, powered: false);
            Assert.That(system.TryActivate(siphon, user), Is.True);

            system.Update(299f);
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.GetComponent<PirateResearchDataSiphonComponent>(siphon).Charge,
                    Is.EqualTo(1f / 300f).Within(0.0001f));
                Assert.That(SEntMan.HasComponent<ActivePirateResearchDataSiphonComponent>(siphon), Is.True);
            });

            system.Update(1f);
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.GetComponent<PirateResearchDataSiphonComponent>(siphon).Charge, Is.Zero);
                Assert.That(SEntMan.HasComponent<ActivePirateResearchDataSiphonComponent>(siphon), Is.False);
                Assert.That(SEntMan.HasComponent<PirateResearchDataSiphonCooldownComponent>(siphon), Is.True);
                Assert.That(SEntMan.GetComponent<ShuttleComponent>(map.Grid).Enabled, Is.True);
            });
        });
    }

    [Test]
    public async Task BatteryPoweredOperationRechargesAndOffPreservesCharge()
    {
        var map = await Pair.CreateTestMap();
        var system = Server.System<PirateResearchDataSiphonSystem>();
        var timing = Server.ResolveDependency<IGameTiming>();

        await Server.WaitPost(() =>
        {
            var (siphon, user) = CreateScenario(map, powered: false);
            var component = SEntMan.GetComponent<PirateResearchDataSiphonComponent>(siphon);
            component.Charge = 0.25f;

            system.Update(120f);
            Assert.That(component.Charge, Is.EqualTo(0.25f));

            var power = SEntMan.GetComponent<ApcPowerReceiverComponent>(siphon);
            power.Powered = true;
            component.LastChargeUpdate = timing.CurTime - TimeSpan.FromSeconds(30);
            Assert.That(system.CanActivate((siphon, component), user), Is.True);
            Assert.That(component.Charge, Is.EqualTo(0.25f));

            Assert.That(system.TryActivate((siphon, component), user), Is.True);
            Assert.That(component.Charge, Is.EqualTo(0.75f).Within(0.0001f));
            system.Update(15f);
            Assert.Multiple(() =>
            {
                Assert.That(component.Charge, Is.EqualTo(1f).Within(0.0001f));
                Assert.That(SEntMan.HasComponent<ActivePirateResearchDataSiphonComponent>(siphon), Is.True);
            });
        });
    }

    [Test]
    public async Task GridLockWaitsForEveryActiveSiphon()
    {
        var map = await Pair.CreateTestMap();
        var system = Server.System<PirateResearchDataSiphonSystem>();
        var timing = Server.ResolveDependency<IGameTiming>();

        await Server.WaitPost(() =>
        {
            var (first, user) = CreateScenario(map, powered: true);
            var second = SpawnSiphon(map, powered: true);
            Assert.That(system.TryActivate(first, user), Is.True);
            Assert.That(system.TryActivate(second, user), Is.True);

            SEntMan.GetComponent<ActivePirateResearchDataSiphonComponent>(first).ManualDisableAllowedAt = timing.CurTime;
            Assert.That(system.TryDeactivate(first, user), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.GetComponent<ShuttleComponent>(map.Grid).Enabled, Is.False);
                Assert.That(SEntMan.GetComponent<PirateResearchDataSiphonGridLockComponent>(map.Grid).Sources,
                    Has.Count.EqualTo(1));
            });

            SEntMan.GetComponent<ActivePirateResearchDataSiphonComponent>(second).ManualDisableAllowedAt = timing.CurTime;
            Assert.That(system.TryDeactivate(second, user), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.GetComponent<ShuttleComponent>(map.Grid).Enabled, Is.True);
                Assert.That(SEntMan.HasComponent<PirateResearchDataSiphonGridLockComponent>(map.Grid), Is.False);
            });
        });
    }

    [Test]
    public async Task GridLockPreservesAnAlreadyDisabledShuttle()
    {
        var map = await Pair.CreateTestMap();
        var system = Server.System<PirateResearchDataSiphonSystem>();
        var timing = Server.ResolveDependency<IGameTiming>();

        await Server.WaitPost(() =>
        {
            var (siphon, user) = CreateScenario(map, powered: true);
            var shuttle = SEntMan.GetComponent<ShuttleComponent>(map.Grid);
            shuttle.Enabled = false;
            Server.System<ShuttleSystem>().Disable(map.Grid);

            Assert.That(system.TryActivate(siphon, user), Is.True);
            SEntMan.GetComponent<ActivePirateResearchDataSiphonComponent>(siphon).ManualDisableAllowedAt = timing.CurTime;
            Assert.That(system.TryDeactivate(siphon, user), Is.True);

            Assert.Multiple(() =>
            {
                Assert.That(shuttle.Enabled, Is.False);
                Assert.That(SEntMan.GetComponent<PhysicsComponent>(map.Grid).BodyType, Is.EqualTo(BodyType.Static));
            });
        });
    }

    [Test]
    public async Task GridLockDeletingActiveSiphonReleasesShuttle()
    {
        var map = await Pair.CreateTestMap();
        var system = Server.System<PirateResearchDataSiphonSystem>();

        await Server.WaitPost(() =>
        {
            var (siphon, user) = CreateScenario(map, powered: true);
            Assert.That(system.TryActivate(siphon, user), Is.True);

            SEntMan.DeleteEntity(siphon);

            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.GetComponent<ShuttleComponent>(map.Grid).Enabled, Is.True);
                Assert.That(SEntMan.HasComponent<PirateResearchDataSiphonGridLockComponent>(map.Grid), Is.False);
            });
        });
    }

    [Test]
    public async Task BankTheftDebitsEveryAccountAndSupportsUnlimitedCycles()
    {
        var map = await Pair.CreateTestMap();
        var system = Server.System<PirateResearchDataSiphonSystem>();

        await Server.WaitPost(() =>
        {
            var scenario = CreateTheftScenario(map);
            var originalBalances = new Dictionary<string, int>();
            foreach (var (account, balance) in scenario.Bank.Accounts)
            {
                originalBalances[account.Id] = balance;
            }

            Assert.That(system.TryRunCycle((scenario.Siphon, scenario.SiphonComponent, scenario.Active)), Is.True);
            foreach (var (account, originalBalance) in originalBalances)
            {
                Assert.That(scenario.Bank.Accounts[account], Is.EqualTo(originalBalance - 1500));
            }

            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.HasComponent<StationDebtComponent>(scenario.Station), Is.True);
                Assert.That(GetCreditRewardCounts(scenario.Siphon), Is.EqualTo(new[] { 9000 }));
            });

            Assert.That(system.TryRunCycle((scenario.Siphon, scenario.SiphonComponent, scenario.Active)), Is.True);
            foreach (var (account, originalBalance) in originalBalances)
            {
                Assert.That(scenario.Bank.Accounts[account], Is.EqualTo(originalBalance - 3000));
            }

            Assert.That(GetCreditRewardCounts(scenario.Siphon), Is.EqualTo(new[] { 9000, 9000 }));
        });
    }

    [Test]
    public async Task TechnologyTheftUsesMostDevelopedServerAndSkipsIneligibleDatabases()
    {
        var map = await Pair.CreateTestMap();
        var system = Server.System<PirateResearchDataSiphonSystem>();

        await Server.WaitPost(() =>
        {
            var scenario = CreateTheftScenario(map);
            var larger = SpawnResearchDatabase(scenario.StationGrid,
                "IndustrialEngineering",
                "Shuttlecraft",
                "BluespaceStorage",
                "SunriseResearchGrant");
            larger.Database.StolenTechnologies.AddRange(["IndustrialEngineering", "Shuttlecraft"]);

            var smaller = SpawnResearchDatabase(scenario.StationGrid, "BluespaceStorage");
            var client = SEntMan.SpawnEntity(null, new EntityCoordinates(scenario.StationGrid, Vector2.Zero));
            SEntMan.AddComponent<ResearchClientComponent>(client);
            var clientDatabase = SEntMan.AddComponent<TechnologyDatabaseComponent>(client);
            clientDatabase.UnlockedTechnologies.AddRange(["IndustrialEngineering", "Shuttlecraft", "BluespaceStorage"]);

            Assert.That(system.TryRunCycle((scenario.Siphon, scenario.SiphonComponent, scenario.Active)), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(larger.Database.StolenTechnologies, Does.Contain("BluespaceStorage"));
                Assert.That(larger.Database.StolenTechnologies, Does.Not.Contain("SunriseResearchGrant"));
                Assert.That(smaller.Database.StolenTechnologies, Is.Empty);
                Assert.That(clientDatabase.StolenTechnologies, Is.Empty);
                Assert.That(scenario.SiphonComponent.PendingTechnologyReturns, Does.Contain("BluespaceStorage"));
                Assert.That(GetCreditRewardCounts(scenario.Siphon), Is.EqualTo(new[] { 39000 }));
            });
        });
    }

    [TestCase("IndustrialEngineering", 7500)]
    [TestCase("Shuttlecraft", 15000)]
    [TestCase("BluespaceStorage", 30000)]
    public async Task TierTechnologyBonusIsCombinedWithBankTheft(string technology, int bonus)
    {
        var map = await Pair.CreateTestMap();
        var system = Server.System<PirateResearchDataSiphonSystem>();

        await Server.WaitPost(() =>
        {
            var scenario = CreateTheftScenario(map);
            var server = SpawnResearchDatabase(scenario.StationGrid, technology);

            Assert.That(system.TryRunCycle((scenario.Siphon, scenario.SiphonComponent, scenario.Active)), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(server.Database.StolenTechnologies, Does.Contain(technology));
                Assert.That(GetCreditRewardCounts(scenario.Siphon), Is.EqualTo(new[] { 9000 + bonus }));
            });
        });
    }

    [Test]
    public async Task NoTechnologyStillPaysBankTheftOnce()
    {
        var map = await Pair.CreateTestMap();
        var system = Server.System<PirateResearchDataSiphonSystem>();

        await Server.WaitPost(() =>
        {
            var scenario = CreateTheftScenario(map);
            var server = SpawnResearchDatabase(scenario.StationGrid, "SunriseResearchGrant");

            Assert.That(system.TryRunCycle((scenario.Siphon, scenario.SiphonComponent, scenario.Active)), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(server.Database.StolenTechnologies, Is.Empty);
                Assert.That(scenario.Bank.Accounts["Cargo"], Is.EqualTo(500));
                Assert.That(scenario.Bank.Accounts["Engineering"], Is.EqualTo(-500));
                Assert.That(GetCreditRewardCounts(scenario.Siphon), Is.EqualTo(new[] { 9000 }));
            });
        });
    }

    [Test]
    public async Task PositionAnnouncementChangesOnlyAfterGridMovement()
    {
        var map = await Pair.CreateTestMap();
        var system = Server.System<PirateResearchDataSiphonSystem>();
        var transformSystem = Server.System<SharedTransformSystem>();

        await Server.WaitPost(() =>
        {
            var (siphon, user) = CreateScenario(map, powered: true);
            var component = SEntMan.GetComponent<PirateResearchDataSiphonComponent>(siphon);

            Assert.That(system.TryActivate((siphon, component), user), Is.True);
            var firstPosition = component.LastActivationAnnouncementPosition;
            Assert.That(firstPosition, Is.Not.Null);

            SEntMan.RemoveComponent<ActivePirateResearchDataSiphonComponent>(siphon);
            Assert.That(system.TryActivate((siphon, component), user), Is.True);
            Assert.That(component.LastActivationAnnouncementPosition, Is.EqualTo(firstPosition));

            SEntMan.RemoveComponent<ActivePirateResearchDataSiphonComponent>(siphon);
            var gridPosition = transformSystem.GetWorldPosition(map.Grid);
            transformSystem.SetWorldPosition(map.Grid, gridPosition + Vector2.UnitX);

            Assert.That(system.TryActivate((siphon, component), user), Is.True);
            Assert.That(component.LastActivationAnnouncementPosition, Is.Not.EqualTo(firstPosition));
        });
    }

    [Test]
    public async Task RadarPingSpawnsForEverySuccessfulCycleAndExpires()
    {
        var map = await Pair.CreateTestMap();
        var system = Server.System<PirateResearchDataSiphonSystem>();
        var tickRate = Server.ResolveDependency<IGameTiming>().TickRate;
        EntityUid firstPing = default;

        await Server.WaitPost(() =>
        {
            var scenario = CreateTheftScenario(map);
            Assert.That(system.TryRunCycle((scenario.Siphon, scenario.SiphonComponent, scenario.Active)), Is.True);

            var pingCount = 0;
            var query = SEntMan.EntityQueryEnumerator<RadarBlipComponent, TimedDespawnComponent>();
            while (query.MoveNext(out var uid, out var blip, out var timedDespawn))
            {
                if (SEntMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID !=
                    "SunrisePirateResearchDataSiphonRadarPing")
                {
                    continue;
                }

                firstPing = uid;
                pingCount++;
                Assert.Multiple(() =>
                {
                    Assert.That(timedDespawn.Lifetime, Is.EqualTo(60));
                    Assert.That(SEntMan.HasComponent<PirateSiphonRadarPulseComponent>(uid), Is.True);
                    Assert.That(blip.RequireInSpace, Is.False);
                    Assert.That(SEntMan.HasComponent<RadarConsoleComponent>(uid), Is.False);
                });
            }

            Assert.That(pingCount, Is.EqualTo(1));
            Assert.That(system.TryRunCycle((scenario.Siphon, scenario.SiphonComponent, scenario.Active)), Is.True);

            var totalPingCount = 0;
            query = SEntMan.EntityQueryEnumerator<RadarBlipComponent, TimedDespawnComponent>();
            while (query.MoveNext(out _, out _, out _))
                totalPingCount++;

            Assert.That(totalPingCount, Is.EqualTo(2));
        });

        await Server.WaitRunTicks((int) Math.Ceiling(tickRate * 0.5));
        await Server.WaitPost(() =>
            Assert.That(SEntMan.GetComponent<RadarBlipComponent>(firstPing).Scale, Is.GreaterThan(2f)));

        await Server.WaitRunTicks(tickRate * 11);
        await Server.WaitPost(() =>
        {
            Assert.That(SEntMan.Deleted(firstPing), Is.False);
            Assert.That(SEntMan.HasComponent<PirateSiphonRadarPulseComponent>(firstPing), Is.False);
            Assert.That(SEntMan.GetComponent<RadarBlipComponent>(firstPing).Scale, Is.EqualTo(2f));
        });

        await Server.WaitRunTicks(tickRate * 50);
        await Server.WaitPost(() => Assert.That(SEntMan.Deleted(firstPing), Is.True));
    }

    [Test]
    public async Task DamageThresholdBreaksSiphonWithoutDeletingIt()
    {
        var map = await Pair.CreateTestMap();
        var system = Server.System<PirateResearchDataSiphonSystem>();
        var damageable = Server.System<DamageableSystem>();
        var prototypes = Server.ResolveDependency<IPrototypeManager>();
        var appearance = Server.System<SharedAppearanceSystem>();

        await Server.WaitPost(() =>
        {
            var (siphon, user) = CreateScenario(map, powered: true);
            var component = SEntMan.GetComponent<PirateResearchDataSiphonComponent>(siphon);
            var structural = prototypes.Index<DamageTypePrototype>("Structural");
            Assert.That(system.TryActivate((siphon, component), user), Is.True);

            var damageableComponent = SEntMan.GetComponent<DamageableComponent>(siphon);
            damageable.SetDamage((siphon, damageableComponent), new DamageSpecifier(structural, 299));
            Assert.That(SEntMan.HasComponent<BrokenPirateResearchDataSiphonComponent>(siphon), Is.False);

            damageable.SetDamage((siphon, damageableComponent), new DamageSpecifier(structural, 300));

            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.HasComponent<BrokenPirateResearchDataSiphonComponent>(siphon), Is.True);
                Assert.That(SEntMan.HasComponent<ActivePirateResearchDataSiphonComponent>(siphon), Is.False);
                Assert.That(SEntMan.GetComponent<ShuttleComponent>(map.Grid).Enabled, Is.True);
                Assert.That(SEntMan.Deleted(siphon), Is.False);
                Assert.That(appearance.TryGetData(siphon,
                    PirateResearchDataSiphonVisuals.State,
                    out PirateResearchDataSiphonVisualState state), Is.True);
                Assert.That(state, Is.EqualTo(PirateResearchDataSiphonVisualState.Destroyed));
            });
        });
    }

    [Test]
    public async Task BreakReturnsOnlyPendingTechnologyRecipesOnce()
    {
        var map = await Pair.CreateTestMap();
        var system = Server.System<PirateResearchDataSiphonSystem>();
        var prototypes = Server.ResolveDependency<IPrototypeManager>();

        await Server.WaitPost(() =>
        {
            var scenario = CreateTheftScenario(map);
            scenario.SiphonComponent.PendingTechnologyReturns.Add("IndustrialEngineering");
            scenario.SiphonComponent.PendingTechnologyReturns.Add("Shuttlecraft");
            scenario.SiphonComponent.PendingTechnologyReturns.Add("SunriseResearchGrant");

            system.BreakSiphon((scenario.Siphon, scenario.SiphonComponent));
            var returnedRecipes = GetTechnologyDiskRecipes();
            Assert.That(returnedRecipes, Has.Count.EqualTo(2));
            Assert.That(returnedRecipes, Does.Contain(
                prototypes.Index<TechnologyPrototype>("IndustrialEngineering").RecipeUnlocks));
            Assert.That(returnedRecipes, Does.Contain(
                prototypes.Index<TechnologyPrototype>("Shuttlecraft").RecipeUnlocks));
            Assert.That(scenario.SiphonComponent.PendingTechnologyReturns, Is.Empty);

            system.BreakSiphon((scenario.Siphon, scenario.SiphonComponent));
            Assert.That(GetTechnologyDiskRecipes(), Has.Count.EqualTo(2));

            SEntMan.RemoveComponent<BrokenPirateResearchDataSiphonComponent>(scenario.Siphon);
            scenario.SiphonComponent.PendingTechnologyReturns.Add("BluespaceStorage");
            system.BreakSiphon((scenario.Siphon, scenario.SiphonComponent));
            Assert.That(GetTechnologyDiskRecipes(), Has.Count.EqualTo(3));
        });
    }

    [Test]
    public async Task RepairPaymentEscalatesAndConsumesOnlyRequiredCredits()
    {
        var map = await Pair.CreateTestMap();
        var system = Server.System<PirateResearchDataSiphonSystem>();
        var stackSystem = Server.System<StackSystem>();

        await Server.WaitPost(() =>
        {
            var (siphon, user) = CreateScenario(map, powered: true);
            var component = SEntMan.GetComponent<PirateResearchDataSiphonComponent>(siphon);
            var repairable = SEntMan.GetComponent<RepairableComponent>(siphon);

            for (var repairIndex = 0; repairIndex < 4; repairIndex++)
            {
                system.BreakSiphon((siphon, component));
                var repaired = new RepairedEvent((siphon, repairable), user);
                SEntMan.EventBus.RaiseLocalEvent(siphon, ref repaired);
                Assert.That(SEntMan.HasComponent<PirateResearchDataSiphonAwaitingPaymentComponent>(siphon), Is.True);

                var insufficient = SEntMan.SpawnEntity("SpaceCash", map.GridCoords);
                var insufficientStack = SEntMan.GetComponent<StackComponent>(insufficient);
                stackSystem.SetCount((insufficient, insufficientStack), 100);
                Assert.That(system.TryPayRepair((siphon, component),
                    (insufficient, insufficientStack),
                    user), Is.False);
                Assert.That(insufficientStack.Count, Is.EqualTo(100));

                var cash = SEntMan.SpawnEntity("SpaceCash", map.GridCoords);
                var cashStack = SEntMan.GetComponent<StackComponent>(cash);
                stackSystem.SetCount((cash, cashStack), 30000);
                var expectedPrice = repairIndex switch
                {
                    0 => 7500,
                    1 => 15000,
                    _ => 25000,
                };

                Assert.That(system.TryPayRepair((siphon, component), (cash, cashStack), user), Is.True);
                Assert.Multiple(() =>
                {
                    Assert.That(cashStack.Count, Is.EqualTo(30000 - expectedPrice));
                    Assert.That(component.CompletedRepairs, Is.EqualTo(repairIndex + 1));
                    Assert.That(SEntMan.HasComponent<BrokenPirateResearchDataSiphonComponent>(siphon), Is.False);
                    Assert.That(SEntMan.HasComponent<PirateResearchDataSiphonAwaitingPaymentComponent>(siphon), Is.False);
                });
            }
        });
    }

    private (EntityUid Siphon, EntityUid User) CreateScenario(TestMapData map, bool powered)
    {
        var mapSystem = Server.System<SharedMapSystem>();
        var stationGrid = mapSystem.CreateGridEntity(map.MapId);
        mapSystem.SetTile(stationGrid, stationGrid, Vector2i.Zero, new Tile(1));
        var station = SEntMan.SpawnEntity(null, MapCoordinates.Nullspace);
        SEntMan.AddComponent<MainStationComponent>(station);
        SEntMan.AddComponent<StationDataComponent>(station).Grids.Add(stationGrid);
        SEntMan.AddComponent<StationMemberComponent>(stationGrid).Station = station;

        var siphon = SpawnSiphon(map, powered);
        var user = SEntMan.SpawnEntity(null, map.GridCoords);
        return (siphon, user);
    }

    private EntityUid SpawnSiphon(TestMapData map, bool powered)
    {
        var siphon = SEntMan.SpawnEntity("SunriseResearchDataSiphonBeacon", map.GridCoords);
        SEntMan.GetComponent<ApcPowerReceiverComponent>(siphon).Powered = powered;
        return siphon;
    }

    private TheftScenario CreateTheftScenario(TestMapData map)
    {
        var mapSystem = Server.System<SharedMapSystem>();
        var stationGrid = mapSystem.CreateGridEntity(map.MapId);
        mapSystem.SetTile(stationGrid, stationGrid, Vector2i.Zero, new Tile(1));
        var station = SEntMan.SpawnEntity(null, MapCoordinates.Nullspace);
        SEntMan.AddComponent<MainStationComponent>(station);
        SEntMan.AddComponent<StationDataComponent>(station).Grids.Add(stationGrid);
        SEntMan.AddComponent<StationMemberComponent>(stationGrid).Station = station;
        var bank = SEntMan.AddComponent<StationBankAccountComponent>(station);

        var siphon = SpawnSiphon(map, powered: true);
        var siphonComponent = SEntMan.GetComponent<PirateResearchDataSiphonComponent>(siphon);
        var active = SEntMan.AddComponent<ActivePirateResearchDataSiphonComponent>(siphon);
        active.LockedGrid = map.Grid;
        return new TheftScenario(station, stationGrid, bank, siphon, siphonComponent, active);
    }

    private (EntityUid Server, TechnologyDatabaseComponent Database) SpawnResearchDatabase(
        EntityUid stationGrid,
        params string[] technologies)
    {
        var server = SEntMan.SpawnEntity(null, new EntityCoordinates(stationGrid, Vector2.Zero));
        SEntMan.AddComponent<ResearchServerComponent>(server);
        var database = SEntMan.AddComponent<TechnologyDatabaseComponent>(server);
        foreach (var technology in technologies)
        {
            database.UnlockedTechnologies.Add(technology);
        }

        return (server, database);
    }

    private List<int> GetCreditRewardCounts(EntityUid siphon)
    {
        var transformSystem = Server.System<SharedTransformSystem>();
        var siphonCoordinates = transformSystem.GetMapCoordinates(siphon);
        var rewards = new List<int>();
        var query = SEntMan.EntityQueryEnumerator<StackComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var stack, out var transform))
        {
            if (stack.StackTypeId != "Credit")
                continue;

            var rewardCoordinates = transformSystem.GetMapCoordinates(uid, transform);
            if (rewardCoordinates.MapId == siphonCoordinates.MapId &&
                Vector2.DistanceSquared(rewardCoordinates.Position, siphonCoordinates.Position) < 0.01f)
            {
                rewards.Add(stack.Count);
            }
        }

        return rewards;
    }

    private List<IReadOnlyList<ProtoId<LatheRecipePrototype>>> GetTechnologyDiskRecipes()
    {
        var recipes = new List<IReadOnlyList<ProtoId<LatheRecipePrototype>>>();
        var query = SEntMan.EntityQueryEnumerator<TechnologyDiskComponent>();
        while (query.MoveNext(out _, out var disk))
        {
            if (disk.Recipes != null)
                recipes.Add(disk.Recipes);
        }

        return recipes;
    }

    private readonly record struct TheftScenario(
        EntityUid Station,
        EntityUid StationGrid,
        StationBankAccountComponent Bank,
        EntityUid Siphon,
        PirateResearchDataSiphonComponent SiphonComponent,
        ActivePirateResearchDataSiphonComponent Active);
}

[TestFixture]
public sealed class PirateResearchDataSiphonAnnouncementTest : GameTest
{
    public override PoolSettings PoolSettings => new()
    {
        Connected = false,
        Dirty = true,
        AdminLogsEnabled = true,
        DummyTicker = false,
    };

    [Test]
    public async Task EveryTheftAtSamePositionAnnouncesTheStolenTechnology()
    {
        var map = await Pair.CreateTestMap();
        var system = Server.System<PirateResearchDataSiphonSystem>();
        var logs = Server.ResolveDependency<IAdminLogManager>();
        var before = (await logs.CurrentRoundLogs()).Count(log => log.Message.Contains("Sh4nt.Y_Siph0n"));
        string firstName = default!;
        string secondName = default!;

        await Server.WaitPost(() =>
        {
            var mapSystem = Server.System<SharedMapSystem>();
            var stationGrid = mapSystem.CreateGridEntity(map.MapId);
            mapSystem.SetTile(stationGrid, stationGrid, Vector2i.Zero, new Tile(1));
            var station = SEntMan.SpawnEntity(null, MapCoordinates.Nullspace);
            SEntMan.AddComponent<MainStationComponent>(station);
            SEntMan.AddComponent<StationDataComponent>(station).Grids.Add(stationGrid);
            SEntMan.AddComponent<StationMemberComponent>(stationGrid).Station = station;
            SEntMan.AddComponent<StationBankAccountComponent>(station);

            var researchServer = SEntMan.SpawnEntity(null, new EntityCoordinates(stationGrid, Vector2.Zero));
            SEntMan.AddComponent<ResearchServerComponent>(researchServer);
            var database = SEntMan.AddComponent<TechnologyDatabaseComponent>(researchServer);
            database.UnlockedTechnologies.AddRange(["IndustrialEngineering", "Shuttlecraft"]);
            var prototypes = Server.ResolveDependency<IPrototypeManager>();
            firstName = Loc.GetString(prototypes.Index<TechnologyPrototype>("IndustrialEngineering").Name);
            secondName = Loc.GetString(prototypes.Index<TechnologyPrototype>("Shuttlecraft").Name);

            var siphon = SEntMan.SpawnEntity("SunriseResearchDataSiphonBeacon", map.GridCoords);
            var component = SEntMan.GetComponent<PirateResearchDataSiphonComponent>(siphon);
            var active = SEntMan.AddComponent<ActivePirateResearchDataSiphonComponent>(siphon);
            active.LockedGrid = map.Grid;
            Assert.That(system.TryRunCycle((siphon, component, active)), Is.True);
            Assert.That(system.TryRunCycle((siphon, component, active)), Is.True);
            Assert.That(database.StolenTechnologies, Has.Count.EqualTo(2));
        });

        await PoolManager.WaitUntil(Server, async () =>
        {
            var messages = (await logs.CurrentRoundLogs())
                .Where(log => log.Message.Contains("Sh4nt.Y_Siph0n"))
                .Select(log => log.Message)
                .ToList();
            return messages.Count >= before + 2 &&
                   messages.Any(message => message.Contains(firstName)) &&
                   messages.Any(message => message.Contains(secondName));
        });
    }
}
