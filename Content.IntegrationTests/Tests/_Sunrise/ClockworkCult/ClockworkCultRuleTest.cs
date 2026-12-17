using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Server._Sunrise.ClockworkCult;
using Content.Server._Sunrise.ClockworkCult.GameRule;
using Content.Server._Sunrise.ClockworkCult.Heart;
using Content.Server._Sunrise.ClockworkCult.Structures;
using Content.Server._Sunrise.Storyteller.Components;
using Content.Server.Antag;
using Content.Server.Antag.Components;
using Content.Server.GameTicking;
using Content.Server.GameTicking.Presets;
using Content.Server.Station.Systems;
using Content.Server.Zombies;
using Content.Shared._Sunrise.Bible;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.CollectiveMind;
using Content.Shared._Sunrise.FactionEquipment.Components;
using Content.Shared._Sunrise.FactionWorkshop;
using Content.Shared.Antag;
using Content.Shared.Bible.Components;
using Content.Shared.Body;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.Components.SolutionManager;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.EntityEffects;
using Content.Shared.GameTicking.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Implants;
using Content.Shared.Inventory;
using Content.Shared.Maps;
using Content.Shared.NPC.Prototypes;
using Content.Shared.NPC.Systems;
using Content.Shared.Roles;
using Content.Shared.Speech.Components;
using Content.Shared.Station;
using Content.Shared.Station.Components;
using Content.Shared.Storage;
using Content.Shared.Warps;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._Sunrise.ClockworkCult;

[TestFixture]
public sealed class ClockworkCultRuleTest
{
    private static readonly EntProtoId ClockworkGameRuleProtoId = "ClockworkCult";
    private static readonly ProtoId<AntagSpecifierPrototype> ClockworkCultistSpecifier = "SunriseClockworkCultist";
    private static readonly ProtoId<NpcFactionPrototype> ClockworkNpcFaction = "ClockworkCult";
    private static readonly ProtoId<NpcFactionPrototype> NanoTrasenNpcFaction = "NanoTrasen";
    private static readonly ProtoId<SunriseFactionPrototype> ClockworkWorkshopFaction = "Clockwork";
    private static readonly ProtoId<CollectiveMindPrototype> ClockworkCollectiveMind = "ClockworkCult";

    /// <summary>
    /// Проверяет стартовый набор, иммунитеты, конверсию, деконверсию (Библия, святая вода, имплант) и сохранность каналов CollectiveMind.
    /// </summary>
    [Test]
    public async Task ConversionDeconversionAndStartingGearTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var ticker = server.System<GameTicker>();
        var cultistSys = server.System<ClockworkCultistSystem>();
        var factionSys = server.System<NpcFactionSystem>();
        var implantSys = server.System<SharedSubdermalImplantSystem>();
        var handsSys = server.System<SharedHandsSystem>();
        var prayerSys = server.System<SunriseBiblePrayerSystem>();
        var inventory = server.System<InventorySystem>();
        var minds = server.System<SharedCollectiveMindSystem>();
        var solutions = server.System<SharedSolutionContainerSystem>();
        var body = server.System<BodySystem>();
        var map = await pair.CreateTestMap();
        var coords = map.GridCoords;
        var zombieMap = await pair.CreateTestMap();
        var zombieCoords = zombieMap.GridCoords;

        EntityUid ruleUid = default;
        EntityUid victimBibleBlessing = default, victimBibleMelee = default, victimHolyWater = default, victimMindShield = default;
        EntityUid robe = default, zombie = default;

        await server.WaitAssertion(() =>
        {
            ruleUid = ticker.AddGameRule(ClockworkGameRuleProtoId);
            ticker.StartGameRule(ruleUid);

            // Стартовый набор культиста в рюкзаке не дублирует плиту.
            var starter = em.SpawnEntity("MobHuman", coords);
            var mindSystem = server.System<SharedMindSystem>();
            var starterMind = mindSystem.CreateMind(null, "Starter");
            mindSystem.TransferTo(starterMind, starter);
            var backpack = em.SpawnEntity("ClothingBackpack", coords);
            Assert.That(inventory.TryEquip(starter, backpack, "back", silent: true, force: true), Is.True);
            var specifier = server.ProtoMan.Index(ClockworkCultistSpecifier);
            foreach (var job in new[] { "ChiefEngineer", "ChiefMedicalOfficer", "ResearchDirector", "Quartermaster", "Lawyer", "SecurityOfficer" })
                Assert.That(specifier.JobBlacklist!.Any(id => id.Id == job), Is.True, job);
            server.System<SharedStationSpawningSystem>().EquipStartingGear(starter, specifier.StartingGear);
            var selected = new AfterAntagEntitySelectedEvent(null, starter,
                (ruleUid, em.GetComponent<AntagSelectionComponent>(ruleUid)), specifier);
            em.EventBus.RaiseLocalEvent(ruleUid, ref selected);
            var starterRule = em.GetComponent<ClockworkCultRuleComponent>(ruleUid);
            Assert.That(starterRule.CountedMinds, Does.Contain(starterMind.Owner));
            Assert.That(cultistSys.RewardConversion(starterMind.Owner, starterRule), Is.False);
            Assert.That(starterRule.ClockworkPower, Is.Zero);

            var contents = em.GetComponent<StorageComponent>(backpack).Container.ContainedEntities;
            Assert.That(em.HasComponent<ClockworkCultistComponent>(starter), Is.True);
            Assert.That(contents, Has.Count.EqualTo(2));
            Assert.That(contents.Any(i => em.GetComponent<MetaDataComponent>(i).EntityPrototype?.ID == "SunriseClockworkSlab"), Is.True);
            Assert.That(contents.Any(i => em.GetComponent<MetaDataComponent>(i).EntityPrototype?.ID == "SheetBrass10"), Is.True);
            foreach (var item in contents)
                Assert.That(handsSys.IsHolding(starter, item), Is.False);

            // Иммунитеты к конверсии.
            var shieldedMob = em.SpawnEntity("MobHuman", coords);
            implantSys.AddImplant(shieldedMob, "MindShieldImplant");
            Assert.That(cultistSys.CanConvertToClockwork(shieldedMob), Is.False);
            Assert.That(cultistSys.TryConvertCultist(shieldedMob, giveConversionItem: false), Is.False);

            var chaplain = em.SpawnEntity("MobHuman", coords);
            em.EnsureComponent<BibleUserComponent>(chaplain);
            Assert.That(cultistSys.CanConvertToClockwork(chaplain), Is.False);
            Assert.That(cultistSys.TryConvertCultist(chaplain, giveConversionItem: false), Is.False);

            var bible = em.SpawnEntity("Bible", coords);
            Assert.That(handsSys.TryPickupAnyHand(chaplain, bible), Is.True);
            var bibleComp = em.GetComponent<BibleComponent>(bible);

            var normalHuman = em.SpawnEntity("MobHuman", coords);
            Assert.That(prayerSys.CanStartPrayer((bible, bibleComp), chaplain, normalHuman), Is.True);

            victimBibleBlessing = em.SpawnEntity("MobHuman", coords);
            victimBibleMelee = em.SpawnEntity("MobHuman", coords);
            victimHolyWater = em.SpawnEntity("MobHuman", coords);
            victimMindShield = em.SpawnEntity("MobHuman", coords);

            foreach (var victim in new[] { victimBibleBlessing, victimBibleMelee, victimHolyWater, victimMindShield })
            {
                Assert.That(cultistSys.TryConvertCultist(victim, giveConversionItem: false), Is.True);
                Assert.That(em.TryGetComponent<ClockworkCultistComponent>(victim, out var cultist), Is.True);
                Assert.That(cultist!.StudyVeilAction, Is.Not.Null);
                Assert.That(cultist.PrepareMagicAction, Is.Not.Null);
                Assert.That(factionSys.IsMember(victim, ClockworkNpcFaction), Is.True);
                Assert.That(factionSys.IsMember(victim, NanoTrasenNpcFaction), Is.False);
                Assert.That(em.GetComponent<CollectiveMindComponent>(victim).Minds, Does.Contain(ClockworkCollectiveMind));
                Assert.That(em.HasComponent<RatvarianLanguageComponent>(victim), Is.False);

                var revealed = em.EnsureComponent<ClockworkRevealedComponent>(victim);
                revealed.PowerRevealed = true;
                revealed.CrewRevealed = true;
            }

            // Сохраняем сторонний канал CollectiveMind на одной из жертв.
            foreach (var wearer in new[] { victimBibleBlessing, victimMindShield })
            {
                var armor = em.SpawnEntity("SunriseClockworkCuirass", coords);
                Assert.That(inventory.TryEquip(wearer, armor, "outerClothing", force: true), Is.True);
                Assert.That(server.System<Content.Shared._Sunrise.ClockworkCult.ItemEnchant.ClockworkItemEnchantSystem>()
                    .TryApplyEnchant(armor, "ClockworkEnchantArmorHarden", wearer), Is.True);
            }
            minds.AddMind(victimMindShield, "FleshCult");

            // Удар Библией не деконвертирует.
            var meleeEv = new MeleeHitEvent(new List<EntityUid> { victimBibleMelee }, chaplain, bible, new(), null);
            em.EventBus.RaiseLocalEvent(bible, meleeEv);
            Assert.That(em.HasComponent<ClockworkCultistComponent>(victimBibleMelee), Is.True);

            // Молитва Библией запускает DoAfter.
            Assert.That(prayerSys.TryStartPrayer((bible, bibleComp), chaplain, victimBibleBlessing, TimeSpan.FromSeconds(0.3)), Is.True);

            // Святая вода: симптомы до деконверсии, затем деконверсия, очистка растворов и снятие робы.
            robe = em.SpawnEntity("SunriseClockworkRobe", coords);
            Assert.That(inventory.TryEquip(victimHolyWater, victimHolyWater, robe, "outerClothing", silent: true, force: true), Is.True);
            var blood = em.GetComponent<BloodstreamComponent>(victimHolyWater);
            solutions.TryGetSolution(victimHolyWater, blood.BloodSolutionName, out var bloodSol, out _);
            solutions.TryAddReagent(bloodSol!.Value, "Holywater", 20);
            foreach (var organ in body.EnumerateOrgans<SolutionManagerComponent>(victimHolyWater))
            {
                foreach (var (_, organSol) in solutions.EnumerateSolutions((organ.Owner, organ.Comp2)))
                    solutions.TryAddReagent(organSol, "Holywater", 20);
            }

            var holyComp = em.GetComponent<ClockworkCultistComponent>(victimHolyWater);
            var now = server.ResolveDependency<IGameTiming>().CurTime;
            var hwEffect = new ClockworkHolyWater { SpeechChance = 1, DeconvertChance = 1 };
            var effects = server.System<SharedEntityEffectsSystem>();

            effects.ApplyEffect(victimHolyWater, hwEffect);
            Assert.That(holyComp.HolyWaterSymptoms, Is.False);
            holyComp.HolyWaterExposureSeconds = 59;
            holyComp.LastHolyWaterExposure = now - TimeSpan.FromSeconds(1);
            effects.ApplyEffect(victimHolyWater, hwEffect);
            Assert.That(holyComp.HolyWaterSymptoms, Is.True);
            var status = server.System<Content.Shared.StatusEffectNew.StatusEffectsSystem>();
            Assert.That(status.TryGetStatusEffect(victimHolyWater, "StatusEffectRatvarianLanguage", out _), Is.True);
            Assert.That(status.TryGetStatusEffect(victimHolyWater, Content.Shared.Stunnable.SharedStunSystem.StunId, out _), Is.False);
            effects.ApplyEffect(victimHolyWater, hwEffect);
            Assert.That(holyComp.HolyWaterExposureSeconds, Is.EqualTo(60));
            Assert.That(em.HasComponent<ClockworkCultistComponent>(victimHolyWater), Is.True);

            holyComp.HolyWaterExposureSeconds = 149;
            holyComp.LastHolyWaterExposure = now - TimeSpan.FromSeconds(1);
            effects.ApplyEffect(victimHolyWater, hwEffect);

            // Имплант MindShield.
            implantSys.AddImplant(victimMindShield, "MindShieldImplant");

            // Проверяем замену каналов на другой карте, чтобы ИИ зомби не прервал молитву.
            zombie = em.SpawnEntity("MobHuman", zombieCoords);
            minds.SetMinds(zombie, ["BloodCult", "FleshCult"]);
            server.System<ZombieSystem>().ZombifyEntity(zombie);
        });

        await pair.RunSeconds(0.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<ClockworkCultistComponent>(victimBibleMelee), Is.True);

            foreach (var victim in new[] { victimBibleBlessing, victimHolyWater, victimMindShield })
            {
                Assert.That(em.HasComponent<ClockworkCultistComponent>(victim), Is.False);
                Assert.That(em.HasComponent<ClockworkRevealedComponent>(victim), Is.False);
                Assert.That(inventory.TryGetSlotEntity(victim, "outerClothing", out _), Is.False);
                Assert.That(em.HasComponent<FactionMemberComponent>(victim), Is.False);
                Assert.That(factionSys.IsMember(victim, ClockworkNpcFaction), Is.False);
                Assert.That(factionSys.IsMember(victim, NanoTrasenNpcFaction), Is.True);
            }

            Assert.That(em.HasComponent<CollectiveMindComponent>(victimBibleBlessing), Is.False);
            Assert.That(em.HasComponent<CollectiveMindComponent>(victimHolyWater), Is.False);
            Assert.That(em.GetComponent<CollectiveMindComponent>(victimMindShield).Minds.Select(m => m.Id),
                Is.EqualTo(new[] { "FleshCult" }));
            Assert.That(em.GetComponent<CollectiveMindComponent>(zombie).Minds.Select(m => m.Id),
                Is.EqualTo(new[] { "Zombie" }));

            // Святая вода очищена из крови и органов, роба снята.
            Assert.That(server.System<SharedContainerSystem>().IsEntityInContainer(robe), Is.False);
            var blood = em.GetComponent<BloodstreamComponent>(victimHolyWater);
            solutions.TryGetSolution(victimHolyWater, blood.BloodSolutionName, out _, out var bloodContents);
            Assert.That(bloodContents!.GetTotalPrototypeQuantity("Holywater").Float(), Is.Zero);
            foreach (var organ in body.EnumerateOrgans<SolutionManagerComponent>(victimHolyWater))
            {
                foreach (var (_, organSol) in solutions.EnumerateSolutions((organ.Owner, organ.Comp2)))
                    Assert.That(organSol.Comp.Solution.GetTotalPrototypeQuantity("Holywater").Float(), Is.Zero);
            }

            em.DeleteEntity(map.MapUid);
            em.DeleteEntity(zombieMap.MapUid);
            em.DeleteEntity(ruleUid);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task StartingSlotsAndCrewGoals()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var ticker = server.System<GameTicker>();
        var selector = server.System<AntagSelectionSystem>();
        var rules = server.System<ClockworkCultRuleSystem>();
        var minds = server.System<SharedMindSystem>();
        var cultists = server.System<ClockworkCultistSystem>();
        var map = await pair.CreateTestMap();
        EntityUid uid = default;
        ClockworkCultRuleComponent rule = default!;

        EntityUid SpawnWithMind(string prototype)
        {
            var body = em.SpawnEntity(prototype, map.GridCoords);
            minds.TransferTo(minds.CreateMind(null, prototype), body);
            return body;
        }

        await server.WaitAssertion(() =>
        {
            uid = ticker.AddGameRule(ClockworkGameRuleProtoId);
            var selection = em.GetComponent<AntagSelectionComponent>(uid);
            var preset = server.ProtoMan.Index<GamePresetPrototype>(ClockworkGameRuleProtoId.Id);
            Assert.That(preset.MinPlayers, Is.EqualTo(30));
            Assert.That(em.GetComponent<GameRuleComponent>(uid).MinPlayers, Is.EqualTo(30));
            Assert.That(selection.LateJoinAdditional, Is.False);
            foreach (var (players, slots) in new[]
                     {
                         (20, 0), (29, 0), (30, 4), (40, 4), (49, 4), (50, 5), (60, 5),
                         (69, 5), (70, 6), (90, 7), (110, 8),
                     })
            {
                Assert.That(selector.GetTotalAntagCount((uid, selection), players), Is.EqualTo(slots), $"Онлайн {players}");
            }

            // Имитируем завершение спавна до начала проверки целей.
            var first = SpawnWithMind("MobHuman");
            for (var i = 1; i < 10; i++)
            {
                SpawnWithMind("MobHuman");
            }
            ticker.StartGameRule(uid);
            rule = em.GetComponent<ClockworkCultRuleComponent>(uid);
            rules.InitializeGoals(rule);
            Assert.That(rule.PowerGoal, Is.EqualTo(380));
            Assert.That(rule.CultistsGoal, Is.EqualTo(2));
            Assert.That(rule.BeaconGoal, Is.EqualTo(3));
            Assert.That((rule.RefreshGoalsAt - server.Timing.CurTime).TotalSeconds, Is.EqualTo(120).Within(0.1));

            Assert.That(cultists.TryConvertCultist(first, giveConversionItem: false, rule: rule), Is.True);
            var marauder = SpawnWithMind("SunriseMobClockworkMarauder");
            em.SpawnEntity("SunriseMobClockworkMarauder", map.GridCoords);
            foreach (var prototype in new[] { "SunriseSoulVessel", "BorgChassisGeneric", "StationAiBrain", "SunriseMobCogscarab" })
            {
                var excluded = SpawnWithMind(prototype);
                em.EnsureComponent<ClockworkCultistComponent>(excluded);
            }

            Assert.That(rules.CountCrew(), Is.EqualTo(new ClockworkCrewCount(11, 2)));
            var dead = SpawnWithMind("MobHuman");
            server.System<MobStateSystem>().ChangeMobState(dead, MobState.Dead);
            Assert.That(rules.CountCrew().CultistPercent, Is.EqualTo(18));
            Assert.That(minds.TryGetMind(marauder, out var mind, out _), Is.True);
            minds.TransferTo(mind, em.SpawnEntity("MobHuman", map.GridCoords));
            Assert.That(rules.CountCrew(), Is.EqualTo(new ClockworkCrewCount(11, 1)));

            for (var i = 11; i < 60; i++)
            {
                SpawnWithMind("MobHuman");
            }
            rules.CheckStageProgression(rule);
            Assert.That(rule.CultistGoalReached, Is.False);
            Assert.That(rule.PowerGoal, Is.EqualTo(380));
            Assert.That(rule.RevealCrewThreshold, Is.EqualTo(21));
            Assert.That(rule.GoalsRefreshed, Is.False);
            rule.RefreshGoalsAt = server.Timing.CurTime;
        });

        await pair.RunTicksSync(2);
        await server.WaitAssertion(() =>
        {
            Assert.That(rule.GoalsRefreshed, Is.True);
            Assert.That(rule.CultistsGoal, Is.EqualTo(6));
            Assert.That(rule.BeaconGoal, Is.EqualTo(6));
            Assert.That(rule.PowerGoal, Is.EqualTo(1680));
            for (var i = 60; i < 70; i++)
            {
                SpawnWithMind("MobHuman");
            }
            rules.InitializeGoals(rule);
            rules.CheckStageProgression(rule);
            Assert.That(rule.PowerGoal, Is.EqualTo(1680));
            Assert.That(rule.RevealCrewThreshold, Is.EqualTo(18));
            Assert.That(rule.CrewRevealed, Is.False);
            rules.ForceCrewReveal(rule);
            Assert.That(rule.CrewRevealed, Is.True);
            Assert.That(rule.CrewVisualApplied, Is.False);
            Assert.That(rule.CrewRevealVisualTime, Is.EqualTo(server.Timing.CurTime + rule.RevealVisualDelay));
            em.DeleteEntity(uid);
            em.DeleteEntity(map.MapUid);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Проверяет «липкость» выполненных целей, раздельное раскрытие Power/Crew Reveal и его наследование.
    /// </summary>
    [Test]
    public async Task StageProgressionAndRevealTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var ticker = server.System<GameTicker>();
        var ruleSys = server.System<ClockworkCultRuleSystem>();
        var cultistSys = server.System<ClockworkCultistSystem>();
        var minds = server.System<SharedMindSystem>();
        var map = await pair.CreateTestMap();
        var coords = map.GridCoords;

        EntityUid mob1 = default, mob2 = default, ruleEnt = default, beacon = default;
        ClockworkCultRuleComponent rule = default!;

        await server.WaitAssertion(() =>
        {
            ruleEnt = ticker.AddGameRule(ClockworkGameRuleProtoId);
            ticker.StartGameRule(ruleEnt);
            Assert.That(em.TryGetComponent(ruleEnt, out rule!), Is.True);
            ruleSys.InitializeGoals(rule);
            Assert.That(rule.WorkshopFactionId, Is.EqualTo(ClockworkWorkshopFaction));
            Assert.That(rule.ClockworkFactionId, Is.EqualTo(ClockworkNpcFaction));

            // Проверка сохранения достигнутых целей после траты силы/потери маяка.
            var station = em.SpawnEntity(null, map.MapCoords);
            em.AddComponent<StationDataComponent>(station);
            server.System<StationSystem>().AddGridToStation(station, map.Grid);
            beacon = em.SpawnEntity("SunriseHeraldsBeacon", coords);

            rule.Stage = ClockworkCultStage.DemandsPower;
            rule.RevealVisualDelay = TimeSpan.FromSeconds(0.15);
            rule.PowerGoal = 100;
            rule.BeaconGoal = 1;
            rule.CultistsGoal = 2;
            rule.RevealPowerThreshold = 67;
            ruleSys.AdjustClockworkPower(100, rule);
            Assert.That(rule.PowerRevealed, Is.True);
            Assert.That(rule.PowerGoalReached, Is.True);
            Assert.That(rule.ClockworkPower, Is.EqualTo(40));
            Assert.That(rule.BeaconGoalReached, Is.True);

            ruleSys.AdjustClockworkPower(20, rule);
            Assert.That(rule.ClockworkPower, Is.EqualTo(60));
            ruleSys.RecalculateGoals(rule);
            Assert.That(rule.RevealPowerThreshold, Is.EqualTo(67));
            Assert.That(rule.PowerGoal, Is.EqualTo(100));
            Assert.That(rule.BeaconGoal, Is.EqualTo(1));
            Assert.That(rule.ClockworkPower, Is.EqualTo(60));
            em.DeleteEntity(beacon);
            rule.CultistsGoal = 1;
            mob1 = em.SpawnEntity("MobHuman", coords);
            Assert.That(ruleSys.GetAliveCultistsCount(), Is.Zero);
            minds.TransferTo(minds.CreateMind(null, "Первый"), mob1);
            Assert.That(cultistSys.TryConvertCultist(mob1, giveConversionItem: false, rule: rule), Is.True);
            ruleSys.CheckStageProgression(rule);
            Assert.That(rule.Stage, Is.EqualTo(ClockworkCultStage.NeedHeart));
            Assert.That(rule.ClockworkPower, Is.EqualTo(60));
            rule.ClockworkPower = 0;

            // Раздельное раскрытие с коротким таймером (сбрасываем если сработал на этапе DemandsPower).
            rule.PowerRevealed = false;
            rule.PowerVisualApplied = false;
            rule.PowerRevealVisualTime = null;
            rule.CrewRevealed = false;
            rule.CrewVisualApplied = false;
            rule.CrewRevealVisualTime = null;
            em.RemoveComponent<ClockworkRevealedComponent>(mob1);
            rule.PowerGoal = 300;
            rule.RevealPowerThreshold = 201;
            rule.MinRevealCrewThreshold = 2;

            ruleSys.AdjustClockworkPower(210, rule);
            Assert.That(rule.PowerRevealed, Is.True);
            Assert.That(rule.PowerVisualApplied, Is.False);
            Assert.That(rule.CrewRevealed, Is.False);
            Assert.That(em.HasComponent<ClockworkRevealedComponent>(mob1), Is.False);
        });

        await pair.RunSeconds(2.2f);

        await server.WaitAssertion(() =>
        {
            Assert.That(rule.PowerVisualApplied, Is.True);
            Assert.That(rule.CrewVisualApplied, Is.False);
            var revealed1 = em.GetComponent<ClockworkRevealedComponent>(mob1);
            Assert.That(revealed1.PowerRevealed, Is.True);
            Assert.That(revealed1.CrewRevealed, Is.False);

            mob2 = em.SpawnEntity("MobHuman", coords);
            minds.TransferTo(minds.CreateMind(null, "Второй"), mob2);
            Assert.That(cultistSys.TryConvertCultist(mob2, giveConversionItem: false, rule: rule), Is.True);
            Assert.That(rule.CrewRevealed, Is.True);

            // Новый культист сразу получает уже применённый Power Reveal.
            var revealed2 = em.GetComponent<ClockworkRevealedComponent>(mob2);
            Assert.That(revealed2.PowerRevealed, Is.True);
            Assert.That(revealed2.CrewRevealed, Is.False);
        });

        await pair.RunSeconds(2.2f);

        await server.WaitAssertion(() =>
        {
            Assert.That(rule.CrewVisualApplied, Is.True);
            Assert.That(em.GetComponent<ClockworkRevealedComponent>(mob1).CrewRevealed, Is.True);
            Assert.That(em.GetComponent<ClockworkRevealedComponent>(mob2).CrewRevealed, Is.True);
            em.DeleteEntity(map.MapUid);
            em.DeleteEntity(ruleEnt);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Проверяет выбор крупнейшей сетки станции, замену fallback-зон, раскол сетки и восстановление утраченной зоны перед призывом Сердца.
    /// </summary>
    [Test]
    public async Task RitualZonesAndSoftlockRecoveryTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var stations = server.System<StationSystem>();
        var policy = server.System<ClockworkConstructionPolicySystem>();
        var rules = server.System<ClockworkCultRuleSystem>();
        var main = await pair.CreateTestMap();
        var outpost = await pair.CreateTestMap();
        var splitMap = await pair.CreateTestMap();
        var eastCoords = new EntityCoordinates(splitMap.Grid, 30.5f, 0.5f);

        EntityUid station = default, ruleUid = default, eastMarker = default;
        EntityUid user = default, altar = default, shard = default;
        ClockworkCultRuleComponent rule = default!;

        await server.WaitPost(() =>
        {
            station = em.SpawnEntity(null, main.MapCoords);
            em.AddComponent<StationDataComponent>(station);
            stations.AddGridToStation(station, main.Grid);
            stations.AddGridToStation(station, outpost.Grid);

            ClockworkTestSetup.EnsureFloor(maps, tiles, main.Grid, main.GridCoords, 6);
            ClockworkTestSetup.EnsureFloor(maps, tiles, outpost.Grid, outpost.GridCoords, 2);

            // Стартуем правило на размеченных сетках, но сначала проверяем выбор крупнейшей сетки.
            foreach (var grid in new[] { main, outpost })
            for (var i = -1; i <= 1; i++)
            {
                var marker = em.SpawnEntity(null, grid.GridCoords.Offset(new Vector2(i * 3, 0)));
                em.AddComponent<WarpPointComponent>(marker).Location = $"Область {grid.Grid.Owner.Id} {i}";
            }

            var ticker = server.System<GameTicker>();
            ruleUid = ticker.AddGameRule(ClockworkGameRuleProtoId);
            ticker.StartGameRule(ruleUid);
            rule = em.GetComponent<ClockworkCultRuleComponent>(ruleUid);
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(rule.RitualZones, Has.Count.EqualTo(3));
            Assert.That(rule.RitualZones.All(z => z.Coords.EntityId == main.Grid.Owner), Is.True);
        });

        // Сценарий раскола сетки на отдельной сетке splitMap: отрезаем восточное крыло и проверяем обновление зоны.
        await server.WaitPost(() =>
        {
            ClockworkTestSetup.EnsureFloor(maps, tiles, splitMap.Grid, splitMap.GridCoords, 4);
            ClockworkTestSetup.EnsureFloor(maps, tiles, splitMap.Grid, eastCoords, 1);
            for (var x = 4; x <= 30; x++)
                maps.SetTile(splitMap.Grid, new Vector2i(x, 0), new Tile(tiles["Plating"].TileId));
            var splitStation = em.SpawnEntity(null, splitMap.MapCoords);
            em.AddComponent<StationDataComponent>(splitStation);
            stations.AddGridToStation(splitStation, splitMap.Grid);
            var west = em.SpawnEntity(null, splitMap.GridCoords);
            em.AddComponent<WarpPointComponent>(west).Location = "Запад";
            eastMarker = em.SpawnEntity(null, eastCoords);
            em.AddComponent<WarpPointComponent>(eastMarker).Location = "Восток";
            rule.Stage = ClockworkCultStage.NeedHeart;
            rule.RitualZones.Clear();
            rule.RitualZones.Add(("Восток", eastCoords));
            // Фиксируем снапшот сетки до раскола, как при старте правила.
            _ = policy.GetAreaSnapshot(splitMap.Grid);
        });

        await pair.RunTicksSync(2);

        await server.WaitPost(() =>
        {
            for (var x = 5; x < 29; x++)
                maps.SetTile(splitMap.Grid, new Vector2i(x, 0), Tile.Empty);
        });

        await pair.RunSeconds(1.2f);

        await server.WaitAssertion(() =>
        {
            var newGrid = em.GetComponent<TransformComponent>(eastMarker).GridUid;
            Assert.That(newGrid, Is.Not.Null.And.Not.EqualTo(splitMap.Grid.Owner));
            Assert.That(policy.GetAreaSnapshot(splitMap.Grid).Select(a => a.Name), Does.Contain("Восток"));
            Assert.That(policy.GetAreaSnapshot(newGrid!.Value).Select(a => a.Name), Is.EquivalentTo(new[] { "Восток" }));
            Assert.That(rules.IsRitualZoneAvailable(eastCoords), Is.False);
            Assert.That(rule.RitualZones[0].Name, Is.Not.EqualTo("Восток"));
            Assert.That(rules.IsRitualZoneAvailable(rule.RitualZones[0].Coords), Is.True);
        });

        // Утраченная зона на удаляемой сетке заменяется перед подтверждением призыва Сердца.
        await server.WaitPost(() =>
        {
            rule.RitualZones.Clear();
            rule.RitualZones.Add(("Утраченная зона", outpost.GridCoords));
            rule.RitualZones.Add(("Сохранённая зона", main.GridCoords));
            user = em.SpawnEntity("MobHuman", main.GridCoords.Offset(new Vector2(0, 1)));
            server.System<ClockworkCultistSystem>().TryConvertCultist(user, giveConversionItem: false, rule: rule);
            altar = em.SpawnEntity("SunriseAltarCredence", main.GridCoords);
            shard = em.SpawnEntity("SunriseStrangeShard", main.GridCoords);
            server.System<SharedHandsSystem>().TryPickupAnyHand(user, shard);
            em.DeleteEntity(outpost.Grid);
        });

        var summoned = false;
        await server.WaitPost(() =>
            summoned = server.System<HeartOfRatvarSystem>().TryCompleteSummonHeartWithShard(altar, shard, user));
        await server.WaitAssertion(() => Assert.That(summoned, Is.True));

        await server.WaitAssertion(() =>
        {
            Assert.That(rule.RitualZones[0].Name, Is.Not.EqualTo("Утраченная зона"));
            Assert.That(rule.RitualZones[1].Name, Is.EqualTo("Сохранённая зона"));
            Assert.That(rule.ActiveHeart, Is.Not.Null);
        });

        await server.WaitPost(() =>
        {
            server.System<GameTicker>().EndGameRule(ruleUid);
            em.DeleteEntity(ruleUid);
            em.DeleteEntity(main.MapUid);
            em.DeleteEntity(outpost.MapUid);
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Проверяет, что при наличии нескольких станций (например, тюрьмы и ЦК без MainStationComponent)
    /// ритуальные зоны и возврат небесных деталей используют только основную станцию, без выбора секторов.
    /// </summary>
    [Test]
    public async Task MainStationRitualZonesAndPartBoundsTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var maps = server.System<SharedMapSystem>();
        var tiles = server.ResolveDependency<ITileDefinitionManager>();
        var stations = server.System<StationSystem>();
        var mainMap = await pair.CreateTestMap();
        var prisonMap = await pair.CreateTestMap();
        var centcommMap = await pair.CreateTestMap();

        EntityUid ruleUid = default, part = default;
        ClockworkCultRuleComponent rule = default!;

        await server.WaitPost(() =>
        {
            var mainStation = em.SpawnEntity(null, mainMap.MapCoords);
            em.AddComponent<StationDataComponent>(mainStation);
            em.AddComponent<MainStationComponent>(mainStation);
            stations.AddGridToStation(mainStation, mainMap.Grid);

            var prisonStation = em.SpawnEntity(null, prisonMap.MapCoords);
            em.AddComponent<StationDataComponent>(prisonStation);
            stations.AddGridToStation(prisonStation, prisonMap.Grid);

            var centcommStation = em.SpawnEntity(null, centcommMap.MapCoords);
            em.AddComponent<StationDataComponent>(centcommStation);
            stations.AddGridToStation(centcommStation, centcommMap.Grid);

            // Побочные станции делаем даже крупнее основной, чтобы проверить приоритет именно MainStationComponent.
            ClockworkTestSetup.EnsureFloor(maps, tiles, mainMap.Grid, mainMap.GridCoords, 5);
            ClockworkTestSetup.EnsureFloor(maps, tiles, prisonMap.Grid, prisonMap.GridCoords, 8);
            ClockworkTestSetup.EnsureFloor(maps, tiles, centcommMap.Grid, centcommMap.GridCoords, 8);

            for (var i = -1; i <= 1; i++)
            {
                var mainMarker = em.SpawnEntity(null, mainMap.GridCoords.Offset(new Vector2(i * 3, 0)));
                em.AddComponent<WarpPointComponent>(mainMarker).Location = $"Основная {i}";

                var prisonMarker = em.SpawnEntity(null, prisonMap.GridCoords.Offset(new Vector2(i * 3, 0)));
                em.AddComponent<WarpPointComponent>(prisonMarker).Location = $"Тюрьма {i}";
            }

            var ticker = server.System<GameTicker>();
            ruleUid = ticker.AddGameRule(ClockworkGameRuleProtoId);
            ticker.StartGameRule(ruleUid);
            rule = em.GetComponent<ClockworkCultRuleComponent>(ruleUid);

            part = em.SpawnEntity("SunriseClockworkSealDial", prisonMap.GridCoords);
            server.System<HeartOfRatvarSystem>().CheckPartsStationBounds();
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(rule.RitualZones, Has.Count.EqualTo(3));
            Assert.That(rule.RitualZones.All(z => z.Coords.EntityId == mainMap.Grid.Owner), Is.True);
            Assert.That(rule.RitualZones.All(z => !rule.RitualSectorCandidates.Contains(z)), Is.True);
            Assert.That(em.GetComponent<TransformComponent>(part).GridUid, Is.EqualTo(mainMap.Grid.Owner));
        });

        await server.WaitPost(() =>
        {
            server.System<GameTicker>().EndGameRule(ruleUid);
            em.DeleteEntity(ruleUid);
            em.DeleteEntity(mainMap.MapUid);
            em.DeleteEntity(prisonMap.MapUid);
            em.DeleteEntity(centcommMap.MapUid);
        });

        await pair.CleanReturnAsync();
    }
}
