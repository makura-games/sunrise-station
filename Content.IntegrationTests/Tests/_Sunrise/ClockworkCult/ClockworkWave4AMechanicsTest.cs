using Content.Server._Sunrise.ClockworkCult;
using Content.Server._Sunrise.ClockworkCult.GameRule;
using Content.Server.GameTicking;
using Content.Server.Station.Systems;
using Content.Server._Sunrise.ClockworkCult.Mobs;
using Content.Server._Sunrise.ClockworkCult.Structures;
using Content.Server._Sunrise.ClockworkCult.Heart;
using Content.Server._Sunrise.WorldConversion;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.RadialConstruction;
using Content.Shared._Sunrise.ItemEnchant;
using Content.Shared.Bible.Components;
using Content.Shared.Body.Components;
using Content.Shared.Body;
using Content.Shared.Body.Systems;
using Content.Shared.Buckle;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Components.SolutionManager;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.EntityEffects;
using Content.Shared.Emp;
using Content.Shared.Inventory;
using Content.Shared.Mech.Components;
using Content.Shared.Mech.EntitySystems;
using Content.Shared.Stunnable;
using Content.Server._Sunrise.ClockworkCult.Effects;
using Content.Shared.Maps;
using Content.Shared.Mobs.Components;
using Content.Shared.Stacks;
using Content.Shared.Station.Components;
using Content.Shared.Warps;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Client.GameObjects;

namespace Content.IntegrationTests.Tests._Sunrise.ClockworkCult;

[TestFixture]
public sealed class ClockworkWave4AMechanicsTest
{
    private static readonly EntProtoId RulePrototype = "ClockworkCult";

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: SheetSteel
  id: SunriseTestClockworkSteelLargeStack
  components:
  - type: Stack
    stackType: Steel
    maxCountOverride: 50
";

    internal static EntityUid AddStationArea(IEntityManager em, EntityUid grid)
    {
        var station = em.SpawnEntity(null, new EntityCoordinates(grid, 0, 0));
        em.AddComponent<StationDataComponent>(station);
        em.System<StationSystem>().AddGridToStation(station, grid);
        var point = em.SpawnEntity(null, new EntityCoordinates(grid, 0.5f, 0.5f));
        em.AddComponent<WarpPointComponent>(point).Location = "Запад";
        return station;
    }

    [Test]
    public async Task GoalsRemainReachedAfterPowerIsSpent()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        EntityUid ruleUid = default;
        ClockworkCultRuleComponent rule = default!;
        await server.WaitPost(() =>
        {
            var ticker = server.System<GameTicker>();
            ruleUid = ticker.AddGameRule(RulePrototype);
            ticker.StartGameRule(ruleUid);
            rule = server.EntMan.GetComponent<ClockworkCultRuleComponent>(ruleUid);
            rule.Stage = ClockworkCultStage.DemandsPower;
            AddStationArea(server.EntMan, map.Grid);
            var beacon = server.EntMan.SpawnEntity("SunriseHeraldsBeacon", map.GridCoords);
            rule.PowerGoal = 100;
            rule.BeaconGoal = 1;
            rule.CultistsGoal = 2;
            rule.ClockworkPower = 100;
            server.System<ClockworkCultRuleSystem>().CheckStageProgression(rule);
            Assert.That(rule.PowerGoalReached, Is.True);
            Assert.That(rule.BeaconGoalReached, Is.True);
            rule.ClockworkPower = 0;
            server.EntMan.DeleteEntity(beacon);
            rule.CultistsGoal = 1;
            var cultist = server.EntMan.SpawnEntity("MobHuman", map.GridCoords);
            server.System<ClockworkCultistSystem>().TryConvertCultist(cultist, giveConversionItem: false, rule: rule);
            server.System<ClockworkCultRuleSystem>().CheckStageProgression(rule);
        });
        await server.WaitAssertion(() => Assert.That(rule.Stage, Is.EqualTo(ClockworkCultStage.NeedHeart)));
        await server.WaitPost(() => server.EntMan.DeleteEntity(ruleUid));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task HolyWaterHasSymptomsBeforeLateDeconversionAndCleansSolutions()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        await server.WaitPost(() =>
        {
            var uid = em.SpawnEntity("MobHuman", map.GridCoords);
            server.System<ClockworkCultistSystem>().TryConvertCultist(uid, giveConversionItem: false);
            var cultist = em.GetComponent<ClockworkCultistComponent>(uid);
            var robe = em.SpawnEntity("SunriseClockworkRobe", map.GridCoords);
            Assert.That(server.System<InventorySystem>().TryEquip(uid, uid, robe, "outerClothing", silent: true, force: true), Is.True);
            var blood = em.GetComponent<BloodstreamComponent>(uid);
            var solutions = server.System<SharedSolutionContainerSystem>();
            solutions.TryGetSolution(uid, blood.BloodSolutionName, out var solution, out var contents);
            solutions.TryAddReagent(solution!.Value, "Holywater", 20);
            var body = server.System<BodySystem>();
            foreach (var organ in body.EnumerateOrgans<SolutionManagerComponent>(uid))
            {
                foreach (var (_, organSolution) in solutions.EnumerateSolutions((organ.Owner, organ.Comp2)))
                    solutions.TryAddReagent(organSolution, "Holywater", 20);
            }
            var now = server.ResolveDependency<IGameTiming>().CurTime;
            var effect = new ClockworkHolyWater { DeconvertChance = 1 };
            var effects = server.System<SharedEntityEffectsSystem>();

            effects.ApplyEffect(uid, effect);
            Assert.That(cultist.HolyWaterExposureSeconds, Is.LessThan(60));
            Assert.That(cultist.HolyWaterSymptoms, Is.False);
            Assert.That(em.HasComponent<ClockworkCultistComponent>(uid), Is.True);

            cultist.HolyWaterExposureSeconds = 59;
            cultist.LastHolyWaterExposure = now - TimeSpan.FromSeconds(1);
            effects.ApplyEffect(uid, effect);
            Assert.That(cultist.HolyWaterSymptoms, Is.True);
            Assert.That(em.HasComponent<ClockworkCultistComponent>(uid), Is.True);

            cultist.HolyWaterExposureSeconds = 148;
            cultist.LastHolyWaterExposure = now - TimeSpan.FromSeconds(1);
            effects.ApplyEffect(uid, effect);
            Assert.That(em.HasComponent<ClockworkCultistComponent>(uid), Is.True);
            cultist.LastHolyWaterExposure = now - TimeSpan.FromSeconds(1);
            effects.ApplyEffect(uid, effect);
            Assert.That(em.HasComponent<ClockworkCultistComponent>(uid), Is.False);
            Assert.That(contents!.GetTotalPrototypeQuantity("Holywater").Float(), Is.Zero);
            foreach (var organ in body.EnumerateOrgans<SolutionManagerComponent>(uid))
            {
                foreach (var (_, organSolution) in solutions.EnumerateSolutions((organ.Owner, organ.Comp2)))
                    Assert.That(organSolution.Comp.Solution.GetTotalPrototypeQuantity("Holywater").Float(), Is.Zero);
            }
            Assert.That(cultist.HolyWaterExposureSeconds, Is.Zero);
            Assert.That(server.System<SharedContainerSystem>().IsEntityInContainer(robe), Is.False);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task BeaconAreaPolicyChecksStationDuplicatesAndReservations()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var other = await pair.CreateTestMap();
        await server.WaitPost(() =>
        {
            var maps = server.System<SharedMapSystem>();
            var tile = (ContentTileDefinition)server.ResolveDependency<ITileDefinitionManager>()["Plating"];
            for (var x = 0; x <= 10; x++)
                maps.SetTile(map.Grid, new Vector2i(x, 0), new Tile(tile.TileId));
            AddStationArea(em, map.Grid);
            AddStationArea(em, other.Grid);
            var point = em.SpawnEntity(null, new EntityCoordinates(map.Grid, 10.5f, 0.5f));
            em.AddComponent<WarpPointComponent>(point).Location = "Восток";
            var user = em.SpawnEntity("MobHuman", map.GridCoords);
            var radial = server.System<RadialConstructionSystem>();
            Assert.That(radial.TryReserveConstruction(user, "SunriseHeraldsBeacon", map.GridCoords, out var pending), Is.True);
            Assert.That(radial.TryReserveConstruction(user, "SunriseHeraldsBeacon", map.GridCoords, out _), Is.False);
            Assert.That(radial.CanCompleteReservation(pending, map.GridCoords), Is.True);
            pending.Dispose();

            var west = em.SpawnEntity("SunriseHeraldsBeacon", map.GridCoords);
            var duplicate = em.SpawnEntity("SunriseHeraldsBeacon", map.GridCoords);
            var east = em.SpawnEntity("SunriseHeraldsBeacon", new EntityCoordinates(map.Grid, 10.5f, 0.5f));
            var secondStation = em.SpawnEntity("SunriseHeraldsBeacon", other.GridCoords);
            var space = em.SpawnEntity("SunriseHeraldsBeacon", new EntityCoordinates(map.Grid, 30, 0));
            var policy = server.System<ClockworkConstructionPolicySystem>();
            Assert.That(policy.IsActiveBeacon(west), Is.True);
            Assert.That(policy.IsActiveBeacon(duplicate), Is.False);
            Assert.That(policy.IsActiveBeacon(east), Is.True);
            Assert.That(policy.IsActiveBeacon(secondStation), Is.True);
            Assert.That(policy.IsActiveBeacon(space), Is.False);
            Assert.That(server.System<ClockworkCultRuleSystem>().GetActiveBeaconsCount(), Is.EqualTo(3));
            Assert.That(radial.TryReserveConstruction(user, "SunriseHeraldsBeacon", map.GridCoords, out _), Is.False);
            em.RemoveComponent<StationMemberComponent>(other.Grid);
            Assert.That(policy.IsActiveBeacon(secondStation), Is.False);
        });
        await server.WaitPost(() => em.DeleteEntity(map.MapUid));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task BeaconHealsConfiguredTypesBloodAndDifferentBodies()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        await server.WaitPost(() =>
        {
            AddStationArea(em, map.Grid);
            var ticker = server.System<GameTicker>();
            var ruleUid = ticker.AddGameRule(RulePrototype);
            ticker.StartGameRule(ruleUid);
            var human = em.SpawnEntity("MobHuman", map.GridCoords);
            server.System<ClockworkCultistSystem>().TryConvertCultist(human, giveConversionItem: false);
            var borg = em.SpawnEntity("BorgChassisGeneric", map.GridCoords);
            em.EnsureComponent<ClockworkCultistComponent>(borg);
            var animal = em.SpawnEntity("SunriseMobClockworkIan", map.GridCoords);
            var damage = server.System<DamageableSystem>();
            foreach (var uid in new[] { human, borg, animal })
            {
                damage.TryChangeDamage(uid, new DamageSpecifier { DamageDict = { ["Slash"] = 20, ["Heat"] = 20 } },
                    ignoreResistances: true, ignoreGlobalModifiers: true, ignoreVariance: true);
            }
            var blood = server.System<BloodstreamSystem>();
            blood.TryModifyBloodLevel(human, -50);
            var beforeBlood = blood.GetBloodLevel(human);
            var beacon = em.SpawnEntity("SunriseHeraldsBeacon", map.GridCoords);
            em.GetComponent<HeraldsBeaconComponent>(beacon).NextPulse = TimeSpan.Zero;
            server.System<HeraldsBeaconSystem>().Update(0);
            Assert.That(damage.GetPositiveDamage((human, em.GetComponent<DamageableComponent>(human))).DamageDict["Slash"].Float(), Is.EqualTo(20));
            Assert.That(damage.GetPositiveDamage((human, em.GetComponent<DamageableComponent>(human))).DamageDict["Heat"].Float(), Is.EqualTo(10));
            Assert.That(damage.GetPositiveDamage((borg, em.GetComponent<DamageableComponent>(borg))).DamageDict["Slash"].Float(), Is.EqualTo(15));
            Assert.That(damage.GetPositiveDamage((borg, em.GetComponent<DamageableComponent>(borg))).DamageDict["Heat"].Float(), Is.EqualTo(15));
            Assert.That(damage.GetPositiveDamage((animal, em.GetComponent<DamageableComponent>(animal))).GetTotal().Float(), Is.EqualTo(32));
            Assert.That(blood.GetBloodLevel(human), Is.GreaterThan(beforeBlood));
            em.DeleteEntity(ruleUid);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ScarabCanHideButCannotBuildItsFabricator()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        await server.WaitPost(() =>
        {
            var em = server.EntMan;
            var uid = em.SpawnEntity("SunriseMobCogscarab", map.GridCoords);
            var comp = em.GetComponent<CogscarabComponent>(uid);
            var system = server.System<CogscarabSystem>();
            Assert.That(comp.HideAction, Is.Not.Null);
            Assert.That(system.TryToggleHide((uid, null)), Is.True);
            Assert.That(comp.Hidden, Is.True);
            Assert.That(system.TryToggleHide((uid, null)), Is.True);
            Assert.That(comp.Hidden, Is.False);
            var radial = server.System<RadialConstructionSystem>();
            Assert.That(radial.CanConstructByConstructionId(uid, "SunriseCogscarabFabricator", quiet: true), Is.False);
            Assert.That(radial.TryReserveConstruction(uid, "SunriseCogscarabFabricator", map.GridCoords, out _), Is.False);
            system.TryToggleHide((uid, null));
            em.RemoveComponent<CogscarabComponent>(uid);
            Assert.That(comp.Hidden, Is.False);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ScarabHideRestoresClientDrawDepthOnRevealAndComponentRemoval()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var client = pair.Client;
        var map = await pair.CreateTestMap();
        EntityUid scarab = default;
        NetEntity netScarab = default;
        int originalDepth = 0;
        await server.WaitPost(() =>
        {
            scarab = server.EntMan.SpawnEntity("SunriseMobCogscarab", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(pair.Player!, scarab);
            netScarab = server.EntMan.GetNetEntity(scarab);
        });
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() => originalDepth = client.EntMan.GetComponent<SpriteComponent>(client.EntMan.GetEntity(netScarab)).DrawDepth);
        await server.WaitPost(() => server.System<CogscarabSystem>().TryToggleHide((scarab, null)));
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() => Assert.That(
            client.EntMan.GetComponent<SpriteComponent>(client.EntMan.GetEntity(netScarab)).DrawDepth,
            Is.EqualTo((int)Content.Shared.DrawDepth.DrawDepth.FloorObjects)));
        await server.WaitPost(() => server.System<CogscarabSystem>().TryToggleHide((scarab, null)));
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() => Assert.That(
            client.EntMan.GetComponent<SpriteComponent>(client.EntMan.GetEntity(netScarab)).DrawDepth, Is.EqualTo(originalDepth)));
        await server.WaitPost(() => server.System<CogscarabSystem>().TryToggleHide((scarab, null)));
        await pair.RunTicksSync(10);
        await server.WaitPost(() => server.EntMan.RemoveComponent<CogscarabComponent>(scarab));
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() => Assert.That(
            client.EntMan.GetComponent<SpriteComponent>(client.EntMan.GetEntity(netScarab)).DrawDepth, Is.EqualTo(originalDepth)));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task AltarResetsWhenVictimChangesAndRetriesConversionAfterThreshold()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid ruleUid = default;
        await server.WaitPost(() =>
        {
            var ticker = server.System<GameTicker>();
            ruleUid = ticker.AddGameRule(RulePrototype);
            ticker.StartGameRule(ruleUid);
            var cultist = em.SpawnEntity("MobHuman", map.GridCoords);
            server.System<ClockworkCultistSystem>().TryConvertCultist(cultist, giveConversionItem: false);
            var altarUid = em.SpawnEntity("SunriseAltarCredence", map.GridCoords);
            var altar = em.GetComponent<ClockworkAltarComponent>(altarUid);
            var first = em.SpawnEntity("MobHuman", map.GridCoords);
            var second = em.SpawnEntity("MobHuman", map.GridCoords);
            var buckle = server.System<SharedBuckleSystem>();
            Assert.That(buckle.TryBuckle(first, cultist, altarUid), Is.True);
            altar.RitualVictim = first;
            altar.RitualSeconds = altar.SoulExtractThresholdSeconds - 1;
            buckle.Unbuckle((first, null), cultist);
            Assert.That(altar.RitualSeconds, Is.Zero);
            Assert.That(buckle.TryBuckle(second, cultist, altarUid), Is.True);
            altar.NextSecond = TimeSpan.Zero;
            server.System<ClockworkAltarSystem>().Update(1);
            Assert.That(altar.RitualVictim, Is.EqualTo(second));
            Assert.That(altar.RitualSeconds, Is.EqualTo(1));
            Assert.That(em.IsQueuedForDeletion(second), Is.False);
            altar.RitualSeconds = altar.ConvertThresholdSeconds + 1;
            altar.NextSecond = TimeSpan.Zero;
            server.System<ClockworkAltarSystem>().Update(1);
            Assert.That(em.HasComponent<ClockworkCultistComponent>(second), Is.True);
            em.DeleteEntity(ruleUid);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task WorldConversionPreservesStackAndMachineContents()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        await server.WaitPost(() =>
        {
            var em = server.EntMan;
            var steel = em.SpawnEntity("SunriseTestClockworkSteelLargeStack", map.GridCoords);
            server.System<SharedStackSystem>().SetCount(steel, 37);
            Assert.That(server.System<SharedStackSystem>().GetCount(steel), Is.EqualTo(37));
            var machine = em.SpawnEntity("MedicalScanner", map.GridCoords);
            var patient = em.SpawnEntity("MobHuman", map.GridCoords);
            var containers = server.System<SharedContainerSystem>();
            var container = containers.EnsureContainer<Container>(machine, "sunrise-test-patient");
            Assert.That(containers.Insert(patient, container), Is.True);
            server.System<WorldConversionSystem>().ConvertArea(map.GridCoords, 2, "ClockworkWorldConversion", playEffect: false);
            Assert.That(em.IsQueuedForDeletion(steel), Is.True);
            Assert.That(em.IsQueuedForDeletion(machine), Is.True);
            Assert.That(em.EntityExists(patient), Is.True);
            Assert.That(containers.IsEntityInContainer(patient), Is.False);
            var total = 0;
            var stacks = em.EntityQueryEnumerator<StackComponent, TransformComponent, MetaDataComponent>();
            while (stacks.MoveNext(out _, out var stack, out var xform, out var meta))
            {
                if (xform.GridUid == map.Grid && meta.EntityPrototype?.ID == "SheetBrass")
                    total += stack.Count;
            }
            Assert.That(total, Is.EqualTo(37));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ReconstructionCursesEnemiesAndBasicHeartPulseConvertsBorgs()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid pulseBorg = default;
        await server.WaitPost(() =>
        {
            var user = em.SpawnEntity("MobHuman", map.GridCoords);
            server.System<ClockworkCultistSystem>().TryConvertCultist(user, giveConversionItem: false);
            var enemy = em.SpawnEntity("MobHuman", map.GridCoords);
            var chaplain = em.SpawnEntity("MobHuman", map.GridCoords);
            em.AddComponent<BibleUserComponent>(chaplain);
            var enemyHeadset = em.SpawnEntity("ClothingHeadsetService", map.GridCoords);
            var chaplainHeadset = em.SpawnEntity("ClothingHeadsetService", map.GridCoords);
            var inventory = server.System<InventorySystem>();
            Assert.That(inventory.TryEquip(enemy, enemy, enemyHeadset, "ears", silent: true, force: true), Is.True);
            Assert.That(inventory.TryEquip(chaplain, chaplain, chaplainHeadset, "ears", silent: true, force: true), Is.True);
            var borg = em.SpawnEntity("BorgChassisGeneric", map.GridCoords);
            var mech = em.SpawnEntity("MechRipley", map.GridCoords);
            server.System<SharedMechSystem>().SetIntegrity(mech, 100);
            em.EventBus.RaiseEvent(EventSource.Local, new ClockworkReconstructionEvent(map.GridCoords, 4, user));
            Assert.That(em.HasComponent<StunnedComponent>(enemy), Is.True);
            Assert.That(em.HasComponent<StunnedComponent>(chaplain), Is.False);
            Assert.That(em.HasComponent<EmpDisabledComponent>(enemyHeadset), Is.True);
            Assert.That(em.HasComponent<EmpDisabledComponent>(chaplainHeadset), Is.False);
            Assert.That(em.HasComponent<ClockworkCultistComponent>(borg), Is.True);
            Assert.That(em.HasComponent<ClockworkMechComponent>(mech), Is.False);
            var mechComp = em.GetComponent<MechComponent>(mech);
            Assert.That(mechComp.Integrity.Float(), Is.EqualTo(100f));

            pulseBorg = em.SpawnEntity("BorgChassisGeneric", map.GridCoords);
            var heartUid = em.SpawnEntity("SunriseHeartOfRatvar", map.GridCoords);
            var heart = em.GetComponent<HeartOfRatvarComponent>(heartUid);
            heart.CurseDial = false;
            heart.NextPulse = TimeSpan.Zero;
            heart.PulseInterval = TimeSpan.FromSeconds(10);
        });
        await pair.RunSeconds(0.2f);
        await server.WaitAssertion(() => Assert.That(em.HasComponent<ClockworkCultistComponent>(pulseBorg), Is.True));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task BasicHeartPulseConvertsMechsWithoutHealingThenRepairsHalfAndHonkerResists()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid mech = default;
        EntityUid pilot = default;
        EntityUid honker = default;
        EntityUid heartUid = default;
        float initialDamage = 0;
        float maxIntegrity = 0;
        await server.WaitPost(() =>
        {
            mech = em.SpawnEntity("MechRipley", map.GridCoords);
            honker = em.SpawnEntity("MechHonker", map.GridCoords);
            pilot = em.SpawnEntity("MobHuman", map.GridCoords);
            var vehicle = server.System<Content.Shared.Vehicle.Systems.VehicleSystem>();
            Assert.That(vehicle.TryEnter(mech, pilot), Is.True);
            var mechComp = em.GetComponent<MechComponent>(mech);
            maxIntegrity = mechComp.MaxIntegrity.Float();
            initialDamage = maxIntegrity * 0.75f;
            server.System<DamageableSystem>().SetDamage(mech,
                new DamageSpecifier { DamageDict = { ["Blunt"] = initialDamage } });
            heartUid = em.SpawnEntity("SunriseHeartOfRatvar", map.GridCoords);
            var heart = em.GetComponent<HeartOfRatvarComponent>(heartUid);
            heart.CurseDial = false;
            heart.NextPulse = TimeSpan.Zero;
            heart.PulseInterval = TimeSpan.FromSeconds(10);
        });
        await pair.RunSeconds(0.2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<ClockworkMechComponent>(mech), Is.True);
            Assert.That(em.HasComponent<ClockworkMechComponent>(honker), Is.False);
            Assert.That(server.System<DamageableSystem>().GetTotalDamage(mech).Float(), Is.EqualTo(initialDamage).Within(0.01f));
            Assert.That(server.System<Content.Shared.Vehicle.Systems.VehicleSystem>().TryGetOperator(mech, out _), Is.False);
            Assert.That(server.System<SharedContainerSystem>().IsEntityInContainer(pilot), Is.False);
        });
        await server.WaitPost(() => em.GetComponent<HeartOfRatvarComponent>(heartUid).NextPulse = TimeSpan.Zero);
        await pair.RunSeconds(0.2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<DamageableSystem>().GetTotalDamage(mech).Float(), Is.EqualTo(initialDamage - maxIntegrity * 0.5f).Within(0.01f));
            Assert.That(em.GetComponent<MechComponent>(mech).Integrity.Float(), Is.EqualTo(maxIntegrity * 0.75f).Within(0.01f));
        });
        await server.WaitPost(() => em.GetComponent<HeartOfRatvarComponent>(heartUid).NextPulse = TimeSpan.Zero);
        await pair.RunSeconds(0.2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<DamageableSystem>().GetTotalDamage(mech).Float(), Is.Zero);
            Assert.That(em.GetComponent<MechComponent>(mech).Integrity.Float(), Is.EqualTo(maxIntegrity));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    [TestCase(false)]
    [TestCase(true)]
    public async Task HeartMechRepairSynchronizesBrokenAndDirectlySetIntegrity(bool integrityOnly)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        await server.WaitPost(() =>
        {
            var mech = em.SpawnEntity("MechRipley", map.GridCoords);
            var component = em.GetComponent<MechComponent>(mech);
            em.AddComponent<ClockworkMechComponent>(mech);
            var damage = server.System<DamageableSystem>();
            if (integrityOnly)
                server.System<SharedMechSystem>().SetIntegrity(mech, component.MaxIntegrity * 0.25f);
            else
                damage.SetDamage(mech, new DamageSpecifier { DamageDict = { ["Blunt"] = component.MaxIntegrity * 1.4f } });
            var oldIntegrity = component.Integrity;
            Assert.That(em.IsQueuedForDeletion(mech), Is.False);
            em.EventBus.RaiseEvent(EventSource.Local, new ClockworkReconstructionEvent(map.GridCoords, 4, mech, convertMechs: true));
            var expected = oldIntegrity + component.MaxIntegrity * 0.5f;
            Assert.That(component.Integrity.Float(), Is.EqualTo(expected.Float()).Within(0.01f));
            Assert.That(damage.GetPositiveDamage((mech, em.GetComponent<DamageableComponent>(mech))).GetTotal().Float(), Is.EqualTo((component.MaxIntegrity - expected).Float()).Within(0.01f));
            Assert.That(component.Broken, Is.False);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    [TestCase("ClockworkEnchantHeartEmp")]
    [TestCase("ClockworkEnchantHeartHeal")]
    [TestCase("ClockworkEnchantHeartStun")]
    public async Task EnchantedHeartPulseDoesNotConvertMechs(string enchantId)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid mech = default;
        await server.WaitPost(() =>
        {
            var cultist = em.SpawnEntity("MobHuman", map.GridCoords);
            server.System<ClockworkCultistSystem>().TryConvertCultist(cultist, giveConversionItem: false);
            mech = em.SpawnEntity("MechRipley", map.GridCoords);
            var heartUid = em.SpawnEntity("SunriseHeartOfRatvar", map.GridCoords);
            var heart = em.GetComponent<HeartOfRatvarComponent>(heartUid);
            heart.CurseDial = false;
            heart.NextPulse = TimeSpan.Zero;
            Assert.That(server.System<Content.Shared._Sunrise.ClockworkCult.ItemEnchant.ClockworkItemEnchantSystem>()
                .TryApplyEnchant(heartUid, enchantId, cultist), Is.True);
        });
        await pair.RunSeconds(0.2f);
        await server.WaitAssertion(() => Assert.That(em.HasComponent<ClockworkMechComponent>(mech), Is.False));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ClockworkMechArmorAddsResistanceAndPreservesHealing()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        await server.WaitPost(() =>
        {
            // Отдельная сущность изолирует модификатор от штатной брони модели меха.
            var mech = em.SpawnEntity(null, map.GridCoords);
            var clockwork = em.AddComponent<ClockworkMechComponent>(mech);
            var damage = new DamageSpecifier { DamageDict = { ["Blunt"] = 5, ["Piercing"] = 100, ["Heat"] = -5 } };
            var attempt = new DamageModifyEvent(damage);
            em.EventBus.RaiseLocalEvent(mech, attempt);
            Assert.That(attempt.Damage.DamageDict["Blunt"].Float(), Is.EqualTo(4.5f));
            Assert.That(attempt.Damage.DamageDict["Piercing"].Float(), Is.EqualTo(90f));
            Assert.That(attempt.Damage.DamageDict["Heat"].Float(), Is.EqualTo(-5f));
            clockwork.ResistanceBonus = 0.2f;
            var configured = new DamageModifyEvent(damage);
            em.EventBus.RaiseLocalEvent(mech, configured);
            Assert.That(configured.Damage.DamageDict["Piercing"].Float(), Is.EqualTo(80f));
            var penetrating = new DamageModifyEvent(damage, armorPenetration: 0.5f);
            em.EventBus.RaiseLocalEvent(mech, penetrating);
            Assert.That(penetrating.Damage.DamageDict["Piercing"].Float(), Is.EqualTo(90f));

            // Проверяем реальные сопротивления прототипа: десять пунктов добавляются к SteelMod, а не умножаются на него.
            var normalMech = em.SpawnEntity("MechRipley", map.GridCoords);
            var convertedMech = em.SpawnEntity("MechRipley", map.GridCoords);
            em.AddComponent<ClockworkMechComponent>(convertedMech);
            var damageSystem = server.System<DamageableSystem>();
            var hit = new DamageSpecifier { DamageDict = { ["Piercing"] = 100 } };
            var normalHit = damageSystem.ChangeDamage(normalMech, hit, ignoreVariance: true, ignoreGlobalModifiers: true);
            var convertedHit = damageSystem.ChangeDamage(convertedMech, hit, ignoreVariance: true, ignoreGlobalModifiers: true);
            // Последующие штатные модификаторы определяем по контрольному меху, сохраняя их действие.
            var nativeArmor = damageSystem.GetDamageModifierSet(normalMech);
            Assert.That(nativeArmor, Is.Not.Null);
            var nativeHit = DamageSpecifier.ApplyModifierSet(hit, nativeArmor).DamageDict["Piercing"].Float();
            var subsequentMultiplier = normalHit.DamageDict["Piercing"].Float() / nativeHit;
            Assert.That(normalHit.DamageDict["Piercing"].Float() - convertedHit.DamageDict["Piercing"].Float(),
                Is.EqualTo(10f * subsequentMultiplier).Within(0.01f));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ShardReconstructionSnapshotsEmpSettingsAndLeavesMechAndPilotUnchanged()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid cell = default;
        EntityUid protectedCell = default;
        EntityUid headset = default;
        EntityUid protectedHeadset = default;
        EntityUid mech = default;
        EntityUid pilot = default;
        float before = 0;
        await server.WaitPost(() =>
        {
            var user = em.SpawnEntity("MobHuman", map.GridCoords);
            Assert.That(server.System<ClockworkCultistSystem>().TryConvertCultist(user, giveConversionItem: false), Is.True);
            var enemy = em.SpawnEntity("MobHuman", map.GridCoords);
            var chaplain = em.SpawnEntity("MobHuman", map.GridCoords);
            em.EnsureComponent<BibleUserComponent>(chaplain);
            headset = em.SpawnEntity("ClothingHeadsetService", map.GridCoords);
            protectedHeadset = em.SpawnEntity("ClothingHeadsetService", map.GridCoords);
            var inventory = server.System<InventorySystem>();
            Assert.That(inventory.TryEquip(enemy, headset, "ears", force: true), Is.True);
            Assert.That(inventory.TryEquip(chaplain, protectedHeadset, "ears", force: true), Is.True);
            cell = em.SpawnEntity("PowerCellHigh", map.GridCoords);
            protectedCell = em.SpawnEntity("PowerCellHigh", map.GridCoords);
            var hands = server.System<Content.Shared.Hands.EntitySystems.SharedHandsSystem>();
            Assert.That(hands.TryPickupAnyHand(enemy, cell), Is.True);
            Assert.That(hands.TryPickupAnyHand(chaplain, protectedCell), Is.True);
            before = server.System<Content.Server.Power.EntitySystems.BatterySystem>().GetCharge(cell).Charge;
            mech = em.SpawnEntity("MechRipley", map.GridCoords);
            pilot = em.SpawnEntity("MobHuman", map.GridCoords);
            var vehicle = server.System<Content.Shared.Vehicle.Systems.VehicleSystem>();
            Assert.That(vehicle.TryEnter(mech, pilot), Is.True);
            Assert.That(vehicle.TryGetOperator(mech, out var entered), Is.True);
            Assert.That(entered!.Value.Owner, Is.EqualTo(pilot));
            var shard = em.SpawnEntity("SunriseStrangeShard", map.GridCoords);
            Assert.That(hands.TryPickupAnyHand(user, shard), Is.True);
            var enchant = server.System<Content.Shared._Sunrise.ClockworkCult.ItemEnchant.ClockworkItemEnchantSystem>();
            Assert.That(enchant.TryApplyEnchant(shard, "ClockworkEnchantShardReconstruct", user), Is.True);
            var settings = em.GetComponent<ClockworkShardComponent>(shard);
            settings.HumanoidEmpEnergy = 1000;
            settings.HumanoidEmpDuration = TimeSpan.FromSeconds(2);
            settings.HumanoidParalyzeDuration = TimeSpan.FromSeconds(2);
            var use = new Content.Shared.Interaction.Events.UseInHandEvent(user);
            em.EventBus.RaiseLocalEvent(shard, use);
            Assert.That(use.Handled, Is.True);
            var waves = em.EntityQueryEnumerator<ClockworkReconstructEffectComponent>();
            Assert.That(waves.MoveNext(out _, out var snapshot), Is.True);
            Assert.That(snapshot.HumanoidEmpEnergy, Is.EqualTo(1000));
            Assert.That(snapshot.HumanoidEmpDuration, Is.EqualTo(TimeSpan.FromSeconds(2)));
            Assert.That(snapshot.HumanoidParalyzeDuration, Is.EqualTo(TimeSpan.FromSeconds(2)));
            settings.HumanoidEmpEnergy = 1;
            settings.HumanoidEmpDuration = TimeSpan.FromSeconds(20);
        });
        await pair.RunSeconds(2.3f);
        await server.WaitAssertion(() =>
        {
            Assert.That(server.System<Content.Server.Power.EntitySystems.BatterySystem>().GetCharge(cell).Charge, Is.EqualTo(before - 1000).Within(0.01f));
            Assert.That(em.HasComponent<EmpDisabledComponent>(headset), Is.True);
            Assert.That(em.GetComponent<EmpDisabledComponent>(headset).DisabledUntil - server.ResolveDependency<IGameTiming>().CurTime,
                Is.InRange(TimeSpan.FromSeconds(1.5), TimeSpan.FromSeconds(2)));
            Assert.That(em.HasComponent<EmpDisabledComponent>(protectedHeadset), Is.False);
            Assert.That(em.HasComponent<ClockworkMechComponent>(mech), Is.False);
            Assert.That(server.System<Content.Shared.Vehicle.Systems.VehicleSystem>().TryGetOperator(mech, out var currentPilot), Is.True);
            Assert.That(currentPilot!.Value.Owner, Is.EqualTo(pilot));
            Assert.That(server.System<SharedContainerSystem>().IsEntityInContainer(pilot), Is.True);
        });
        await pair.RunSeconds(2.1f);
        await server.WaitAssertion(() => Assert.That(em.HasComponent<EmpDisabledComponent>(headset), Is.False));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task FinalWaveSnapshotsDurationsAndDamagesResistantTargetsOnce()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        await server.WaitPost(() =>
        {
            var ticker = server.System<GameTicker>();
            var ruleUid = ticker.AddGameRule(RulePrototype);
            ticker.StartGameRule(ruleUid);
            var profile = em.GetComponent<ClockworkCultRuleComponent>(ruleUid).ConversionProfile;
            profile.PetrifyMuteDuration = profile.PetrifyStunDuration = TimeSpan.FromSeconds(2);
            profile.ResistKnockdownDuration = TimeSpan.FromSeconds(2);
            profile.WaveResistDamage = new DamageSpecifier { DamageDict = { ["Heat"] = 7 } };
            var normal = em.SpawnEntity("MobHuman", map.GridCoords);
            var chaplain = em.SpawnEntity("MobHuman", map.GridCoords);
            em.EnsureComponent<BibleUserComponent>(chaplain);
            var shielded = em.SpawnEntity("MobHuman", map.GridCoords);
            em.EnsureComponent<Content.Shared.Mindshield.Components.MindShieldComponent>(shielded);
            var center = server.System<SharedTransformSystem>().GetWorldPosition(map.Grid);
            em.EventBus.RaiseEvent(EventSource.Local, new Content.Shared._Sunrise.WorldConversion.WorldConversionWaveStartedEvent(
                "ClockworkWorldConversion", map.MapId, center, 0, 4, 1, false));
            // Изменение правила после запуска не меняет выбранный профиль волны.
            profile.PetrifyMuteDuration = profile.PetrifyStunDuration = TimeSpan.FromSeconds(20);
            profile.WaveResistDamage.DamageDict["Heat"] = 70;
            void Advance()
            {
                em.EventBus.RaiseEvent(EventSource.Local, new Content.Shared._Sunrise.WorldConversion.WorldConversionWaveAdvancedEvent(
                    "ClockworkWorldConversion", map.MapId, center, 16, true,
                    new Content.Shared._Sunrise.WorldConversion.WorldConversionWorkBudget(100000, 100000)));
            }
            Advance();
            Assert.That(em.HasComponent<ClockworkBrassPetrifiedComponent>(normal), Is.True);
            var statuses = server.System<Content.Shared.StatusEffectNew.StatusEffectsSystem>();
            Assert.That(statuses.TryGetStatusEffect(normal, "StatusEffectMuted", out var mute), Is.True);
            Assert.That(em.GetComponent<Content.Shared.StatusEffectNew.Components.StatusEffectComponent>(mute!.Value).EndEffectTime
                - server.ResolveDependency<IGameTiming>().CurTime, Is.EqualTo(TimeSpan.FromSeconds(2)));
            foreach (var resistant in new[] { chaplain, shielded })
            {
                Assert.That(em.HasComponent<ClockworkBrassPetrifiedComponent>(resistant), Is.False);
                var damageable = server.System<DamageableSystem>();
                var damage = damageable.GetPositiveDamage((resistant, em.GetComponent<DamageableComponent>(resistant))).GetTotal();
                // Урон снимка равен 7, но применяется настроенный разброс с округлением FixedPoint2.
                Assert.That(damage.Float(), Is.InRange(
                    7f * (1f - damageable.NegativeVariance) - 0.01f,
                    7f * (1f + damageable.PositiveVariance) + 0.01f));
                Advance();
                Assert.That(server.System<DamageableSystem>().GetPositiveDamage((resistant, em.GetComponent<DamageableComponent>(resistant))).GetTotal(), Is.EqualTo(damage));
            }
            em.EventBus.RaiseEvent(EventSource.Local, new Content.Shared._Sunrise.WorldConversion.WorldConversionWaveStoppedEvent());
            em.DeleteEntity(ruleUid);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task InvalidArkDurationCannotChangeWorld()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        await server.WaitPost(() =>
        {
            var uid = server.EntMan.SpawnEntity("MobHuman", map.GridCoords);
            var heart = server.System<HeartOfRatvarSystem>();
            foreach (var invalid in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, 0f, -1f, float.MaxValue })
            {
                Assert.That(heart.TryRunTestArkSetup(uid, invalid, null, out _, out _), Is.False);
                Assert.That(heart.TryRunTestArkSetup(uid, null, invalid, out _, out _), Is.False);
            }
            Assert.That(server.System<ClockworkCultRuleSystem>().GetRule(), Is.Null);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ChargeDeductionReportsSuccessBeforeExhaustion()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var map = await pair.CreateTestMap();
        bool deducted = false;
        int remaining = 0;
        await server.WaitPost(() =>
        {
            var item = server.EntMan.SpawnEntity(null, map.GridCoords);
            var active = server.EntMan.AddComponent<ActiveItemEnchantComponent>(item);
            active.RemainingCharges = 3;
            deducted = server.System<ItemEnchantSystem>().DeductCharge((item, active));
            remaining = active.RemainingCharges;
        });
        await server.WaitAssertion(() =>
        {
            Assert.That(deducted, Is.True);
            Assert.That(remaining, Is.EqualTo(2));
        });
        await pair.CleanReturnAsync();
    }
}
