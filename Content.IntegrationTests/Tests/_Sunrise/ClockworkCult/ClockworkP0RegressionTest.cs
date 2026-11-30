using System.Collections.Generic;
using Content.Shared._Sunrise.CollectiveMind;
using Content.Server._Sunrise.ClockworkCult.GameRule;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.WorldConversion;
using Robust.Shared.Prototypes;
using System.Numerics;
using System.Linq;
using Content.Server._Sunrise.ClockworkCult.Mobs;
using Content.Server._Sunrise.ClockworkCult.SoulVessel;
using Content.Server._Sunrise.ClockworkCult.Structures;
using Content.Server._Sunrise.ClockworkCult.Silicons;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Wires;
using Robust.Shared.Containers;
using Content.Shared.Hands.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Mind;
using Content.Shared.Movement.Components;
using Robust.Client.GameObjects;
using Content.Server._Sunrise.WorldConversion;
using Content.Shared._Sunrise.RadialConstruction;
using Content.Shared.Weapons.Hitscan.Components;
using Content.Shared.Weapons.Hitscan.Events;
using Content.Shared.Maps;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Content.Client._Sunrise.ClockworkCult;
using Robust.Client.Graphics;
using Content.Server.GameTicking;
using Content.Server._Sunrise.ClockworkCult.Heart;
using Robust.Shared.Timing;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Sunrise.ClockworkCult;

[TestFixture]
public sealed class ClockworkP0RegressionTest
{
    private static readonly EntProtoId RulePrototype = "ClockworkCult";

    [TestPrototypes]
    private const string Prototypes = """
- type: radialStructureRecipe
  id: SunriseTestClockworkZeroQuota
  category: ClockworkTest
  name: clockwork-structure-cogscarab-fabricator
  resultConstruction: TableBrass
  resultPrototype: SunriseCogscarabFabricator
  maxCountPerMap: 0
  icon:
    sprite: _Sunrise/ClockworkCult/Structures/structures.rsi
    state: fabricator
- type: entity
  id: SunriseTestProtectedConversionChild
  parent: WallPlastitaniumIndestructible
  components:
  - type: Damageable
- type: entity
  id: SunriseTestIndestructibleLookalike
  parent: WallSolid
- type: worldConversionMap
  id: SunriseTestConversionPolicy
  protectedPrototypes: [WallPlastitaniumIndestructible]
  wallConversionChance: 1
  wallConversions:
    BaseWall: WallClock

""";
    [Test]
    public async Task CollectiveChannelsAreOrderedUniqueAndReplaceable()
    {
        await using var pair = await PoolManager.GetServerClient();
        var em = pair.Server.EntMan;
        var system = pair.Server.System<SharedCollectiveMindSystem>();
        EntityUid uid = default;
        bool missingRemoved = true, createdByRemove = true;
        bool firstAdded = false, duplicateAdded = true, replaced = false, unchanged = true;
        await pair.Server.WaitPost(() =>
        {
            uid = em.SpawnEntity(null, MapCoordinates.Nullspace);
            missingRemoved = system.RemoveMind(uid, "BloodCult");
            createdByRemove = em.HasComponent<CollectiveMindComponent>(uid);
            firstAdded = system.AddMind(uid, "BloodCult");
            duplicateAdded = system.AddMind(uid, "BloodCult");
            system.AddMind(uid, "FleshCult");
            system.RemoveMind(uid, "BloodCult");
            replaced = system.SetMinds(uid, ["Zombie", "Zombie"]);
            unchanged = system.SetMinds(uid, ["Zombie"]);
        });
        await pair.Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(missingRemoved, Is.False);
                Assert.That(createdByRemove, Is.False);
                Assert.That(firstAdded, Is.True);
                Assert.That(duplicateAdded, Is.False);
                Assert.That(replaced, Is.True);
                Assert.That(unchanged, Is.False);
                Assert.That(em.GetComponent<CollectiveMindComponent>(uid).Minds.Select(id => id.Id), Is.EqualTo(new[] { "Zombie" }));
            });
        });
        await pair.Server.WaitPost(() => em.DeleteEntity(uid));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CollectiveChannelsSyncToClient()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var system = server.System<SharedCollectiveMindSystem>();
        EntityUid uid = default;
        await server.WaitPost(() =>
        {
            uid = em.SpawnEntity("MobHuman", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(pair.Player!, uid);
            system.AddMind(uid, "BloodCult");
            system.AddMind(uid, "FleshCult");
        });
        await Check(["BloodCult", "FleshCult"]);
        await server.WaitPost(() => system.RemoveMind(uid, "BloodCult"));
        await Check(["FleshCult"]);
        await server.WaitPost(() => system.SetMinds(uid, ["Zombie", "Zombie"]));
        await Check(["Zombie"]);
        await server.WaitPost(() => system.SetMinds(uid, []));
        await Check([]);

        async Task Check(string[] expected)
        {
            await pair.RunTicksSync(5);
            await pair.SyncTicks(targetDelta: 1);
            await server.WaitAssertion(() =>
                Assert.That(em.GetComponent<CollectiveMindComponent>(uid).Minds.Select(id => id.Id), Is.EqualTo(expected)));
            await pair.Client.WaitAssertion(() =>
            {
                var clientUid = pair.Client.EntMan.GetEntity(em.GetNetEntity(uid));
                Assert.That(pair.Client.EntMan.GetComponent<CollectiveMindComponent>(clientUid).Minds.Select(id => id.Id),
                    Is.EqualTo(expected));
            });
        }
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CultDeconversionPreservesOtherChannelAndZombieReplacesChannels()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var minds = server.System<SharedCollectiveMindSystem>();
        var cult = server.System<Content.Server._Sunrise.ClockworkCult.ClockworkCultistSystem>();
        EntityUid cultist = default, zombie = default, empty = default;
        bool converted = false, deconverted = false, emptyChanged = true, missingRemoved = true;
        await server.WaitPost(() =>
        {
            empty = em.SpawnEntity(null, map.GridCoords);
            emptyChanged = minds.SetMinds(empty, []);
            missingRemoved = minds.RemoveMind(empty, "BloodCult");
            cultist = em.SpawnEntity("MobHuman", map.GridCoords);
            converted = cult.TryConvertCultist(cultist, giveConversionItem: false);
            minds.AddMind(cultist, "FleshCult");
            deconverted = cult.TryDeconvertCultist(cultist, silent: true);
            zombie = em.SpawnEntity("MobHuman", map.GridCoords);
            minds.SetMinds(zombie, ["BloodCult", "FleshCult"]);
            server.System<Content.Server.Zombies.ZombieSystem>().ZombifyEntity(zombie);
        });
        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(converted && deconverted, Is.True);
                Assert.That(em.GetComponent<CollectiveMindComponent>(cultist).Minds.Select(id => id.Id), Is.EqualTo(new[] { "FleshCult" }));
                Assert.That(em.GetComponent<CollectiveMindComponent>(zombie).Minds.Select(id => id.Id), Is.EqualTo(new[] { "Zombie" }));
                Assert.That(emptyChanged || missingRemoved, Is.False);
                Assert.That(em.HasComponent<CollectiveMindComponent>(empty), Is.False);
            });
        });
        await pair.CleanReturnAsync();
    }

    [TestCase(127, false)]
    [TestCase(128, false)]
    [TestCase(129, false)]
    [TestCase(127, true)]
    [TestCase(128, true)]
    [TestCase(129, true)]
    public async Task AuraContainerTraversalStopsAtVisitedEntityLimit(int count, bool wide)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var batteries = server.System<Content.Shared.Power.EntitySystems.SharedBatterySystem>();
        var containers = server.System<SharedContainerSystem>();
        var nodes = new List<EntityUid>();
        await server.WaitPost(() =>
        {
            for (var i = 0; i < count; i++)
            {
                var uid = em.SpawnEntity(null, MapCoordinates.Nullspace);
                var battery = em.EnsureComponent<Content.Shared.Power.Components.BatteryComponent>(uid);
                batteries.SetMaxCharge((uid, battery), 100);
                batteries.SetCharge((uid, battery), 100);
                if (i > 0)
                {
                    var parent = wide ? nodes[0] : nodes[i - 1];
                    var container = containers.EnsureContainer<Container>(parent, "test-emp-contents");
                    if (!containers.Insert(uid, container))
                        throw new InvalidOperationException("Unable to construct test container tree.");
                }
                nodes.Add(uid);
            }
            server.System<Content.Server._Sunrise.ClockworkCult.ClockworkAuraSystem>()
                .ApplyEmpToMobAndEquipment(nodes[0], 10, TimeSpan.FromSeconds(2), nodes[0]);
        });
        await server.WaitAssertion(() =>
        {
            for (var i = 0; i < count; i++)
                Assert.That(batteries.GetCharge(nodes[i]).Charge, Is.EqualTo(i < 128 ? 90 : 100), $"EMP target {i}");
        });
        await server.WaitPost(() =>
        {
            foreach (var uid in nodes)
            {
                if (em.EntityExists(uid))
                    em.DeleteEntity(uid);
            }
        });
        await pair.CleanReturnAsync();
    }

    [TestCase(0f)]
    [TestCase(0.05f)]
    public async Task WavesRejectZeroAndMinimumRadiusOnBothSides(float radius)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var map = await pair.CreateTestMap();
        var server = pair.Server;
        await server.WaitPost(() =>
        {
            var observer = server.EntMan.SpawnEntity("MobObserver", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(pair.Player!, observer);
        });
        var ids = new uint[4];
        await server.WaitPost(() =>
        {
            var waves = server.System<Content.Shared._Sunrise.ClockworkCult.Effects.ClockworkWaveSystem>();
            var coords = new MapCoordinates(Vector2.Zero, map.MapId);
            ids[0] = waves.SpawnHeartHealWave(coords, radius);
            ids[1] = waves.SpawnHeartStunWave(coords, radius);
            ids[2] = waves.SpawnConversionWave(map.MapId, Vector2.Zero, 0, radius, 0);
            ids[3] = server.System<Content.Shared._Sunrise.Effects.SharedSunriseExpandingWaveSystem>().SpawnEmpWave(coords, radius);
        });
        await server.WaitAssertion(() => Assert.That(ids, Is.All.Zero));
        await pair.Client.WaitPost(() =>
        {
            var waves = pair.Client.System<Content.Shared._Sunrise.ClockworkCult.Effects.ClockworkWaveSystem>();
            var coords = new MapCoordinates(Vector2.Zero, map.MapId);
            ids[0] = waves.SpawnHeartHealWave(coords, radius);
            ids[1] = waves.SpawnHeartStunWave(coords, radius);
            ids[2] = waves.SpawnConversionWave(map.MapId, Vector2.Zero, 0, radius, 0);
            ids[3] = pair.Client.System<Content.Shared._Sunrise.Effects.SharedSunriseExpandingWaveSystem>().SpawnEmpWave(coords, radius);
        });
        await pair.Client.WaitAssertion(() => Assert.That(ids, Is.All.Zero));
        await pair.RunTicksSync(5);
        await pair.CleanReturnAsync();
    }

    [TestCase("initial")]
    [TestCase("stopped")]
    [TestCase("rejected")]
    [TestCase("cleanup")]
    public async Task UnacceptedConversionWaveCannotApplyCultEffects(string scenario)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var network = pair.Client.ResolveDependency<IEntityNetworkManager>();
        var impulses = 0;
        void OnMessage(object sender, object message)
        {
            if (message is ClockworkShaderImpulseEvent or ClockworkCameraShakeEvent)
                impulses++;
        }
        EntityUid ruleUid = default, victim = default;
        await pair.Client.WaitPost(() => network.ReceivedSystemMessage += OnMessage);
        try
        {
            await server.WaitPost(() =>
            {
                var ticker = server.System<GameTicker>();
                ruleUid = ticker.AddGameRule(RulePrototype);
                ticker.StartGameRule(ruleUid);
                var rule = em.GetComponent<ClockworkCultRuleComponent>(ruleUid);
                var center = server.System<SharedTransformSystem>().ToMapCoordinates(map.GridCoords).Position;
                if (scenario != "initial")
                    em.EventBus.RaiseEvent(EventSource.Local, new WorldConversionWaveStartedEvent(
                        "ClockworkWorldConversion", map.MapId, center, 0, 4, 1, false));
                if (scenario == "stopped")
                    em.EventBus.RaiseEvent(EventSource.Local, new WorldConversionWaveStoppedEvent());
                if (scenario == "cleanup")
                    em.EventBus.RaiseEvent(EventSource.Local, new Content.Shared.GameTicking.RoundRestartCleanupEvent());
                rule.ConversionMap = "SunriseTestConversionPolicy";
                if (scenario is "initial" or "rejected")
                    em.EventBus.RaiseEvent(EventSource.Local, new WorldConversionWaveStartedEvent(
                        "ClockworkWorldConversion", map.MapId, center, 0, 4, 1, false));
                // После сброса индекса создаём настоящую цель; иначе пустой индекс скрыл бы дефект.
                victim = em.SpawnEntity("MobHuman", map.GridCoords);
                em.EventBus.RaiseEvent(EventSource.Local, new WorldConversionWaveAdvancedEvent(
                    "ClockworkWorldConversion", map.MapId, center, 16, true, new WorldConversionWorkBudget(100000, 100000)));
                em.EventBus.RaiseEvent(EventSource.Local, new WorldConversionWavePlayerReachedEvent("ClockworkWorldConversion", pair.Player!));
            });
            await pair.RunTicksSync(5);
            await server.WaitAssertion(() => Assert.That(em.HasComponent<ClockworkBrassPetrifiedComponent>(victim), Is.False));
            await pair.Client.WaitAssertion(() => Assert.That(impulses, Is.Zero));
        }
        finally
        {
            await pair.Client.WaitPost(() => network.ReceivedSystemMessage -= OnMessage);
            await server.WaitPost(() =>
            {
                em.EventBus.RaiseEvent(EventSource.Local, new WorldConversionWaveStoppedEvent());
                if (em.EntityExists(ruleUid))
                {
                    server.System<GameTicker>().EndGameRule(ruleUid);
                    em.DeleteEntity(ruleUid);
                }
            });
        }
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ExactHealingDoesNotRedistributeDamageTypes()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        EntityUid uid = default;
        await server.WaitPost(() =>
        {
            uid = em.SpawnEntity("MobHuman", MapCoordinates.Nullspace);
            server.System<DamageableSystem>().TryChangeDamage(uid,
                new DamageSpecifier { DamageDict = { ["Blunt"] = 10, ["Slash"] = 7 } },
                ignoreResistances: true, ignoreVariance: true);
            server.System<Content.Server._Sunrise.ClockworkCult.ClockworkAuraSystem>().HealDamage(uid,
                new DamageSpecifier { DamageDict = { ["Slash"] = 20, ["Heat"] = 5 } });
        });
        await server.WaitAssertion(() =>
        {
            var damage = server.System<DamageableSystem>().GetPositiveDamage((uid, em.GetComponent<Content.Shared.Damage.Components.DamageableComponent>(uid)));
            Assert.That(damage.DamageDict.GetValueOrDefault("Slash").Float(), Is.Zero);
            Assert.That(damage.DamageDict["Blunt"].Float(), Is.EqualTo(10));
        });
        await server.WaitPost(() =>
            server.System<Content.Server._Sunrise.ClockworkCult.ClockworkAuraSystem>().HealDamage(uid, new DamageSpecifier()));
        await server.WaitAssertion(() => Assert.That(server.System<DamageableSystem>()
            .GetPositiveDamage((uid, em.GetComponent<Content.Shared.Damage.Components.DamageableComponent>(uid)))
            .DamageDict["Blunt"].Float(), Is.EqualTo(10)));
        await server.WaitPost(() =>
        {
            var aura = server.System<Content.Server._Sunrise.ClockworkCult.ClockworkAuraSystem>();
            var healing = new DamageSpecifier { DamageDict = { ["Blunt"] = 20, ["Slash"] = 7, ["Heat"] = 5 } };
            aura.HealDamage(uid, healing);
            aura.HealDamage(uid, healing);
        });
        await server.WaitAssertion(() => Assert.That(server.System<DamageableSystem>()
            .GetPositiveDamage((uid, em.GetComponent<Content.Shared.Damage.Components.DamageableComponent>(uid)))
            .GetTotal().Float(), Is.Zero));
        await server.WaitPost(() => em.DeleteEntity(uid));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ConversionUsesInheritedPolicyInsteadOfPrototypeSpelling()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid protectedWall = default, ordinaryWall = default;
        await server.WaitPost(() =>
        {
            ClockworkTestSetup.EnsureFloor(server.System<SharedMapSystem>(), server.ResolveDependency<ITileDefinitionManager>(), map.Grid, map.GridCoords, 4);
            protectedWall = em.SpawnEntity("SunriseTestProtectedConversionChild", map.GridCoords);
            ordinaryWall = em.SpawnEntity("SunriseTestIndestructibleLookalike", map.GridCoords.Offset(Vector2.UnitX));
        });
        await pair.RunTicksSync(2);
        await server.WaitPost(() => server.System<WorldConversionSystem>().ConvertArea(map.GridCoords, 3f, "SunriseTestConversionPolicy"));
        await pair.RunTicksSync(2);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.EntityExists(protectedWall), Is.True);
            Assert.That(em.EntityExists(ordinaryWall), Is.False);
        });
        await pair.CleanReturnAsync();
    }

    [TestCase(76f, true)]
    [TestCase(78f, false)]
    public async Task ScarabUsesConfiguredWarningThresholdAndTick(float initial, bool warned)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        CogscarabComponent comp = default!;
        EntityUid scarab = default;
        await server.WaitPost(() =>
        {
            var uid = server.EntMan.SpawnEntity("SunriseMobCogscarab", MapCoordinates.Nullspace);
            scarab = uid;
            comp = server.EntMan.GetComponent<CogscarabComponent>(uid);
            comp.MaxWindUpSeconds = 300;
            comp.LowWindUpThreshold = 0.25f;
            comp.WindUpTickInterval = TimeSpan.FromSeconds(2);
            comp.WindUpSeconds = initial;
            comp.LowWindUpWarned = false;
            comp.NextTick = TimeSpan.Zero;
            server.System<CogscarabSystem>().Update(0);
        });
        await server.WaitAssertion(() =>
        {
            Assert.That(comp.WindUpSeconds, Is.EqualTo(initial - 2));
            Assert.That(comp.LowWindUpWarned, Is.EqualTo(warned));
        });
        await server.WaitPost(() => server.EntMan.DeleteEntity(scarab));
        await pair.CleanReturnAsync();
    }

    [TestCase(0f, 6, 300f)]
    [TestCase(0f, 6, 0f)]
    [TestCase(150f, 4, 300f)]
    [TestCase(300f, 1, 300f)]
    public async Task ScarabAlertUsesConfiguredMaximum(float windUp, short severity, float maximum)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        EntityUid uid = default;
        await server.WaitPost(() =>
        {
            uid = server.EntMan.SpawnEntity("SunriseMobCogscarab", MapCoordinates.Nullspace);
            var comp = server.EntMan.GetComponent<CogscarabComponent>(uid);
            comp.MaxWindUpSeconds = maximum;
            comp.WindUpSeconds = windUp;
            comp.NextTick = TimeSpan.Zero;
            server.System<CogscarabSystem>().Update(0);
        });
        await server.WaitAssertion(() => Assert.That(server.EntMan.GetComponent<CogscarabComponent>(uid).LastAlertSeverity, Is.EqualTo(severity)));
        await server.WaitPost(() => server.EntMan.DeleteEntity(uid));
        await pair.CleanReturnAsync();
    }

    [TestCase(false, false)]
    [TestCase(true, false)]
    [TestCase(false, true)]
    [TestCase(true, true)]
    public async Task TrackedRitualDeletionRollsBack(bool queued, bool ark)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var ticker = server.System<GameTicker>();
        var map = await pair.CreateTestMap();
        EntityUid ruleUid = default;
        ClockworkCultRuleComponent rule = default!;
        await server.WaitPost(() =>
        {
            ruleUid = ticker.AddGameRule(RulePrototype);
            ticker.StartGameRule(ruleUid);
            rule = em.GetComponent<ClockworkCultRuleComponent>(ruleUid);
            var ritual = em.SpawnEntity(ark ? "SunriseArkOfClockworkJusticar" : "SunriseHeartOfRatvar", map.GridCoords);
            rule.Stage = ark ? ClockworkCultStage.SummoningArk : ClockworkCultStage.BreakSeals;
            if (ark)
                rule.ActiveArk = ritual;
            else
                rule.ActiveHeart = ritual;
            if (queued)
                em.QueueDeleteEntity(ritual);
            else
                em.DeleteEntity(ritual);
        });
        await pair.RunTicksSync(2);
        await server.WaitAssertion(() =>
        {
            Assert.That(rule.Stage, Is.EqualTo(ClockworkCultStage.NeedHeart));
            Assert.That(rule.ActiveHeart, Is.Null);
            Assert.That(rule.ActiveArk, Is.Null);
            Assert.That(rule.RemainingSeals, Is.EqualTo(3));
        });
        await server.WaitPost(() => em.DeleteEntity(ruleUid));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task EndedRuleCannotDriveGameplay()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var ticker = server.System<GameTicker>();
        var rules = server.System<ClockworkCultRuleSystem>();
        var map = await pair.CreateTestMap();
        var conversion = server.System<WorldConversionSystem>();
        EntityUid uid = default;
        await server.WaitPost(() =>
        {
            uid = ticker.AddGameRule(RulePrototype);
            ticker.StartGameRule(uid);
            var rule = server.EntMan.GetComponent<ClockworkCultRuleComponent>(uid);
            rule.ApocalypseActive = true;
            rule.ApocalypseStage = ClockworkApocalypseStage.Flash;
            rule.ApocalypseClimaxDuration = 0f;
            rule.ApocalypseClimaxStartTime = server.ResolveDependency<IGameTiming>().CurTime;
            rule.ApocalypseConversionStarted = true;
            server.System<SharedMapSystem>().SetTile(map.Grid, Vector2i.Zero,
                new Tile(((ContentTileDefinition)server.ResolveDependency<ITileDefinitionManager>()["FloorSteel"]).TileId));
            conversion.StartStationConversionWave(map.MapId, Vector2.Zero, "ClockworkWorldConversion", 1f);
            server.System<HeartOfRatvarSystem>().Update(0f);
            Assert.That(rule.ApocalypseStage, Is.EqualTo(ClockworkApocalypseStage.Flash), "Финал ждёт конверсию.");
            ticker.EndGameRule(uid);
        });
        await server.WaitAssertion(() =>
        {
            Assert.That(rules.GetRule(), Is.Null);
            Assert.That(conversion.HasPendingConversions, Is.False);
            Assert.That(server.EntMan.GetComponent<ClockworkCultRuleComponent>(uid).ApocalypseActive, Is.False);
        });
        await server.WaitPost(() => server.EntMan.DeleteEntity(uid));
        await pair.CleanReturnAsync();
    }
    [Test]
    public async Task ConstructionReservationsUseDestinationAndRelease()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var radial = server.System<RadialConstructionSystem>();
        var source = await pair.CreateTestMap();
        var destination = await pair.CreateTestMap();
        await server.WaitPost(() =>
        {
            var user = em.SpawnEntity("MobHuman", source.GridCoords);
            ProtoId<RadialStructureRecipePrototype> zeroRecipeId = "SunriseTestClockworkZeroQuota";
            var zeroRecipe = server.ProtoMan.Index(zeroRecipeId);
            Assert.That(radial.CanConstruct(user, zeroRecipe, quiet: true), Is.False);
            Assert.That(radial.TryReserveConstruction(user, "SunriseCogscarabFabricator", destination.GridCoords, out var first), Is.True);
            using (first)
            {
                Assert.That(radial.TryReserveConstruction(user, "SunriseCogscarabFabricator", destination.GridCoords, out var second), Is.True);
                using (second)
                {
                    Assert.That(radial.TryReserveConstruction(user, "SunriseCogscarabFabricator", destination.GridCoords, out _), Is.False);
                    Assert.That(radial.CanCompleteReservation(first, source.GridCoords), Is.False);
                    Assert.That(radial.CanCompleteReservation(first, destination.GridCoords), Is.True);
                    var unfinished = em.SpawnEntity(null, destination.GridCoords);
                    radial.TrackUnfinishedConstruction(second, unfinished);
                    Assert.That(radial.CanCompleteReservation(first, destination.GridCoords), Is.False);
                }
            }
            Assert.That(radial.TryReserveConstruction(user, "SunriseCogscarabFabricator", destination.GridCoords, out var afterCancel), Is.True);
            afterCancel.Dispose();
        });
        await pair.CleanReturnAsync();
    }

    [TestCase(7f)]
    [TestCase(2f)]
    public async Task HitscanKeepsRangeAcrossTwoDomes(float range)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        await server.WaitPost(() =>
        {
            var origin = map.GridCoords;
            var gun = em.SpawnEntity(null, origin);
            var first = em.SpawnEntity(null, origin.Offset(new Vector2(3, 0)));
            var second = em.SpawnEntity(null, origin.Offset(new Vector2(6, 0)));
            var firstDome = em.AddComponent<ClockworkTimeStopDomeComponent>(first);
            firstDome.Radius = 1f;
            var secondDome = em.AddComponent<ClockworkTimeStopDomeComponent>(second);
            secondDome.Radius = 1f;
            var beam = em.SpawnEntity("BasicHitscanNoBeam", MapCoordinates.Nullspace);
            em.GetComponent<HitscanBasicRaycastComponent>(beam).MaxDistance = range;
            var trace = new HitscanTraceEvent { FromCoordinates = origin, ShotDirection = Vector2.UnitX, Gun = gun };
            em.EventBus.RaiseLocalEvent(beam, ref trace);
            Assert.That(firstDome.FrozenHitscans, Has.Count.EqualTo(1));
            Assert.That(firstDome.FrozenHitscans[0].RemainingDistance, Is.EqualTo(range - 2f).Within(0.01f));
            em.DeleteEntity(first);
            if (range == 2f)
                Assert.That(secondDome.FrozenHitscans, Is.Empty);
            else
            {
                Assert.That(secondDome.FrozenHitscans, Has.Count.EqualTo(1));
                Assert.That(secondDome.FrozenHitscans[0].RemainingDistance, Is.EqualTo(2f).Within(0.01f));
            }
            em.DeleteEntity(second);
            em.DeleteEntity(beam);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task NormalConversionPreservesChangedTilesAndCanCancel()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var maps = server.System<SharedMapSystem>();
        var conversion = server.System<WorldConversionSystem>();
        var transform = server.System<SharedTransformSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var map = await pair.CreateTestMap();
        var steel = new Tile(((ContentTileDefinition) tiles["FloorSteel"]).TileId);
        var brass = ((ContentTileDefinition) tiles["FloorBrass"]).TileId;
        var removed = new Vector2i(25, 0);
        var replaced = new Vector2i(24, 0);
        var replacement = new Tile(((ContentTileDefinition) tiles["FloorWood"]).TileId);
        await server.WaitPost(() =>
        {
            for (var x = 0; x <= 25; x++)
            for (var y = 0; y < 12; y++)
                maps.SetTile(map.Grid, new Vector2i(x, y), steel);
            conversion.StartStationConversionWave(map.MapId, transform.GetWorldPosition(map.Grid), "ClockworkWorldConversion", 1f);
        });
        // Подготовка завершилась, но дальние кольца ещё не дошли до изменяемых клеток.
        await pair.RunSeconds(0.2f);
        await server.WaitPost(() =>
        {
            maps.SetTile(map.Grid, removed, Tile.Empty);
            maps.SetTile(map.Grid, replaced, replacement);
        });
        for (var i = 0; i < 100; i++)
        {
            await pair.RunTicksSync(5);
            var pending = false;
            await server.WaitAssertion(() => pending = conversion.HasPendingConversions);
            if (!pending)
                break;
        }
        await server.WaitAssertion(() =>
        {
            Assert.That(conversion.HasPendingConversions, Is.False);
            Assert.That(maps.GetTileRef(map.Grid, removed).Tile.IsEmpty, Is.True);
            Assert.That(maps.GetTileRef(map.Grid, replaced).Tile, Is.EqualTo(replacement));
            Assert.That(maps.GetTileRef(map.Grid, Vector2i.Zero).Tile.TypeId, Is.EqualTo(brass));
        });
        await server.WaitPost(() =>
        {
            maps.SetTile(map.Grid, Vector2i.Zero, steel);
            conversion.StartStationConversionWave(map.MapId, transform.GetWorldPosition(map.Grid), "ClockworkWorldConversion", 1f);
            conversion.ClearPendingConversions();
        });
        await pair.RunTicksSync(5);
        await server.WaitAssertion(() =>
        {
            Assert.That(conversion.HasPendingConversions, Is.False);
            Assert.That(maps.GetTileRef(map.Grid, Vector2i.Zero).Tile, Is.EqualTo(steel));
        });
        await pair.CleanReturnAsync();
    }
    [TestCase(false)]
    [TestCase(true)]
    public async Task ReattachRestoresActualApocalypseOutcome(bool completed)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            Connected = true,
            DummyTicker = false,
            Dirty = true,
        });
        var server = pair.Server;
        var client = pair.Client;
        var ticker = server.System<GameTicker>();
        var map = await pair.CreateTestMap();
        EntityUid ruleUid = default;
        await server.WaitPost(() =>
        {
            ruleUid = ticker.AddGameRule(RulePrototype);
            ticker.StartGameRule(ruleUid);
            var rule = server.EntMan.GetComponent<ClockworkCultRuleComponent>(ruleUid);
            rule.Stage = ClockworkCultStage.HasRisen;
            rule.ApocalypseStage = ClockworkApocalypseStage.Finished;
            rule.ApocalypseOutcome = completed ? ClockworkApocalypseOutcome.Completed : ClockworkApocalypseOutcome.Averted;
            ticker.EndRound();
            var observer = server.EntMan.SpawnEntity("MobObserver", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(pair.Player!, observer);
        });
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() =>
        {
            var overlays = client.ResolveDependency<IOverlayManager>();
            var active = overlays.TryGetOverlay<ClockworkApocalypseOverlay>(out var overlay) && overlay.Active;
            Assert.That(active, Is.EqualTo(completed));
        });
        await server.WaitPost(() => ticker.EndGameRule(ruleUid));
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() =>
            Assert.That(client.ResolveDependency<IOverlayManager>().HasOverlay<ClockworkApocalypseOverlay>(), Is.False));
        await pair.CleanReturnAsync();
    }
    [Test]
    public async Task RejectedDoAftersAndAnchoringReportFailure()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        await server.WaitPost(() =>
        {
            var user = em.SpawnEntity("MobHuman", map.MapCoords);
            em.EnsureComponent<ClockworkCultistComponent>(user);
            em.RemoveComponent<HandsComponent>(user);
            var scarab = em.SpawnEntity("SunriseMobCogscarab", map.MapCoords);
            var scarabComp = em.GetComponent<CogscarabComponent>(scarab);
            scarabComp.WindUpSeconds = 0;
            Assert.That(server.System<CogscarabSystem>().TryStartWindUp((scarab, scarabComp), user, null), Is.False);

            var golem = em.SpawnEntity("SunriseMobClockworkGolem", map.MapCoords);
            server.System<DamageableSystem>().TryChangeDamage(golem,
                new DamageSpecifier { DamageDict = { ["Blunt"] = 10 } }, ignoreResistances: true);
            var brass = em.SpawnEntity("SheetBrass", map.MapCoords);
            Assert.That(server.System<ClockworkGolemSystem>().TryStartHeal(
                (golem, em.GetComponent<ClockworkGolemComponent>(golem)), user, brass), Is.False);

            var vessel = em.SpawnEntity("SunriseSoulVessel", map.MapCoords);
            var brain = em.SpawnEntity("PositronicBrain", map.MapCoords);
            var mind = server.System<SharedMindSystem>().CreateMind(null, "Capture target");
            server.System<SharedMindSystem>().TransferTo(mind, brain);
            Assert.That(server.System<ClockworkSoulVesselSystem>().TryStartCapture(
                (vessel, em.GetComponent<ClockworkSoulVesselComponent>(vessel)), user, brain), Is.False);

            var altar = em.SpawnEntity("SunriseAltarCredence", map.MapCoords.Offset(new Vector2(1000, 1000)));
            server.System<SharedTransformSystem>().Unanchor(altar, em.GetComponent<TransformComponent>(altar));
            var slab = em.SpawnEntity("SunriseClockworkSlab", map.MapCoords);
            Assert.That(server.System<ClockworkStructureSystem>().TryAnchorWithSlab(
                (altar, em.GetComponent<ClockworkStructureComponent>(altar)), slab, user), Is.False);
        });
        await pair.CleanReturnAsync();
    }

    [TestCase("BorgChassisSelectable")]
    [TestCase("BorgChassisDerelict")]
    public async Task BorgVisualRemovalRestoresOriginalLayers(string prototype)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        EntityUid borg = default;
        EntityUid clientBorg = default;
        bool[] originalVisibility = [];
        string[] movementKeys = [];
        await server.WaitPost(() => borg = server.EntMan.SpawnEntity(prototype, map.GridCoords));
        await pair.RunTicksSync(5);
        await client.WaitAssertion(() =>
        {
            clientBorg = client.EntMan.GetEntity(server.EntMan.GetNetEntity(borg));
            originalVisibility = client.EntMan.GetComponent<SpriteComponent>(clientBorg).AllLayers.Select(layer => layer.Visible).ToArray();
            if (client.EntMan.TryGetComponent<SpriteMovementComponent>(clientBorg, out var movement))
                movementKeys = movement.MovementLayers.Keys.ToArray();
        });
        await server.WaitPost(() => server.EntMan.EnsureComponent<ClockworkBorgComponent>(borg));
        await pair.RunTicksSync(5);
        await client.WaitAssertion(() =>
        {
            var layers = client.EntMan.GetComponent<SpriteComponent>(clientBorg).AllLayers;
            Assert.That(layers.Count(layer => layer.Visible), Is.EqualTo(1));
        });
        await server.WaitPost(() => server.EntMan.RemoveComponent<ClockworkBorgComponent>(borg));
        await pair.RunTicksSync(5);
        await client.WaitAssertion(() =>
        {
            Assert.That(client.EntMan.GetComponent<SpriteComponent>(clientBorg).AllLayers.Select(layer => layer.Visible),
                Is.EqualTo(originalVisibility));
            if (client.EntMan.TryGetComponent<SpriteMovementComponent>(clientBorg, out var movement))
                Assert.That(movement.MovementLayers.Keys, Is.EquivalentTo(movementKeys));
        });
        await pair.CleanReturnAsync();
    }
    [Test]
    public async Task FailedVesselInsertionPreservesMind()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        await server.WaitPost(() =>
        {
            var user = em.SpawnEntity("MobHuman", map.GridCoords);
            em.EnsureComponent<ClockworkCultistComponent>(user);
            var vessel = em.SpawnEntity("SunriseSoulVessel", map.GridCoords);
            var mindSystem = server.System<SharedMindSystem>();
            var mind = mindSystem.CreateMind(null, "Vessel");
            mindSystem.TransferTo(mind, vessel);
            var borg = em.SpawnEntity("BorgChassisSelectable", map.GridCoords);
            server.System<SharedWiresSystem>().TogglePanel(borg, em.GetComponent<WiresPanelComponent>(borg), true, user);
            var containers = server.System<SharedContainerSystem>();
            var holder = containers.EnsureContainer<Container>(vessel, "test-recursive-insertion");
            Assert.That(containers.Insert(borg, holder), Is.True);
            // Вставка сосуда в находящегося внутри него борга создала бы цикл контейнеров.
            Assert.That(server.System<ClockworkBorgUpgradeSystem>().TryInsertSoulVesselIntoBorg(
                (borg, em.GetComponent<BorgChassisComponent>(borg)), user, vessel), Is.False);
            Assert.That(mindSystem.TryGetMind(vessel, out var actualMind, out _), Is.True);
            Assert.That(actualMind, Is.EqualTo(mind.Owner));
            Assert.That(mindSystem.TryGetMind(borg, out _, out _), Is.False);
        });
        await pair.CleanReturnAsync();
    }
}
