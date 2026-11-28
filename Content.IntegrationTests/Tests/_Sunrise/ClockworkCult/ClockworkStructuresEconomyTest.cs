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
