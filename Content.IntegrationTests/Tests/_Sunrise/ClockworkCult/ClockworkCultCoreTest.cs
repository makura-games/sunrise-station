using System.Collections.Generic;
using Content.Server._Sunrise.ClockworkCult;
using Content.Server._Sunrise.ClockworkCult.GameRule;
using Content.Server.Antag;
using Content.Server.Antag.Components;
using Content.Server.GameTicking;
using Content.Shared._Sunrise.Bible;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.CollectiveMind;
using Content.Shared._Sunrise.FactionEquipment.Components;
using Content.Shared._Sunrise.FactionWorkshop;
using Content.Shared.Antag;
using Content.Shared.Bible.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Implants;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Mindshield.Components;
using Content.Shared.NPC.Prototypes;
using Content.Shared.NPC.Systems;
using Content.Shared.Roles;
using Content.Shared.Speech.Components;
using Content.Shared.Station;
using Content.Shared.Storage;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.ClockworkCult;

[TestFixture]
public sealed class ClockworkCultCoreTest
{
    private static readonly EntProtoId ClockworkGameRuleProtoId = "ClockworkCult";
    private static readonly ProtoId<AntagSpecifierPrototype> ClockworkCultistSpecifier = "SunriseClockworkCultist";
    private static readonly ProtoId<NpcFactionPrototype> ClockworkNpcFaction = "ClockworkCult";
    private static readonly ProtoId<NpcFactionPrototype> NanoTrasenNpcFaction = "NanoTrasen";
    private static readonly ProtoId<SunriseFactionPrototype> ClockworkWorkshopFaction = "Clockwork";
    private static readonly ProtoId<CollectiveMindPrototype> ClockworkCollectiveMind = "ClockworkCult";

    [TestCase(59, false, false)]
    [TestCase(60, true, false)]
    [TestCase(149, true, false)]
    [TestCase(150, true, true)]
    public async Task HolyWaterHonorsExposureBoundaries(float exposure, bool symptoms, bool deconverted)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        EntityUid uid = default;
        ClockworkCultistComponent comp = default!;
        await server.WaitPost(() =>
        {
            uid = server.EntMan.SpawnEntity("MobHuman", Robust.Shared.Map.MapCoordinates.Nullspace);
            comp = server.EntMan.EnsureComponent<ClockworkCultistComponent>(uid);
            comp.HolyWaterExposureSeconds = exposure - 1;
            comp.LastHolyWaterExposure = server.ResolveDependency<Robust.Shared.Timing.IGameTiming>().CurTime - TimeSpan.FromSeconds(1);
            server.System<Content.Shared.EntityEffects.SharedEntityEffectsSystem>()
                .ApplyEffects(uid, [new ClockworkHolyWater { DeconvertChance = 1 }]);
        });
        await server.WaitAssertion(() =>
        {
            Assert.That(server.EntMan.HasComponent<ClockworkCultistComponent>(uid), Is.EqualTo(!deconverted));
            if (!deconverted)
                Assert.That(comp.HolyWaterSymptoms, Is.EqualTo(symptoms));
        });
        await server.WaitPost(() => server.EntMan.DeleteEntity(uid));
        await pair.CleanReturnAsync();
    }

    [TestCase(3f, false)]
    [TestCase(3.01f, true)]
    public async Task HolyWaterResetUsesStrictDelay(float elapsed, bool reset)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        ClockworkCultistComponent comp = default!;
        EntityUid target = default;
        await server.WaitPost(() =>
        {
            var uid = server.EntMan.SpawnEntity("MobHuman", Robust.Shared.Map.MapCoordinates.Nullspace);
            target = uid;
            comp = server.EntMan.EnsureComponent<ClockworkCultistComponent>(uid);
            comp.HolyWaterExposureSeconds = 50;
            comp.HolyWaterSymptoms = true;
            comp.LastHolyWaterExposure = server.ResolveDependency<Robust.Shared.Timing.IGameTiming>().CurTime - TimeSpan.FromSeconds(elapsed);
            server.System<ClockworkDeconvertCultistEntityEffectSystem>().Update(0);
        });
        await server.WaitAssertion(() =>
        {
            Assert.That(comp.HolyWaterExposureSeconds, Is.EqualTo(reset ? 0 : 50));
            Assert.That(comp.HolyWaterSymptoms, Is.EqualTo(!reset));
            Assert.That(comp.LastHolyWaterExposure is null, Is.EqualTo(reset));
        });
        await server.WaitPost(() => server.EntMan.DeleteEntity(target));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task CultRevealUsesNonSpatialAudioForStereoSound()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        EntityUid ruleUid = default;
        await server.WaitPost(() =>
        {
            var ticker = server.System<GameTicker>();
            ruleUid = ticker.AddGameRule(ClockworkGameRuleProtoId);
            ticker.StartGameRule(ruleUid);
            var rule = em.GetComponent<ClockworkCultRuleComponent>(ruleUid);
            rule.PowerGoal = 300;
            rule.RevealPowerThreshold = 201;
            var cultist = em.SpawnEntity("MobHuman", map.GridCoords);
            server.PlayerMan.SetAttachedEntity(pair.Player!, cultist);
            server.System<ClockworkCultistSystem>().TryConvertCultist(cultist, giveConversionItem: false, rule: rule);
            server.System<ClockworkCultRuleSystem>().AdjustClockworkPower(210, rule);
        });
        await server.WaitAssertion(() =>
        {
            var found = false;
            var sounds = em.EntityQueryEnumerator<Robust.Shared.Audio.Components.AudioComponent>();
            while (sounds.MoveNext(out _, out var audio))
            {
                if (audio.FileName != "/Audio/_Sunrise/ClockworkCult/ratvar_reveal.ogg")
                    continue;
                found = true;
                Assert.That(audio.Global, Is.True, "Стереосигнал раскрытия не должен позиционироваться на носителе.");
            }
            Assert.That(found, Is.True);
        });
        await server.WaitPost(() =>
        {
            server.System<GameTicker>().EndGameRule(ruleUid);
            em.DeleteEntity(ruleUid);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ClockworkCultStartingGearInBackpackTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var ticker = server.System<GameTicker>();
        var inventory = server.System<InventorySystem>();
        var hands = server.System<SharedHandsSystem>();
        var spawning = server.System<SharedStationSpawningSystem>();
        var map = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var ruleUid = ticker.AddGameRule(ClockworkGameRuleProtoId);
            ticker.StartGameRule(ruleUid);
            var human = entMan.SpawnEntity("MobHuman", map.GridCoords);
            var backpack = entMan.SpawnEntity("ClothingBackpack", map.GridCoords);
            Assert.That(inventory.TryEquip(human, backpack, "back", silent: true, force: true), Is.True);

            var specifier = server.ProtoMan.Index(ClockworkCultistSpecifier);
            Assert.That(specifier.StartingGear, Is.EqualTo(new ProtoId<StartingGearPrototype>("SunriseClockworkCultistGear")));
            spawning.EquipStartingGear(human, specifier.StartingGear);

            var contents = entMan.GetComponent<StorageComponent>(backpack).Container.ContainedEntities;
            Assert.That(contents, Has.Exactly(1).Matches<EntityUid>(
                item => entMan.GetComponent<MetaDataComponent>(item).EntityPrototype?.ID == "SunriseClockworkSlab"));
            Assert.That(contents, Has.Exactly(1).Matches<EntityUid>(
                item => entMan.GetComponent<MetaDataComponent>(item).EntityPrototype?.ID == "SheetBrass10"));

            var selected = new AfterAntagEntitySelectedEvent(null, human,
                (ruleUid, entMan.GetComponent<AntagSelectionComponent>(ruleUid)), specifier);
            entMan.EventBus.RaiseLocalEvent(ruleUid, ref selected);

            Assert.That(entMan.HasComponent<ClockworkCultistComponent>(human), Is.True);
            Assert.That(contents, Has.Count.EqualTo(2));
            foreach (var item in contents)
            {
                Assert.That(hands.IsHolding(human, item), Is.False);
            }

            var slabs = entMan.EntityQueryEnumerator<ClockworkSlabComponent>();
            Assert.That(slabs.MoveNext(out var slab, out _), Is.True);
            Assert.That(contents, Does.Contain(slab));
            Assert.That(slabs.MoveNext(out _, out _), Is.False, "Стартовая плита не дублируется.");

            entMan.DeleteEntity(ruleUid);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ClockworkCultRevealSeparationTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var ticker = server.System<GameTicker>();
        var ruleSys = server.System<ClockworkCultRuleSystem>();
        var cultistSys = server.System<ClockworkCultistSystem>();

        var map = await pair.CreateTestMap();
        var coords = map.GridCoords;

        EntityUid mob1 = default;
        EntityUid mob2 = default;
        ClockworkCultRuleComponent rule = default!;
        EntityUid ruleEnt = default;

        await server.WaitAssertion(() =>
        {
            ruleEnt = ticker.AddGameRule(ClockworkGameRuleProtoId);
            ticker.StartGameRule(ruleEnt);
            Assert.That(entMan.TryGetComponent(ruleEnt, out rule!), Is.True);

            // Проверяем корректность разделения типов фракций (SunriseFactionPrototype vs NpcFactionPrototype).
            Assert.That(rule.WorkshopFactionId, Is.EqualTo(ClockworkWorkshopFaction));
            Assert.That(rule.ClockworkFactionId, Is.EqualTo(ClockworkNpcFaction));

            rule.RevealVisualDelay = TimeSpan.FromSeconds(2);
            rule.PowerGoal = 300;
            rule.RevealPowerThreshold = 201;
            rule.RevealCrewThreshold = 2;

            mob1 = entMan.SpawnEntity("MobHuman", coords);
            mob2 = entMan.SpawnEntity("MobHuman", coords);

            Assert.That(cultistSys.TryConvertCultist(mob1, giveConversionItem: false, rule: rule), Is.True);
            Assert.That(rule.PowerRevealed, Is.False);
            Assert.That(rule.CrewRevealed, Is.False);
            Assert.That(entMan.HasComponent<ClockworkRevealedComponent>(mob1), Is.False);

            // Достигаем порога Power Reveal (67% энергии): флаг выставляется сразу, но визуал ждёт RevealVisualDelay.
            ruleSys.AdjustClockworkPower(210, rule);

            Assert.That(rule.PowerRevealed, Is.True);
            Assert.That(rule.PowerVisualApplied, Is.False);
            Assert.That(rule.PowerRevealVisualTime, Is.Not.Null);
            Assert.That(rule.CrewRevealed, Is.False);
            Assert.That(entMan.HasComponent<ClockworkRevealedComponent>(mob1), Is.False);
        });

        // После истечения задержки в ActiveTick визуал Power Reveal применяется (только руки, без нимба).
        await pair.RunSeconds(2.2f);

        await server.WaitAssertion(() =>
        {
            Assert.That(rule.PowerVisualApplied, Is.True);
            Assert.That(rule.PowerRevealVisualTime, Is.Null);
            Assert.That(rule.CrewRevealed, Is.False);
            Assert.That(rule.CrewVisualApplied, Is.False);

            Assert.That(entMan.TryGetComponent<ClockworkRevealedComponent>(mob1, out var revealed1), Is.True);
            Assert.That(revealed1!.PowerRevealed, Is.True);
            Assert.That(revealed1.CrewRevealed, Is.False);

            // Достигаем порога Crew Reveal (2 культиста): визуал нимба также ждёт RevealVisualDelay.
            Assert.That(cultistSys.TryConvertCultist(mob2, giveConversionItem: false, rule: rule), Is.True);

            Assert.That(rule.CrewRevealed, Is.True);
            Assert.That(rule.CrewVisualApplied, Is.False);
            Assert.That(rule.CrewRevealVisualTime, Is.Not.Null);

            // Новый культист сразу получает уже применённый Power Reveal, но ещё не Crew Reveal.
            Assert.That(entMan.TryGetComponent<ClockworkRevealedComponent>(mob2, out var revealed2), Is.True);
            Assert.That(revealed2!.PowerRevealed, Is.True);
            Assert.That(revealed2.CrewRevealed, Is.False);
        });

        await pair.RunSeconds(2.2f);

        await server.WaitAssertion(() =>
        {
            Assert.That(rule.CrewVisualApplied, Is.True);
            Assert.That(rule.CrewRevealVisualTime, Is.Null);

            Assert.That(entMan.TryGetComponent<ClockworkRevealedComponent>(mob1, out var revealed1), Is.True);
            Assert.That(revealed1!.PowerRevealed, Is.True);
            Assert.That(revealed1.CrewRevealed, Is.True);

            Assert.That(entMan.TryGetComponent<ClockworkRevealedComponent>(mob2, out var revealed2), Is.True);
            Assert.That(revealed2!.PowerRevealed, Is.True);
            Assert.That(revealed2.CrewRevealed, Is.True);
            entMan.DeleteEntity(ruleEnt);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ClockworkCultConversionAndDeconversionTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var entMan = server.EntMan;
        var cultistSys = server.System<ClockworkCultistSystem>();
        var factionSys = server.System<NpcFactionSystem>();
        var implantSys = server.System<SharedSubdermalImplantSystem>();
        var handsSys = server.System<SharedHandsSystem>();
        var prayerSys = server.System<SunriseBiblePrayerSystem>();

        var map = await pair.CreateTestMap();
        var coords = map.GridCoords;

        EntityUid normalHuman = default;
        EntityUid victimBibleBlessing = default;
        EntityUid victimBibleMelee = default;
        EntityUid victimHolyWater = default;
        EntityUid victimMindShield = default;

        await server.WaitAssertion(() =>
        {
            // Защита от конвертации: имплант MindShield и BibleUser.
            var shieldedMob = entMan.SpawnEntity("MobHuman", coords);
            implantSys.AddImplant(shieldedMob, "MindShieldImplant");
            Assert.That(cultistSys.CanConvertToClockwork(shieldedMob), Is.False);
            Assert.That(cultistSys.TryConvertCultist(shieldedMob, giveConversionItem: false), Is.False);

            var chaplainMob = entMan.SpawnEntity("MobHuman", coords);
            entMan.EnsureComponent<BibleUserComponent>(chaplainMob);
            Assert.That(cultistSys.CanConvertToClockwork(chaplainMob), Is.False);
            Assert.That(cultistSys.TryConvertCultist(chaplainMob, giveConversionItem: false), Is.False);

            var bible = entMan.SpawnEntity("Bible", coords);
            Assert.That(handsSys.TryPickupAnyHand(chaplainMob, bible), Is.True);
            var bibleComp = entMan.GetComponent<BibleComponent>(bible);

            // Универсальная молитва доступна на любом живом человеке (нет мета-проверки скрытого культиста).
            normalHuman = entMan.SpawnEntity("MobHuman", coords);
            Assert.That(prayerSys.CanStartPrayer((bible, bibleComp), chaplainMob, normalHuman), Is.True);

            // Сценарии: молитва Библией (DoAfter), удар Библией (не должен деконвертировать), Святая вода, имплант MindShield.
            victimBibleBlessing = entMan.SpawnEntity("MobHuman", coords);
            victimBibleMelee = entMan.SpawnEntity("MobHuman", coords);
            victimHolyWater = entMan.SpawnEntity("MobHuman", coords);
            victimMindShield = entMan.SpawnEntity("MobHuman", coords);

            foreach (var victim in new[] { victimBibleBlessing, victimBibleMelee, victimHolyWater, victimMindShield })
            {
                Assert.That(cultistSys.TryConvertCultist(victim, giveConversionItem: false), Is.True);
                Assert.That(entMan.TryGetComponent<ClockworkCultistComponent>(victim, out var cultist), Is.True);
                Assert.That(cultist!.StudyVeilAction, Is.Not.Null);
                Assert.That(cultist.PrepareMagicAction, Is.Not.Null);

                Assert.That(entMan.TryGetComponent<FactionMemberComponent>(victim, out var factionMember), Is.True);
                Assert.That(factionMember!.Factions.Contains(ClockworkNpcFaction), Is.True);

                Assert.That(entMan.TryGetComponent<CollectiveMindComponent>(victim, out var collective), Is.True);
                Assert.That(collective!.Minds.Contains(ClockworkCollectiveMind), Is.True);

                // По DM культисты говорят обычно; язык Ратвара применяется только как временный статус-эффект или при шёпоте в +ч.
                Assert.That(entMan.HasComponent<RatvarianLanguageComponent>(victim), Is.False);
                Assert.That(factionSys.IsMember(victim, ClockworkNpcFaction), Is.True);
                Assert.That(factionSys.IsMember(victim, NanoTrasenNpcFaction), Is.False);

                // Вешаем ClockworkRevealedComponent, чтобы проверить его снятие при деконвертации.
                var revealed = entMan.EnsureComponent<ClockworkRevealedComponent>(victim);
                revealed.PowerRevealed = true;
                revealed.CrewRevealed = true;
            }

            // Удар Библией в боевом режиме НЕ должен деконвертировать культиста.
            var meleeEv = new MeleeHitEvent(new List<EntityUid> { victimBibleMelee }, chaplainMob, bible, new(), null);
            entMan.EventBus.RaiseLocalEvent(bible, meleeEv);
            Assert.That(entMan.HasComponent<ClockworkCultistComponent>(victimBibleMelee), Is.True);

            // Универсальная молитва Библией запускает DoAfter, но не деконвертирует мгновенно.
            Assert.That(prayerSys.TryStartPrayer((bible, bibleComp), chaplainMob, victimBibleBlessing, TimeSpan.FromSeconds(1)), Is.True);
            Assert.That(entMan.HasComponent<ClockworkCultistComponent>(victimBibleBlessing), Is.True);

            // Святая вода.
            var holyEv = new TryDeconvertClockworkCultistEvent(victimHolyWater);
            entMan.EventBus.RaiseLocalEvent(victimHolyWater, ref holyEv);

            // Установка реального импланта MindShield.
            implantSys.AddImplant(victimMindShield, "MindShieldImplant");
        });

        // Дожидаемся завершения DoAfter молитвы Библией.
        await pair.RunSeconds(1.2f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.HasComponent<ClockworkCultistComponent>(victimBibleMelee), Is.True);

            foreach (var victim in new[] { victimBibleBlessing, victimHolyWater, victimMindShield })
            {
                Assert.That(entMan.HasComponent<ClockworkCultistComponent>(victim), Is.False);
                Assert.That(entMan.HasComponent<ClockworkRevealedComponent>(victim), Is.False);
                Assert.That(entMan.HasComponent<FactionMemberComponent>(victim), Is.False);
                Assert.That(entMan.HasComponent<CollectiveMindComponent>(victim), Is.False);
                Assert.That(entMan.HasComponent<RatvarianLanguageComponent>(victim), Is.False);
                Assert.That(factionSys.IsMember(victim, ClockworkNpcFaction), Is.False);
                Assert.That(factionSys.IsMember(victim, NanoTrasenNpcFaction), Is.True);
            }
        });

        await pair.CleanReturnAsync();
    }
}
