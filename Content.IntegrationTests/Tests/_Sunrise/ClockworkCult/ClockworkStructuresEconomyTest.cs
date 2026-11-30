using Content.Server._Sunrise.ClockworkCult;
using Content.Server._Sunrise.ClockworkCult.GameRule;
using Content.Server._Sunrise.ClockworkCult.Structures;
using Content.Server.Construction.Components;
using Content.Server.GameTicking;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.Disguise;
using Content.Shared.Body.Components;
using Content.Shared.Buckle;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Construction.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Interaction;
using Content.Shared.Mindshield.Components;
using Content.Shared.Power.Components;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Stacks;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.ClockworkCult;

[TestFixture]
public sealed class ClockworkStructuresEconomyTest
{
    private static readonly EntProtoId ClockworkGameRuleProtoId = "ClockworkCult";

    [TestPrototypes]
    private const string ConfigurationPrototypes = """
- type: entity
  id: SunriseTestConfiguredBeacon
  parent: SunriseHeraldsBeacon
  components:
  - type: HeraldsBeacon
    healAmount:
      types:
        Slash: 7
    animalHeal: 3
    borgBruteHeal: 2
    borgBurnHeal: 4
    bloodRestoreAmount: 6
    holyWaterReagent: Water
    tileConversionChance: 0
- type: entity
  id: SunriseTestConfiguredAltar
  parent: SunriseAltarCredence
  components:
  - type: ClockworkAltar
    conversionHealing:
      types:
        Slash: 7
    soulExtractionDamage:
      types:
        Heat: 3
    conversionParalyzeDuration: 2
    soulExtractionParalyzeDuration: 4
    convertThresholdSeconds: 1
    soulExtractThresholdSeconds: 3
""";

    [Test]
    public async Task BeaconUsesConfiguredHealingAndBloodRestore()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var damage = server.System<DamageableSystem>();
        var blood = server.System<Content.Shared.Body.Systems.BloodstreamSystem>();
        EntityUid human = default, animal = default, borg = default, beacon = default, ruleUid = default;
        float bloodBefore = 0;
        float BloodVolume()
        {
            var bloodstream = em.GetComponent<BloodstreamComponent>(human);
            if (!server.System<SharedSolutionContainerSystem>().TryGetSolution(human, bloodstream.BloodSolutionName, out _, out var solution))
                throw new InvalidOperationException("Test human has no blood solution.");
            return solution.GetTotalPrototypeQuantity("Blood").Float();
        }
        await server.WaitPost(() =>
        {
            var ticker = server.System<GameTicker>();
            ruleUid = ticker.AddGameRule(ClockworkGameRuleProtoId);
            ticker.StartGameRule(ruleUid);
            ClockworkWave4AMechanicsTest.AddStationArea(em, map.Grid);
            human = em.SpawnEntity("MobHuman", map.GridCoords);
            em.EnsureComponent<ClockworkCultistComponent>(human);
            animal = em.SpawnEntity("MobMouse", map.GridCoords);
            em.EnsureComponent<ClockworkAnimalComponent>(animal);
            borg = em.SpawnEntity("BorgChassisSelectable", map.GridCoords);
            em.EnsureComponent<ClockworkCultistComponent>(borg);
            beacon = em.SpawnEntity("SunriseTestConfiguredBeacon", map.GridCoords);
            em.GetComponent<HeraldsBeaconComponent>(beacon).NextPulse = TimeSpan.MaxValue;
        });
        await pair.RunTicksSync(2);
        await server.WaitPost(() =>
        {
            damage.TryChangeDamage(human, new DamageSpecifier { DamageDict = { ["Slash"] = 20, ["Blunt"] = 10 } }, ignoreResistances: true, ignoreVariance: true);
            damage.TryChangeDamage(animal, new DamageSpecifier { DamageDict = { ["Blunt"] = 10 } }, ignoreResistances: true, ignoreVariance: true);
            damage.TryChangeDamage(borg, new DamageSpecifier { DamageDict = { ["Blunt"] = 10, ["Heat"] = 10 } }, ignoreResistances: true, ignoreVariance: true);
            var bloodstream = em.GetComponent<BloodstreamComponent>(human);
            var solutions = server.System<SharedSolutionContainerSystem>();
            if (!solutions.TryGetSolution(human, bloodstream.BloodSolutionName, out var bloodSolution, out _))
                throw new InvalidOperationException("Test human has no blood solution.");
            solutions.TryAddReagent(bloodSolution!.Value, "Water", 7);
            solutions.TryAddReagent(bloodSolution.Value, "Holywater", 5);
            blood.TryModifyBloodLevel(human, -20);
            bloodBefore = BloodVolume();
            em.GetComponent<HeraldsBeaconComponent>(beacon).NextPulse = TimeSpan.Zero;
            server.System<HeraldsBeaconSystem>().Update(0);
            em.GetComponent<HeraldsBeaconComponent>(beacon).NextPulse = TimeSpan.MaxValue;
        });
        await server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(damage.GetPositiveDamage((human, em.GetComponent<DamageableComponent>(human))).DamageDict["Slash"].Float(), Is.EqualTo(13));
                Assert.That(damage.GetPositiveDamage((human, em.GetComponent<DamageableComponent>(human))).DamageDict["Blunt"].Float(), Is.EqualTo(10));
                Assert.That(damage.GetPositiveDamage((animal, em.GetComponent<DamageableComponent>(animal))).DamageDict["Blunt"].Float(), Is.EqualTo(7));
                Assert.That(damage.GetPositiveDamage((borg, em.GetComponent<DamageableComponent>(borg))).DamageDict["Blunt"].Float(), Is.EqualTo(8));
                Assert.That(damage.GetPositiveDamage((borg, em.GetComponent<DamageableComponent>(borg))).DamageDict["Heat"].Float(), Is.EqualTo(6));
                Assert.That(BloodVolume() - bloodBefore, Is.EqualTo(6).Within(0.001f));
                var bloodstream = em.GetComponent<BloodstreamComponent>(human);
                server.System<SharedSolutionContainerSystem>().TryGetSolution(human, bloodstream.BloodSolutionName, out _, out var solution);
                Assert.That(solution!.GetTotalPrototypeQuantity("Water").Float(), Is.Zero);
                Assert.That(solution.GetTotalPrototypeQuantity("Holywater").Float(), Is.EqualTo(5));
            });
        });
        await server.WaitPost(() =>
        {
            em.GetComponent<HeraldsBeaconComponent>(beacon).HealAmount = new DamageSpecifier();
            em.GetComponent<HeraldsBeaconComponent>(beacon).NextPulse = TimeSpan.Zero;
            server.System<HeraldsBeaconSystem>().Update(0);
            em.GetComponent<HeraldsBeaconComponent>(beacon).NextPulse = TimeSpan.MaxValue;
        });
        await server.WaitAssertion(() => Assert.That(damage.GetPositiveDamage((human, em.GetComponent<DamageableComponent>(human))).DamageDict["Slash"].Float(), Is.EqualTo(13)));
        await server.WaitPost(() =>
        {
            server.System<GameTicker>().EndGameRule(ruleUid);
            em.DeleteEntity(ruleUid);
        });
        await pair.CleanReturnAsync();
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task AltarUsesConfiguredRitualEffects(bool extraction)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var damage = server.System<DamageableSystem>();
        var timing = server.ResolveDependency<Robust.Shared.Timing.IGameTiming>();
        var statuses = server.System<Content.Shared.StatusEffectNew.StatusEffectsSystem>();
        EntityUid victim = default, altar = default, ruleUid = default;
        var config = server.ResolveDependency<Robust.Shared.Configuration.IConfigurationManager>();
        var originalPositiveVariance = config.GetCVar(Content.Shared._Sunrise.SunriseCCVars.SunriseCCVars.DamagePositiveVariance);
        var originalNegativeVariance = config.GetCVar(Content.Shared._Sunrise.SunriseCCVars.SunriseCCVars.DamageNegativeVariance);
        bool buckled = false;
        await server.WaitPost(() =>
        {
            var ticker = server.System<GameTicker>();
            ruleUid = ticker.AddGameRule(ClockworkGameRuleProtoId);
            ticker.StartGameRule(ruleUid);
            config.SetCVar(Content.Shared._Sunrise.SunriseCCVars.SunriseCCVars.DamagePositiveVariance, 0f);
            config.SetCVar(Content.Shared._Sunrise.SunriseCCVars.SunriseCCVars.DamageNegativeVariance, 0f);
            var cultist = em.SpawnEntity("MobHuman", map.GridCoords);
            em.EnsureComponent<ClockworkCultistComponent>(cultist);
            victim = em.SpawnEntity("MobHuman", map.GridCoords);
            if (extraction)
                em.EnsureComponent<MindShieldComponent>(victim);
            else
                damage.TryChangeDamage(victim, new DamageSpecifier { DamageDict = { ["Slash"] = 20, ["Blunt"] = 10 } },
                    ignoreResistances: true, ignoreVariance: true);
            altar = em.SpawnEntity("SunriseTestConfiguredAltar", map.GridCoords);
            em.GetComponent<ClockworkAltarComponent>(altar).NextSecond = TimeSpan.MaxValue;
            buckled = server.System<SharedBuckleSystem>().TryBuckle(victim, cultist, altar);
        });
        await pair.RunTicksSync(2);
        await server.WaitAssertion(() => Assert.That(buckled, Is.True));
        await server.WaitPost(() =>
        {
            em.GetComponent<ClockworkAltarComponent>(altar).NextSecond = TimeSpan.Zero;
            server.System<ClockworkAltarSystem>().Update(0);
            em.GetComponent<ClockworkAltarComponent>(altar).NextSecond = TimeSpan.MaxValue;
        });
        await server.WaitAssertion(() =>
        {
            var actual = damage.GetPositiveDamage((victim, em.GetComponent<DamageableComponent>(victim)));
            if (extraction)
            {
                Assert.That(actual.DamageDict["Heat"].Float(), Is.EqualTo(3));
                Assert.That(em.HasComponent<ClockworkCultistComponent>(victim), Is.False);
            }
            else
            {
                Assert.That(actual.DamageDict["Slash"].Float(), Is.EqualTo(13));
                Assert.That(actual.DamageDict["Blunt"].Float(), Is.EqualTo(10));
                Assert.That(em.HasComponent<ClockworkCultistComponent>(victim), Is.True);
            }
            Assert.That(statuses.TryGetTime(victim, Content.Shared.Stunnable.SharedStunSystem.StunId, out var time), Is.True);
            Assert.That((time.EndEffectTime - timing.CurTime)!.Value.TotalSeconds, Is.EqualTo(extraction ? 4 : 2).Within(0.01));
        });
        await pair.RunSeconds(extraction ? 4.2f : 2.2f);
        await server.WaitAssertion(() => Assert.That(em.HasComponent<Content.Shared.Stunnable.StunnedComponent>(victim), Is.False));
        await server.WaitPost(() =>
        {
            config.SetCVar(Content.Shared._Sunrise.SunriseCCVars.SunriseCCVars.DamagePositiveVariance, originalPositiveVariance);
            config.SetCVar(Content.Shared._Sunrise.SunriseCCVars.SunriseCCVars.DamageNegativeVariance, originalNegativeVariance);
            server.System<GameTicker>().EndGameRule(ruleUid);
            em.DeleteEntity(ruleUid);
        });
        await pair.CleanReturnAsync();
    }

    [TestCase(0f)]
    [TestCase(1f)]
    public async Task CogSiphonHandlesBatteryAndConfiguredWhoosh(float chargeFraction)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var batteries = server.System<SharedBatterySystem>();
        var timing = server.ResolveDependency<Robust.Shared.Timing.IGameTiming>();
        EntityUid apc = default;
        float chargeBefore = 0;
        TimeSpan firstWhoosh = default, secondWhoosh = default;
        await server.WaitPost(() =>
        {
            apc = em.SpawnEntity("APCBasic", map.GridCoords);
            var battery = em.GetComponent<BatteryComponent>(apc);
            em.GetComponent<ApcComponent>(apc).MainBreakerEnabled = true;
            batteries.SetCharge((apc, battery), battery.MaxCharge * chargeFraction);
            chargeBefore = batteries.GetCharge(apc).Charge;
            var cog = em.EnsureComponent<IntegrationCogApcComponent>(apc);
            cog.EnergyDrain = 17;
            cog.WhooshMinInterval = cog.WhooshMaxInterval = TimeSpan.FromSeconds(2);
            server.System<IntegrationCogSystem>().Update(0);
            firstWhoosh = cog.NextWhoosh - timing.CurTime;
            if (chargeFraction > 0)
            {
                cog.NextWhoosh = timing.CurTime;
                cog.NextPulse = TimeSpan.Zero;
                server.System<IntegrationCogSystem>().Update(0);
                secondWhoosh = cog.NextWhoosh - timing.CurTime;
            }
        });
        await server.WaitAssertion(() =>
        {
            Assert.That(batteries.GetCharge(apc).Charge, Is.EqualTo(chargeBefore - (chargeFraction > 0 ? 34 : 0)).Within(0.001));
            Assert.That(em.GetComponent<PowerNetworkBatteryComponent>(apc).CanCharge, Is.EqualTo(chargeFraction == 0));
            if (chargeFraction > 0)
            {
                Assert.That(firstWhoosh, Is.EqualTo(TimeSpan.FromSeconds(2)));
                Assert.That(secondWhoosh, Is.EqualTo(TimeSpan.FromSeconds(2)));
            }
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task BeaconAltarAndIntegrationCogTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var ticker = server.System<GameTicker>();
        var cultistSys = server.System<ClockworkCultistSystem>();
        var damageSys = server.System<DamageableSystem>();
        var solutionSys = server.System<SharedSolutionContainerSystem>();
        var xformSys = server.System<SharedTransformSystem>();
        var appearanceSys = server.System<SharedAppearanceSystem>();
        var disguiseSys = server.System<DisguiseSystem>();
        var buckleSys = server.System<SharedBuckleSystem>();
        var batterySys = server.System<SharedBatterySystem>();

        var map = await pair.CreateTestMap();
        var coords = map.GridCoords;

        ClockworkCultRuleComponent rule = default!;
        EntityUid ruleEnt = default;
        EntityUid cultist = default;
        EntityUid beacon = default;
        EntityUid scarab = default;
        EntityUid altar = default;
        EntityUid victimConvert = default;
        EntityUid victimExtract = default;
        EntityUid apc = default;

        // ===== 1. Herald's Beacon =====
        await server.WaitAssertion(() =>
        {
            ruleEnt = ticker.AddGameRule(ClockworkGameRuleProtoId);
            ticker.StartGameRule(ruleEnt);
            Assert.That(entMan.TryGetComponent(ruleEnt, out rule!), Is.True);

            cultist = entMan.SpawnEntity("MobHuman", coords);
            Assert.That(cultistSys.TryConvertCultist(cultist, giveConversionItem: false, rule: rule), Is.True);

            // Наносим урон и добавляем Holywater в кровоток культиста.
            var dmg = new DamageSpecifier();
            dmg.DamageDict["Blunt"] = 30;
            damageSys.TryChangeDamage(cultist, dmg, ignoreResistances: true);

            var bloodstream = entMan.GetComponent<BloodstreamComponent>(cultist);
            Assert.That(solutionSys.TryGetSolution(cultist, bloodstream.BloodSolutionName, out var bloodSoln, out var bloodSolution), Is.True);
            solutionSys.TryAddReagent(bloodSoln!.Value, "Holywater", 15);
            Assert.That(bloodSolution!.GetTotalPrototypeQuantity("Holywater").Float(), Is.GreaterThan(0f));

            // Создаём реального скарабея с неполным заводом.
            ClockworkWave4AMechanicsTest.AddStationArea(entMan, map.Grid);
            scarab = entMan.SpawnEntity("SunriseMobCogscarab", coords);
            var scarabComp = entMan.GetComponent<CogscarabComponent>(scarab);
            scarabComp.WindUpSeconds = 30f;

            beacon = entMan.SpawnEntity("SunriseHeraldsBeacon", coords);
            var beaconStructure = entMan.GetComponent<ClockworkStructureComponent>(beacon);
            Assert.That(beaconStructure.CanAnchorWithSlab, Is.False);
            Assert.That(
                appearanceSys.TryGetData<HeraldsBeaconVisualState>(beacon, HeraldsBeaconVisuals.State, out var onState),
                Is.True);
            Assert.That(onState, Is.EqualTo(HeraldsBeaconVisualState.On));
        });

        var powerBeforeBeacon = 0;
        await server.WaitAssertion(() => powerBeforeBeacon = rule.ClockworkPower);
        await pair.RunSeconds(2.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(rule.ClockworkPower, Is.GreaterThan(powerBeforeBeacon));

            var cultistDmg = entMan.GetComponent<DamageableComponent>(cultist);
            Assert.That(damageSys.GetPositiveDamage((cultist, cultistDmg)).GetTotal().Float(), Is.LessThan(30f));

            var bloodstream = entMan.GetComponent<BloodstreamComponent>(cultist);
            Assert.That(solutionSys.TryGetSolution(cultist, bloodstream.BloodSolutionName, out _, out var bloodSolution), Is.True);
            Assert.That(bloodSolution!.GetTotalPrototypeQuantity("Holywater").Float(), Is.EqualTo(0f));

            var scarabComp = entMan.GetComponent<CogscarabComponent>(scarab);
            Assert.That(scarabComp.WindUpSeconds, Is.GreaterThan(40f));

            // Открепляем Маяк -> визуал Off и генерация останавливается.
            xformSys.Unanchor(beacon, entMan.GetComponent<TransformComponent>(beacon));
            Assert.That(
                appearanceSys.TryGetData<HeraldsBeaconVisualState>(beacon, HeraldsBeaconVisuals.State, out var offState),
                Is.True);
            Assert.That(offState, Is.EqualTo(HeraldsBeaconVisualState.Off));
            powerBeforeBeacon = rule.ClockworkPower;
        });

        await pair.RunSeconds(2.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(rule.ClockworkPower, Is.EqualTo(powerBeforeBeacon));

            // Закрепляем обратно и маскируем -> генерация снова заблокирована.
            xformSys.AnchorEntity((beacon, entMan.GetComponent<TransformComponent>(beacon)));
            var disguisable = entMan.EnsureComponent<DisguisableComponent>(beacon);
            disguisable.DisguisePrototypes.Add("TableBrass");
            Assert.That(disguiseSys.TryDisguise((beacon, disguisable), "TableBrass"), Is.True);
            powerBeforeBeacon = rule.ClockworkPower;
        });

        await pair.RunSeconds(2.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(rule.ClockworkPower, Is.EqualTo(powerBeforeBeacon));
            entMan.DeleteEntity(beacon);
            entMan.DeleteEntity(scarab);
            entMan.DeleteEntity(cultist);
        });

        await pair.RunTicksSync(2);

        // ===== 2. Altar of Credence (2 фазы: конверсия живого 9с и извлечение души 17с без культиста на 2-й фазе) =====
        var powerBeforeAltarConvert = 0;
        EntityUid altarCultist = default;
        await server.WaitAssertion(() =>
        {
            // Отдельный культист для алтаря (чтобы не зависеть от случайной деконвертации святой водой в шаге 1).
            var cultistCoords = new EntityCoordinates(coords.EntityId, coords.Position + new System.Numerics.Vector2(0.5f, 0));
            altarCultist = entMan.SpawnEntity("MobHuman", cultistCoords);
            Assert.That(cultistSys.TryConvertCultist(altarCultist, giveConversionItem: false, rule: rule), Is.True);

            altar = entMan.SpawnEntity("SunriseAltarCredence", coords);
            victimConvert = entMan.SpawnEntity("MobHuman", coords);
            Assert.That(buckleSys.TryBuckle(victimConvert, altarCultist, altar), Is.True);
            powerBeforeAltarConvert = rule.ClockworkPower;
        });

        await pair.RunSeconds(10.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(cultistSys.IsCultist(victimConvert), Is.True);
            Assert.That(rule.ClockworkPower, Is.EqualTo(powerBeforeAltarConvert + 200));

            // 2-я фаза: цель с MindShield (неконвертируемая).
            victimExtract = entMan.SpawnEntity("MobHuman", coords);
            entMan.EnsureComponent<MindShieldComponent>(victimExtract);
            Assert.That(buckleSys.TryBuckle(victimExtract, altarCultist, altar), Is.True);
            powerBeforeAltarConvert = rule.ClockworkPower;
        });

        // Доводим до 2-й фазы (>= 9 сек) с культистом рядом.
        await pair.RunSeconds(10.0f);

        await server.WaitAssertion(() =>
        {
            var altarComp = entMan.GetComponent<ClockworkAltarComponent>(altar);
            Assert.That(altarComp.RitualSeconds, Is.GreaterThanOrEqualTo(altarComp.ConvertThresholdSeconds));

            // Уводим культистов далеко — 2-я фаза должна всё равно завершиться!
            xformSys.SetCoordinates(altarCultist, new EntityCoordinates(coords.EntityId, coords.Position + new System.Numerics.Vector2(10, 0)));
            xformSys.SetCoordinates(victimConvert, new EntityCoordinates(coords.EntityId, coords.Position + new System.Numerics.Vector2(10, 0)));
        });

        await pair.RunSeconds(9.0f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(victimExtract), Is.True);
            Assert.That(rule.ClockworkPower, Is.EqualTo(powerBeforeAltarConvert + 600));

            var vessels = 0;
            var vesselQuery = entMan.EntityQueryEnumerator<ClockworkSoulVesselComponent>();
            while (vesselQuery.MoveNext(out _, out _))
            {
                vessels++;
            }

            Assert.That(vessels, Is.GreaterThanOrEqualTo(1));
            entMan.QueueDeleteEntity(altar);
        });

        // ===== 3. IntegrationCog в APC (MainBreakerEnabled, CanCharge и дренаж батареи к ~25%) =====
        var powerBeforeCog = 0;
        var chargeBeforeCog = 0f;
        await server.WaitAssertion(() =>
        {
            apc = entMan.SpawnEntity("APCBasic", coords);
            var apcComp = entMan.GetComponent<ApcComponent>(apc);
            apcComp.MainBreakerEnabled = true;

            var battery = entMan.GetComponent<BatteryComponent>(apc);
            batterySys.SetCharge((apc, battery), battery.MaxCharge);
            chargeBeforeCog = batterySys.GetCharge(apc).Charge;

            entMan.EnsureComponent<IntegrationCogApcComponent>(apc);
            powerBeforeCog = rule.ClockworkPower;
        });

        await pair.RunSeconds(2.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(rule.ClockworkPower, Is.GreaterThan(powerBeforeCog));

            var battery = entMan.GetComponent<BatteryComponent>(apc);
            Assert.That(batterySys.GetCharge(apc).Charge, Is.LessThan(chargeBeforeCog));

            var netBattery = entMan.GetComponent<PowerNetworkBatteryComponent>(apc);
            Assert.That(netBattery.CanCharge, Is.False);

            // Опускаем заряд до <= 25% -> CanCharge должен снова включиться на следующем пульсе.
            batterySys.SetCharge((apc, battery), battery.MaxCharge * 0.2f);
        });

        await pair.RunSeconds(2.5f);

        await server.WaitAssertion(() =>
        {
            var netBattery = entMan.GetComponent<PowerNetworkBatteryComponent>(apc);
            Assert.That(netBattery.CanCharge, Is.True);

            // Выключаем рубильник APC -> сифон должен остановиться.
            var apcComp = entMan.GetComponent<ApcComponent>(apc);
            apcComp.MainBreakerEnabled = false;
            powerBeforeCog = rule.ClockworkPower;
        });

        await pair.RunSeconds(2.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(rule.ClockworkPower, Is.EqualTo(powerBeforeCog));
            entMan.DeleteEntity(ruleEnt);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task WallGearConstructionAndPinionShockCooldownTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var xformSys = server.System<SharedTransformSystem>();
        var stackSys = server.System<SharedStackSystem>();
        var damageSys = server.System<DamageableSystem>();
        var pinionSys = server.System<PinionDoorSystem>();
        var powerReceiverSys = server.System<PowerReceiverSystem>();

        var map = await pair.CreateTestMap();
        var coords = map.GridCoords;
        var coords2 = new EntityCoordinates(coords.EntityId, coords.Position + new System.Numerics.Vector2(2, 0));

        EntityUid builder = default;
        EntityUid anchoredGear = default;
        EntityUid unanchoredGear = default;
        EntityUid pinionDoor = default;
        EntityUid outsider = default;

        // ===== 1. WallGear constructionGraph (anchored -> WallClock, unanchored -> WallClockFalse) =====
        await server.WaitAssertion(() =>
        {
            builder = entMan.SpawnEntity("MobHuman", coords);

            anchoredGear = entMan.SpawnEntity("SunriseWallGear", coords);
            Assert.That(entMan.HasComponent<AnchorableComponent>(anchoredGear), Is.True);
            Assert.That(entMan.TryGetComponent<ConstructionComponent>(anchoredGear, out var gearConstruction), Is.True);
            Assert.That(gearConstruction!.Graph, Is.EqualTo("SunriseWallGear"));
            Assert.That(gearConstruction.Node, Is.EqualTo("gear"));

            var brassForWall = entMan.SpawnEntity("SheetBrass1", coords);
            stackSys.SetCount((brassForWall, entMan.GetComponent<StackComponent>(brassForWall)), 2);

            var buildWallEvent = new InteractUsingEvent(builder, brassForWall, anchoredGear, coords);
            entMan.EventBus.RaiseLocalEvent(anchoredGear, buildWallEvent);
            Assert.That(buildWallEvent.Handled, Is.True);
        });

        await pair.RunSeconds(2.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(anchoredGear), Is.True);

            var foundWallClock = false;
            var lookupSys = server.System<EntityLookupSystem>();
            foreach (var ent in lookupSys.GetEntitiesInRange(coords, 1.5f))
            {
                if (entMan.GetComponent<MetaDataComponent>(ent).EntityPrototype?.ID == "WallClock")
                {
                    foundWallClock = true;
                    break;
                }
            }

            Assert.That(foundWallClock, Is.True);

            // Теперь не закреплённая шестерня -> WallClockFalse.
            xformSys.SetCoordinates(builder, coords2);
            unanchoredGear = entMan.SpawnEntity("SunriseWallGear", coords2);
            xformSys.Unanchor(unanchoredGear, entMan.GetComponent<TransformComponent>(unanchoredGear));

            var brassForFalseWall = entMan.SpawnEntity("SheetBrass1", coords2);
            stackSys.SetCount((brassForFalseWall, entMan.GetComponent<StackComponent>(brassForFalseWall)), 2);

            var buildFalseWallEvent = new InteractUsingEvent(builder, brassForFalseWall, unanchoredGear, coords2);
            entMan.EventBus.RaiseLocalEvent(unanchoredGear, buildFalseWallEvent);
            Assert.That(buildFalseWallEvent.Handled, Is.True);
        });

        await pair.RunSeconds(2.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(unanchoredGear), Is.True);

            var foundWallClockFalse = false;
            var lookupSys = server.System<EntityLookupSystem>();
            foreach (var ent in lookupSys.GetEntitiesInRange(coords2, 1.5f))
            {
                if (entMan.GetComponent<MetaDataComponent>(ent).EntityPrototype?.ID == "WallClockFalse")
                {
                    foundWallClockFalse = true;
                    break;
                }
            }

            Assert.That(foundWallClockFalse, Is.True);

            // ===== 2. PinionAirlock: защита от станлока (кулдаун шока) =====
            var doorCoords = new EntityCoordinates(coords.EntityId, coords.Position + new System.Numerics.Vector2(4, 0));
            pinionDoor = entMan.SpawnEntity("PinionAirlock", doorCoords);
            powerReceiverSys.SetNeedsPower(pinionDoor, false);
            outsider = entMan.SpawnEntity("MobHuman", doorCoords);
        });

        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(powerReceiverSys.IsPowered(pinionDoor), Is.True);
            var doorComp = entMan.GetComponent<PinionDoorComponent>(pinionDoor);
            var outsiderDmg = entMan.GetComponent<DamageableComponent>(outsider);

            // Первый удар током проходит.
            Assert.That(pinionSys.Process((pinionDoor, doorComp), outsider), Is.False);
            var dmgAfterFirst = damageSys.GetPositiveDamage((outsider, outsiderDmg)).GetTotal().Float();
            Assert.That(dmgAfterFirst, Is.GreaterThan(0f));

            // Повторный клик в пределах ShockCooldown не должен добавлять урон.
            Assert.That(pinionSys.Process((pinionDoor, doorComp), outsider), Is.False);
            Assert.That(damageSys.GetPositiveDamage((outsider, outsiderDmg)).GetTotal().Float(), Is.EqualTo(dmgAfterFirst));
        });

        await pair.RunSeconds(2.7f);

        await server.WaitAssertion(() =>
        {
            var doorComp = entMan.GetComponent<PinionDoorComponent>(pinionDoor);
            var outsiderDmg = entMan.GetComponent<DamageableComponent>(outsider);
            var dmgBeforeSecond = damageSys.GetPositiveDamage((outsider, outsiderDmg)).GetTotal().Float();

            // После истечения кулдауна шок снова срабатывает.
            Assert.That(pinionSys.Process((pinionDoor, doorComp), outsider), Is.False);
            Assert.That(damageSys.GetPositiveDamage((outsider, outsiderDmg)).GetTotal().Float(), Is.GreaterThan(dmgBeforeSecond));
        });

        await pair.CleanReturnAsync();
    }
}
