using System;
using System.Linq;
using Content.Shared.Chat.TypingIndicator;
using System.Numerics;
using Content.Server._Sunrise.ClockworkCult;
using Content.Server._Sunrise.ClockworkCult.GameRule;
using Content.Server.GameTicking;
using Content.Server._Sunrise.Soul;
using Content.Server._Sunrise.ClockworkCult.Mobs;
using Content.Server._Sunrise.ClockworkCult.Silicons;
using Content.Server._Sunrise.Silicons;
using Content.Server._Sunrise.Silicons.Laws.Components;
using Content.Server.Ghost.Roles;
using Content.Server.Ghost.Roles.Components;
using Content.Server.Roles;
using Content.Server.Silicons.Laws;
using Content.Server.Station.Systems;
using Content.Server._Sunrise.Turrets;
using Content.Shared.Station.Components;
using Content.Shared._Sunrise.Bible;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.ClockworkCult.ItemEnchant;
using Content.Shared._Sunrise.CollectiveMind;
using Content.Shared._Sunrise.ItemEnchant;
using Content.Shared.Access.Components;
using Content.Shared.Bible.Components;
using Content.Shared.Charges.Components;
using Content.Shared.Charges.Systems;
using Content.Shared.CombatMode;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Emag.Components;
using Content.Shared.Emag.Systems;
using Content.Shared.Emp;
using Content.Shared.Ghost;
using Content.Shared.Ghost.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Jittering;
using Content.Shared.Lock;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Projectiles;
using Content.Shared.Roles;
using Content.Shared.Silicons.Borgs;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Silicons.Laws.Components;
using Content.Shared.Silicons.StationAi;
using Content.Shared.StatusEffectNew;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged.Systems;
using Content.Shared.Weapons.Reflect;
using Content.Shared.Wires;
using Robust.Server.Player;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.ClockworkCult;

[TestFixture]
public sealed class ClockworkSiliconsAndVesselsTest
{
    [Test]
    public async Task BorgNightVisionPreservesOtherSources()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var status = server.System<Content.Shared.StatusEffectNew.StatusEffectsSystem>();
        var cultist = server.System<ClockworkCultistSystem>();

        await server.WaitAssertion(() =>
        {
            var borg = em.SpawnEntity("BorgChassisSelectable", map.GridCoords);
            var original = em.AddComponent<Content.Shared.Overlays.NightVisionComponent>(borg);
            original.Enabled = false;

            em.EnsureComponent<ClockworkCultistComponent>(borg);
            Assert.That(status.HasStatusEffect(borg, "SunriseClockworkBorgNightVision"), Is.True);
            Assert.That(original.Enabled, Is.False);

            Assert.That(cultist.TryDeconvertCultist(borg, silent: true), Is.True);
            Assert.That(status.HasStatusEffect(borg, "SunriseClockworkBorgNightVision"), Is.False);
            Assert.That(em.GetComponent<Content.Shared.Overlays.NightVisionComponent>(borg), Is.SameAs(original));
        });

        await pair.CleanReturnAsync();
    }

    private static readonly ProtoId<CollectiveMindPrototype> ClockworkMindId = "ClockworkCult";
    private static readonly EntProtoId RulePrototype = "ClockworkCult";
    private static readonly EntProtoId ConfusionEffectId = "StatusEffectConfusion";
    [TestPrototypes]
    private const string NeutralSoulVesselPrototype = """
        - type: entity
          id: SunriseTestNeutralSoulVessel
          parent: PositronicBrain
          components:
          - type: SoulVessel
            releaseToolWhitelist:
              components: [Bible]
            releaseUserWhitelist:
              components: [BibleUser]
            releasedBodyPrototype: PositronicBrain
            deleteOnRelease: true
          - type: ToggleableGhostRole
            examineTextMindPresent: positronic-brain-installed
            examineTextMindSearching: positronic-brain-still-searching
            examineTextNoMind: positronic-brain-off
            beginSearchingText: positronic-brain-searching
            roleName: positronic-brain-role-name
            roleDescription: positronic-brain-role-description
            roleRules: ghost-role-information-silicon-rules
            wipeVerbText: positronic-brain-wipe-device-verb-text
            wipeVerbPopup: positronic-brain-wiped-device
            stopSearchVerbText: positronic-brain-stop-searching-verb-text
            stopSearchVerbPopup: positronic-brain-stopped-searching
        """;

    /// <summary>
    /// Проверяет сосуд души: поиск/захват гост-роли, захват тела в Ash, экзорцизм капелланом (и отмену при потере роли), защиту от цикла контейнеров.
    /// </summary>
    [Test]
    public async Task SoulVesselCaptureExorcismAndGhostTakeoverTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var em = server.EntMan;
        var cultistSys = server.System<ClockworkCultistSystem>();
        var mindSys = server.System<SharedMindSystem>();
        var ghostRoleSys = server.System<GhostRoleSystem>();
        var handsSys = server.System<SharedHandsSystem>();
        var interactSys = server.System<SharedInteractionSystem>();
        var damageSys = server.System<DamageableSystem>();
        var playerMan = server.ResolveDependency<IPlayerManager>();
        var map = await pair.CreateTestMap();
        var coords = map.MapCoords;

        EntityUid cultist = default, nonCultist = default, offlineVessel = default, offlineBrain = default;
        EntityUid bodyVessel = default, victim = default, hat = default, victimMind = default, bible = default;
        EntityUid cancelledTarget = default, cancelledBrain = default, cancelledVessel = default;
        EntityUid ruleEntity = default;
        ClockworkCultRuleComponent rule = default!;
        var initialPower = 0;

        await server.WaitAssertion(() =>
        {
            var ticker = server.System<GameTicker>();
            ruleEntity = ticker.AddGameRule(RulePrototype);
            ticker.StartGameRule(ruleEntity);
            rule = em.GetComponent<ClockworkCultRuleComponent>(ruleEntity);
            // В этом тесте измеряем начисление до отдельного списания за цель Сердца.
            rule.NeedHeartPowerCostRatio = 0;
            initialPower = rule.ClockworkPower;
            cultist = em.SpawnEntity("MobHuman", coords);
            Assert.That(cultistSys.TryConvertCultist(cultist, giveConversionItem: false), Is.True);
            nonCultist = em.SpawnEntity("MobHuman", coords.Offset(new Vector2(1, 0)));

            // Не-культист не может запустить поиск в сосуде.
            var searchVessel = em.SpawnEntity("SunriseSoulVessel", coords);
            interactSys.InteractHand(nonCultist, searchVessel);
            Assert.That(em.HasComponent<GhostTakeoverAvailableComponent>(searchVessel), Is.False);

            // Даже культист не открывает роль без жертвы.
            Assert.That(handsSys.TryPickupAnyHand(cultist, searchVessel), Is.True);
            Assert.That(interactSys.UseInHandInteraction(cultist, searchVessel, checkCanInteract: false), Is.True);
            Assert.That(em.HasComponent<GhostRoleComponent>(searchVessel), Is.False);

            offlineBrain = em.SpawnEntity("PositronicBrain", coords.Offset(new Vector2(0, 1)));
            var (offMindId, _) = mindSys.CreateMind(null, "Offline Brain");
            mindSys.TransferTo(offMindId, offlineBrain);
            Assert.That(server.System<SoulVesselSystem>().TryActivateVessel(searchVessel, cultist), Is.False);
            handsSys.TryDrop(cultist, searchVessel, checkActionBlocker: false);

            // Чистый сосуд захватывает оффлайн-мозг с коротким таймером и открывает гост-роль.
            offlineVessel = em.SpawnEntity("SunriseSoulVessel", coords);
            var capture = server.System<SoulCaptureSystem>();
            Assert.That(capture.CanCaptureSoul((offlineVessel, null), nonCultist, offlineBrain,
                out _, quiet: true), Is.False);
            Assert.That(capture.CanCaptureSoul((offlineVessel, null), cultist, nonCultist,
                out _, quiet: true), Is.False);
            em.GetComponent<SoulCaptureComponent>(offlineVessel).CaptureBrainTime = 0.25f;
            Assert.That(handsSys.TryPickupAnyHand(cultist, offlineVessel), Is.True);
            Assert.That(interactSys.InteractUsing(cultist, offlineVessel, offlineBrain, em.GetComponent<TransformComponent>(offlineBrain).Coordinates, checkCanInteract: false), Is.True);

            // Потеря допуска во время задержки не должна поглощать душу.
            var formerCultist = em.SpawnEntity("MobHuman", coords);
            Assert.That(cultistSys.TryConvertCultist(formerCultist, giveConversionItem: false), Is.True);
            cancelledVessel = em.SpawnEntity("SunriseSoulVessel", coords);
            em.GetComponent<SoulCaptureComponent>(cancelledVessel).CaptureBrainTime = 0.25f;
            cancelledBrain = em.SpawnEntity("PositronicBrain", coords);
            var (cancelledMind, _) = mindSys.CreateMind(null, "Cancelled capture");
            mindSys.TransferTo(cancelledMind, cancelledBrain);
            Assert.That(handsSys.TryPickupAnyHand(formerCultist, cancelledVessel), Is.True);
            Assert.That(server.System<SoulCaptureSystem>().TryStartCapture(
                (cancelledVessel, null), formerCultist, cancelledBrain), Is.True);
            Assert.That(cultistSys.TryDeconvertCultist(formerCultist), Is.True);

            // Проверка цикла контейнеров: вставка сосуда в находящегося внутри него борга запрещена с сохранением ума.
            var cycleVessel = em.SpawnEntity("SunriseSoulVessel", coords);
            var (cycleMind, _) = mindSys.CreateMind(null, "Cycle");
            mindSys.TransferTo(cycleMind, cycleVessel);
            var cycleBorg = em.SpawnEntity("BorgChassisSelectable", coords);
            server.System<SharedWiresSystem>().TogglePanel(cycleBorg, em.GetComponent<WiresPanelComponent>(cycleBorg), true, cultist);
            var containers = server.System<SharedContainerSystem>();
            var holder = containers.EnsureContainer<Container>(cycleVessel, "test-recursive-insertion");
            Assert.That(containers.Insert(cycleBorg, holder), Is.True);
            Assert.That(server.System<ClockworkBorgUpgradeSystem>().TryInsertSoulVesselIntoBorg(
                (cycleBorg, em.GetComponent<BorgChassisComponent>(cycleBorg)), cultist, cycleVessel), Is.False);
            Assert.That(mindSys.TryGetMind(cycleVessel, out var preservedMind, out _), Is.True);
            Assert.That(preservedMind, Is.EqualTo(cycleMind));
            Assert.That(mindSys.TryGetMind(cycleBorg, out _, out _), Is.False);

            // Отмена молитвы Библией при потере BibleUserComponent во время DoAfter.
            var fadingChaplain = em.SpawnEntity("MobHuman", coords);
            em.AddComponent<BibleUserComponent>(fadingChaplain);
            var fadingBible = em.SpawnEntity("Bible", coords);
            Assert.That(handsSys.TryPickupAnyHand(fadingChaplain, fadingBible), Is.True);
            cancelledTarget = em.SpawnEntity("MobHuman", coords);
            Assert.That(cultistSys.TryConvertCultist(cancelledTarget, giveConversionItem: false), Is.True);
            Assert.That(server.System<SunriseBiblePrayerSystem>().TryStartPrayer(
                (fadingBible, null), fadingChaplain, cancelledTarget, TimeSpan.FromSeconds(0.2), quiet: true), Is.True);
            em.RemoveComponent<BibleUserComponent>(fadingChaplain);
        });

        await pair.RunSeconds(0.4f);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<ClockworkCultistComponent>(cancelledTarget), Is.True);
            Assert.That(em.Deleted(cancelledBrain), Is.False);
            Assert.That(mindSys.TryGetMind(cancelledBrain, out _, out _), Is.True);
            Assert.That(em.HasComponent<GhostTakeoverAvailableComponent>(cancelledVessel), Is.False);
            Assert.That(em.Deleted(offlineBrain), Is.True);
            Assert.That(em.TryGetComponent<GhostRoleComponent>(offlineVessel, out var ghostRole), Is.True);
            Assert.That(ghostRole!.RaffleConfig, Is.Not.Null);
            Assert.That(rule.ClockworkPower, Is.EqualTo(initialPower));
            var playerSession = playerMan.Sessions.First();
            Assert.That(ghostRoleSys.Takeover(playerSession, ghostRole!.Identifier), Is.True);
            Assert.That(mindSys.TryGetMind(offlineVessel, out _, out _), Is.True);

            // Захват мёртвого тела игрока в сосуд с превращением тела в Ash.
            bodyVessel = em.SpawnEntity("SunriseSoulVessel", coords);
            em.GetComponent<SoulCaptureComponent>(bodyVessel).CaptureBodyTime = 0.25f;
            em.GetComponent<SoulVesselComponent>(bodyVessel).ReleaseDelay = TimeSpan.FromSeconds(0.25);
            Assert.That(handsSys.TryPickupAnyHand(cultist, bodyVessel), Is.True);

            victim = em.SpawnEntity("MobHuman", coords.Offset(new Vector2(0, -1)));
            hat = em.SpawnEntity("ClothingHeadHatGreyFlatcap", coords);
            handsSys.TryPickupAnyHand(victim, hat);

            var (mindId, mindComp) = mindSys.CreateMind(playerSession.UserId, "Live Player");
            victimMind = mindId;
            mindSys.TransferTo(mindId, victim, ghostCheckOverride: true, mind: mindComp);
            var ghost = em.SpawnEntity("MobObserver", coords);
            mindSys.Visit(mindId, ghost, mindComp);
            damageSys.TryChangeDamage(victim, new DamageSpecifier { DamageDict = { ["Blunt"] = 250 } }, ignoreResistances: true);
            Assert.That(interactSys.InteractUsing(cultist, bodyVessel, victim, em.GetComponent<TransformComponent>(victim).Coordinates, checkCanInteract: false), Is.True);
        });

        await pair.RunSeconds(0.4f);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.Deleted(victim), Is.True);
            Assert.That(em.Deleted(hat), Is.False);
            Assert.That(mindSys.TryGetMind(bodyVessel, out var currentMind, out _), Is.True);
            Assert.That(currentMind, Is.EqualTo(victimMind));
            Assert.That(rule.ClockworkPower, Is.EqualTo(initialPower + 200));
            Assert.That(rule.CountedMinds, Does.Contain(victimMind));
            Assert.That(em.HasComponent<ClockworkCultistComponent>(bodyVessel), Is.True);
            Assert.That(server.System<EntityLookupSystem>().GetEntitiesInRange(coords, 2f)
                .Any(e => em.GetComponent<MetaDataComponent>(e).EntityPrototype?.ID == "Ash"), Is.True);

            handsSys.TryDrop(cultist, bodyVessel, checkActionBlocker: false);
            bible = em.SpawnEntity("Bible", coords);
            Assert.That(handsSys.TryPickupAnyHand(nonCultist, bible), Is.True);
            Assert.That(interactSys.InteractUsing(nonCultist, bible, bodyVessel, em.GetComponent<TransformComponent>(bodyVessel).Coordinates, checkCanInteract: false), Is.False);

            em.EnsureComponent<BibleUserComponent>(nonCultist);
            Assert.That(interactSys.InteractUsing(nonCultist, bible, bodyVessel, em.GetComponent<TransformComponent>(bodyVessel).Coordinates, checkCanInteract: false), Is.True);
        });

        await pair.RunSeconds(0.4f);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.Deleted(bodyVessel), Is.True);
            var owner = em.GetComponent<MindComponent>(victimMind).OwnedEntity;
            Assert.That(owner, Is.Not.Null);
            Assert.That(em.GetComponent<MetaDataComponent>(owner!.Value).EntityPrototype?.ID, Is.EqualTo("PositronicBrain"));
            Assert.That(server.System<SharedRoleSystem>().MindHasRole<ClockworkCultistRoleComponent>(victimMind), Is.False);

            // Общий сосуд работает на обычном мозге без компонентов культа.
            var neutralVessel = em.SpawnEntity("SunriseTestNeutralSoulVessel", coords);
            var settings = em.GetComponent<SoulVesselComponent>(neutralVessel);
            var vessels = server.System<SoulVesselSystem>();
            Assert.That(vessels.TryActivateVessel((neutralVessel, settings), nonCultist), Is.True);
            Assert.That(em.HasComponent<GhostTakeoverAvailableComponent>(neutralVessel), Is.True);
            Assert.That(vessels.TryReleaseSoul((neutralVessel, settings), nonCultist, bible), Is.True);
            Assert.That(em.IsQueuedForDeletion(neutralVessel), Is.False);

            var (neutralMind, _) = mindSys.CreateMind(null, "Neutral vessel");
            mindSys.TransferTo(neutralMind, neutralVessel);
            Assert.That(vessels.TryWipeVessel((neutralVessel, settings), nonCultist), Is.True);
            Assert.That(mindSys.TryGetMind(neutralVessel, out _, out _), Is.False);
            mindSys.TransferTo(neutralMind, neutralVessel);
            Assert.That(vessels.TryReleaseSoul((neutralVessel, settings), nonCultist, bible), Is.True);
            var neutralBody = em.GetComponent<MindComponent>(neutralMind).OwnedEntity;
            Assert.That(neutralBody, Is.Not.Null.And.Not.EqualTo(neutralVessel));
            Assert.That(em.HasComponent<ClockworkCultistComponent>(neutralBody!.Value), Is.False);
            Assert.That(em.IsQueuedForDeletion(neutralVessel), Is.True);
            Assert.That(rule.ClockworkPower, Is.EqualTo(initialPower + 200));
            em.DeleteEntity(ruleEntity);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SoulSearchExpiresAndRequiresAnotherVictim()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, DummyTicker = false, Dirty = true });
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var capture = server.System<SoulCaptureSystem>();
        var minds = server.System<SharedMindSystem>();
        EntityUid user = default, vessel = default;
        await server.WaitAssertion(() =>
        {
            user = em.SpawnEntity("MobHuman", map.GridCoords);
            em.EnsureComponent<ClockworkCultistComponent>(user);
            vessel = em.SpawnEntity("SunriseSoulVessel", map.GridCoords);
            var brain = em.SpawnEntity("PositronicBrain", map.GridCoords);
            Assert.That(capture.TryCaptureSoul(vessel, user, brain), Is.False);
            minds.TransferTo(minds.CreateMind(null, "Offline").Owner, brain);
            Assert.That(capture.TryCaptureSoul(vessel, user, brain), Is.True);
            var other = em.SpawnEntity("SunriseSoulVessel", map.GridCoords);
            Assert.That(capture.TryCaptureSoul(other, user, brain), Is.False);
            Assert.That(em.HasComponent<GhostRoleComponent>(other), Is.False);
        });
        await pair.RunSeconds(9);
        await server.WaitAssertion(() => Assert.That(em.HasComponent<GhostRoleComponent>(vessel), Is.True));
        await pair.RunSeconds(1.2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<GhostRoleComponent>(vessel), Is.False);
            Assert.That(em.HasComponent<GhostTakeoverAvailableComponent>(vessel), Is.False);
            Assert.That(server.System<SoulVesselSystem>().TryActivateVessel(vessel, user), Is.False);
            var next = em.SpawnEntity("PositronicBrain", map.GridCoords);
            minds.TransferTo(minds.CreateMind(null, "Second").Owner, next);
            Assert.That(capture.TryCaptureSoul(vessel, user, next), Is.True);
            Assert.That(em.HasComponent<GhostRoleComponent>(vessel), Is.True);
        });
        // Поздняя заявка участвует в оставшихся двух секундах исходного розыгрыша.
        await pair.RunSeconds(8);
        await server.WaitAssertion(() =>
        {
            var role = em.GetComponent<GhostRoleComponent>(vessel);
            var session = server.ResolveDependency<IPlayerManager>().Sessions.First();
            var observer = em.SpawnEntity("MobObserver", map.GridCoords);
            minds.TransferTo(minds.GetMind(session.UserId)!.Value, observer);
            Assert.That(session.AttachedEntity, Is.EqualTo(observer));
            Assert.That(session.Status, Is.EqualTo(Robust.Shared.Enums.SessionStatus.InGame));
            Assert.That(em.HasComponent<GhostComponent>(observer), Is.True);
            server.System<GhostRoleSystem>().Request(session, role.Identifier);
            Assert.That(em.HasComponent<GhostRoleRaffleComponent>(vessel), Is.True);
        });
        await pair.RunSeconds(2.2f);
        await server.WaitAssertion(() =>
        {
            Assert.That(minds.TryGetMind(vessel, out _, out _), Is.True);
            Assert.That(em.HasComponent<GhostTakeoverAvailableComponent>(vessel), Is.False);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SoulCaptureFromDetachedHead()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var capture = server.System<SoulCaptureSystem>();
        var minds = server.System<SharedMindSystem>();
        await server.WaitAssertion(() =>
        {
            var user = em.SpawnEntity("MobHuman", map.GridCoords);
            em.EnsureComponent<ClockworkCultistComponent>(user);
            var vessel = em.SpawnEntity("SunriseSoulVessel", map.GridCoords);
            var victim = em.SpawnEntity("MobHuman", map.GridCoords);
            minds.TransferTo(minds.CreateMind(null, "Detached").Owner, victim);
            var head = server.System<Content.Shared.Body.BodySystem>()
                .EnumerateOrgans<Content.Shared.Body.DetachableOrganComponent>(victim)
                .Single(organ => em.GetComponent<MetaDataComponent>(organ.Owner).EntityPrototype?.ID == "OrganHumanHead");
            var detached = server.System<Content.Shared.Body.DetachableOrganSystem>().Detach(head.Owner);
            Assert.That(detached, Is.Not.Null);
            Assert.That(capture.CanCaptureSoul(vessel, user, detached!.Value, out var brain), Is.True);
            Assert.That(brain, Is.True);
            Assert.That(capture.TryCaptureSoul(vessel, user, detached.Value), Is.True);
            Assert.That(em.HasComponent<GhostRoleComponent>(vessel), Is.True);
            Assert.That(capture.TryCaptureSoul(em.SpawnEntity("SunriseSoulVessel", map.GridCoords), user, victim), Is.False);
        });
        await pair.CleanReturnAsync();
    }

    // Без случайного разброса Metallic и общий множитель дают 3,5 и 2,5 урона за удар.
    [TestCase("Piercing", 29)]
    [TestCase("Slash", 40)]
    public async Task MarauderLifetimeAtTenDamagePerSecond(string type, int lethalHit)
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var damage = server.System<DamageableSystem>();
        EntityUid target = default;
        var hitDamage = new DamageSpecifier { DamageDict = { [type] = 10 } };

        await server.WaitPost(() =>
        {
            target = em.SpawnEntity("SunriseMobClockworkMarauder", map.GridCoords);
            for (var hit = 1; hit < lethalHit; hit++)
            {
                damage.TryChangeDamage(target, hitDamage, ignoreVariance: true);
            }
        });
        await pair.RunTicksSync(2);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.EntityExists(target), Is.True, $"До смертельного удара {lethalHit}");
            var total = damage.GetPositiveDamage((target, em.GetComponent<DamageableComponent>(target)))
                .GetTotal().Float();
            Assert.That(total, Is.LessThan(100f), $"Урон после {lethalHit - 1} ударов: {total}");
        });

        await server.WaitPost(() => damage.TryChangeDamage(target, hitDamage, ignoreVariance: true));
        await pair.RunTicksSync(3);
        await server.WaitAssertion(() => Assert.That(em.Deleted(target), Is.True));
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Проверяет оболочку мародёра (штраф не-культисту, сборку), порог ближнего боя, отражение спереди vs сзади, дизарм и смерть без дубля останков.
    /// </summary>
    [Test]
    public async Task MarauderShellCombatAndDeathTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var server = pair.Server;
        var em = server.EntMan;
        var cultistSys = server.System<ClockworkCultistSystem>();
        var mindSys = server.System<SharedMindSystem>();
        var damageSys = server.System<DamageableSystem>();
        var xformSys = server.System<SharedTransformSystem>();
        var physicsSys = server.System<SharedPhysicsSystem>();
        var meleeSys = server.System<SharedMeleeWeaponSystem>();
        var combatSys = server.System<SharedCombatModeSystem>();
        var handsSys = server.System<SharedHandsSystem>();
        var interactSys = server.System<SharedInteractionSystem>();
        var shells = server.System<MarauderShellSystem>();
        var playerMan = server.ResolveDependency<IPlayerManager>();
        var map = await pair.CreateTestMap();
        var coords = map.MapCoords;

        EntityUid marauder = default, cultist = default, nonCultist = default, marauderMind = default;

        await server.WaitAssertion(() =>
        {
            cultist = em.SpawnEntity("MobHuman", coords.Offset(new Vector2(0.8f, 0)));
            Assert.That(cultistSys.TryConvertCultist(cultist, giveConversionItem: false), Is.True);
            nonCultist = em.SpawnEntity("MobHuman", coords.Offset(new Vector2(-0.8f, 0)));

            // Не-культист: CanInsertVessel(quiet: true) не наказывает, TryInsertVessel применяет штраф.
            var penaltyShell = em.SpawnEntity("SunriseMarauderShell", coords);
            var emptyVessel = em.SpawnEntity("SunriseSoulVessel", coords);
            // Общая сборка не расходует оболочку и пустой сосуд при отказе.
            Assert.That(server.System<SoulConstructSystem>().TryCreateBody(
                (penaltyShell, null), emptyVessel, out _), Is.False);
            Assert.That(em.IsQueuedForDeletion(penaltyShell), Is.False);
            Assert.That(em.IsQueuedForDeletion(emptyVessel), Is.False);
            Assert.That(shells.CanInsertVessel((penaltyShell, em.GetComponent<MarauderShellComponent>(penaltyShell)), nonCultist, emptyVessel, quiet: true), Is.False);
            Assert.That(em.HasComponent<JitteringComponent>(nonCultist), Is.False);
            Assert.That(shells.TryInsertVessel((penaltyShell, em.GetComponent<MarauderShellComponent>(penaltyShell)), nonCultist, emptyVessel), Is.False);
            Assert.That(em.HasComponent<JitteringComponent>(nonCultist), Is.True);

            // Сборка мародёра культистом.
            var playerSession = playerMan.Sessions.First();
            var (mindId, mindComp) = mindSys.CreateMind(playerSession.UserId, "Marauder Soul");
            marauderMind = mindId;
            var vessel = em.SpawnEntity("SunriseSoulVessel", coords);
            mindSys.TransferTo(mindId, vessel, ghostCheckOverride: true, mind: mindComp);
            var shell = em.SpawnEntity("SunriseMarauderShell", coords);
            Assert.That(handsSys.TryPickupAnyHand(cultist, vessel), Is.True);
            Assert.That(interactSys.InteractUsing(cultist, vessel, shell, em.GetComponent<TransformComponent>(shell).Coordinates, checkCanInteract: false), Is.True);

            marauder = em.GetComponent<MindComponent>(marauderMind).OwnedEntity!.Value;
            Assert.That(em.GetComponent<MetaDataComponent>(marauder).EntityPrototype?.ID, Is.EqualTo("SunriseMobClockworkMarauder"));
            ClockworkCogscarabAndGolemTest.AssertConstructVoice(em, marauder, "Sentrybot");

            var combat = em.GetComponent<CombatModeComponent>(marauder);
            Assert.That(combat.CanDisarm, Is.True);
            combatSys.SetInCombatMode(marauder, true, combat);
            var melee = em.GetComponent<MeleeWeaponComponent>(marauder);

            // Неконтактный урон проходит мимо порога ближнего боя; атака по союзнику заблокирована.
            var marauderDmg = entManGetDmg(marauder);
            damageSys.TryChangeDamage(marauder, new DamageSpecifier { DamageDict = { ["Piercing"] = 5 } }, origin: nonCultist);
            Assert.That(damageSys.GetPositiveDamage((marauder, marauderDmg)).GetTotal().Float(), Is.GreaterThan(0f));
            Assert.That(meleeSys.AttemptLightAttack(marauder, marauder, melee, cultist), Is.False);

            // Фронтальный щит: 0° = юг (0, -1). Снаряды и хитскан отражаются спереди, но не сзади.
            xformSys.SetWorldRotation(marauder, Angle.Zero);
            var bolt = em.SpawnEntity("BulletDisabler", coords.Offset(new Vector2(0, -2)));
            var boltProj = em.GetComponent<ProjectileComponent>(bolt);
            var boltPhys = em.GetComponent<PhysicsComponent>(bolt);

            physicsSys.SetLinearVelocity(bolt, new Vector2(0, 10), body: boltPhys);
            var frontAttempt = new ProjectileReflectAttemptEvent(bolt, boltProj, false);
            em.EventBus.RaiseLocalEvent(marauder, ref frontAttempt);
            Assert.That(frontAttempt.Cancelled, Is.True);

            physicsSys.SetLinearVelocity(bolt, new Vector2(0, -10), body: boltPhys);
            var backAttempt = new ProjectileReflectAttemptEvent(bolt, boltProj, false);
            em.EventBus.RaiseLocalEvent(marauder, ref backAttempt);
            Assert.That(backAttempt.Cancelled, Is.False);

            var shield = em.GetComponent<ClockworkMarauderComponent>(marauder);
            shield.EnergyReflectChance = 1f;
            var frontHitscan = new HitScanReflectAttemptEvent(nonCultist, nonCultist, ReflectType.Energy, new Vector2(0, 1), false);
            em.EventBus.RaiseLocalEvent(marauder, ref frontHitscan);
            Assert.That(frontHitscan.Reflected, Is.True);

            var backHitscan = new HitScanReflectAttemptEvent(nonCultist, nonCultist, ReflectType.Energy, new Vector2(0, -1), false);
            em.EventBus.RaiseLocalEvent(marauder, ref backHitscan);
            Assert.That(backHitscan.Reflected, Is.False);

            // Дизарм врага vs союзника.
            em.DeleteEntity(bolt);
            meleeSys.AttemptDisarmAttack(marauder, marauder, melee, nonCultist);
            Assert.That(em.GetComponent<StaminaComponent>(nonCultist).StaminaDamage, Is.GreaterThan(0f));
            meleeSys.AttemptDisarmAttack(marauder, marauder, melee, cultist);
            if (em.TryGetComponent<StaminaComponent>(cultist, out var cultStamina))
                Assert.That(cultStamina.StaminaDamage, Is.Zero);

            // Смерть с оверкиллом спавнит ровно 1 SunriseFallenArmor.
            damageSys.TryChangeDamage(marauder, new DamageSpecifier { DamageDict = { ["Blunt"] = 1000 } }, ignoreResistances: true);

            DamageableComponent entManGetDmg(EntityUid uid) => em.GetComponent<DamageableComponent>(uid);
        });

        await pair.RunTicksSync(3);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.Deleted(marauder), Is.True);
            Assert.That(em.Deleted(marauderMind), Is.False);
            var remains = server.System<EntityLookupSystem>().GetEntitiesInRange(coords, 1.5f)
                .Count(e => em.GetComponent<MetaDataComponent>(e).EntityPrototype?.ID == "SunriseFallenArmor");
            Assert.That(remains, Is.EqualTo(1));
        });

        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Проверяет апгрейд боргов (обычный/дереликт), защиту от Emag/IonStorm, замок панели, встроенное копьё, сосуд/позитронник и высыпание предметов модулей.
    /// </summary>
    [Test]
    public async Task BorgUpgradeSoulVesselAndSpillTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var cultistSys = server.System<ClockworkCultistSystem>();
        var mindSys = server.System<SharedMindSystem>();
        var rolesSys = server.System<SharedRoleSystem>();
        var lawSys = server.System<SiliconLawSystem>();
        var emagSys = server.System<EmagSystem>();
        var chargesSys = server.System<SharedChargesSystem>();
        var wiresSys = server.System<SharedWiresSystem>();
        var lockSys = server.System<LockSystem>();
        var containerSys = server.System<SharedContainerSystem>();
        var borgSys = server.System<SharedBorgSystem>();
        var upgradeSys = server.System<ClockworkBorgUpgradeSystem>();
        var handsSys = server.System<SharedHandsSystem>();
        var slotsSys = server.System<ItemSlotsSystem>();
        var storageSys = server.System<SharedStorageSystem>();
        var gunSys = server.System<SharedGunSystem>();
        var interactSys = server.System<SharedInteractionSystem>();
        var mobStateSys = server.System<MobStateSystem>();
        var xformSys = server.System<SharedTransformSystem>();
        var map = await pair.CreateTestMap();
        var coords = map.GridCoords;

        EntityUid borg = default, regBorg = default, spear = default, target = default, headset = default;
        EntityUid cultist = default;

        await server.WaitAssertion(() =>
        {
            cultist = em.SpawnEntity("MobHuman", coords);
            var nonCultist = em.SpawnEntity("MobHuman", coords.Offset(new Vector2(1, 0)));
            Assert.That(cultistSys.TryConvertCultist(cultist, giveConversionItem: false), Is.True);

            // 1. Отказы апгрейда (закрытая панель, мёртвый, когскараб) и успешный апгрейд обычного + дереликт борга.
            borg = em.SpawnEntity("BorgChassisGeneric", coords);
            var closedUpgrade = em.SpawnEntity("SunriseBorgUpgradeClockwork", coords);
            interactSys.InteractUsing(cultist, closedUpgrade, borg, coords);
            Assert.That(em.HasComponent<ClockworkBorgComponent>(borg), Is.False);

            var deadBorg = em.SpawnEntity("BorgChassisGeneric", coords);
            lockSys.Unlock(deadBorg, cultist);
            wiresSys.TogglePanel(deadBorg, em.GetComponent<WiresPanelComponent>(deadBorg), true, cultist);
            mobStateSys.ChangeMobState(deadBorg, MobState.Dead);
            interactSys.InteractUsing(cultist, closedUpgrade, deadBorg, coords);
            Assert.That(em.HasComponent<ClockworkBorgComponent>(deadBorg), Is.False);

            var scarab = em.SpawnEntity("SunriseMobCogscarab", coords);
            interactSys.InteractUsing(cultist, closedUpgrade, scarab, coords);
            Assert.That(em.HasComponent<ClockworkBorgComponent>(scarab), Is.False);

            lockSys.Unlock(borg, cultist);
            var panel = em.GetComponent<WiresPanelComponent>(borg);
            wiresSys.TogglePanel(borg, panel, true, cultist);
            interactSys.InteractUsing(cultist, closedUpgrade, borg, coords);
            Assert.That(em.IsQueuedForDeletion(closedUpgrade), Is.True);
            Assert.That(em.GetComponent<TypingIndicatorComponent>(borg).TypingIndicatorPrototype.Id, Is.EqualTo("SunriseClock"));
            Assert.That(panel.Open, Is.False);
            Assert.That(em.GetComponent<LockComponent>(borg).Locked, Is.True);
            Assert.That(em.HasComponent<ClockworkBorgComponent>(borg), Is.True);
            Assert.That(em.HasComponent<BlockLawChangeComponent>(borg), Is.True);

            // Защита от Emag, EmagFREE и IonStormLawsEvent.
            var emag = em.SpawnEntity("Emag", coords);
            var emagBefore = chargesSys.GetCurrentCharges((emag, em.GetComponent<LimitedChargesComponent>(emag)));
            Assert.That(emagSys.TryEmagEffect(emag, nonCultist, borg), Is.False);
            Assert.That(chargesSys.GetCurrentCharges((emag, em.GetComponent<LimitedChargesComponent>(emag))), Is.EqualTo(emagBefore));
            var ionEv = new IonStormLawsEvent(lawSys.GetLawset("Crewsimov"));
            em.EventBus.RaiseLocalEvent(borg, ref ionEv);
            Assert.That(lawSys.GetLaws(borg).Laws[0].LawString, Is.EqualTo("ratvar-law-0"));

            // Переключение замка панели незачарованной плитой.
            var slab = em.SpawnEntity("SunriseClockworkSlab", coords);
            interactSys.InteractUsing(nonCultist, slab, borg, coords);
            Assert.That(em.GetComponent<LockComponent>(borg).Locked, Is.True);
            interactSys.InteractUsing(cultist, slab, borg, coords);
            Assert.That(em.GetComponent<LockComponent>(borg).Locked, Is.False);
            wiresSys.TogglePanel(borg, panel, true, cultist);
            interactSys.InteractUsing(cultist, slab, borg, coords);
            Assert.That(em.GetComponent<LockComponent>(borg).Locked, Is.True);
            Assert.That(panel.Open, Is.False);

            // 2. Встроенное копьё: Confuse и Disable расходуют чару при ударе.
            var chassis = em.GetComponent<BorgChassisComponent>(borg);
            borgSys.SetActive((borg, chassis), true);
            var combatModule = chassis.ModuleContainer.ContainedEntities
                .Single(m => em.GetComponent<MetaDataComponent>(m).EntityPrototype?.ID == "SunriseBorgModuleClockworkCombat");
            borgSys.SelectModule((borg, chassis), combatModule);
            Assert.That(handsSys.TryGetHeldItem(borg, $"{em.GetNetEntity(combatModule)}-hand-2", out var integratedSpear), Is.True);
            spear = integratedSpear!.Value;
            target = em.SpawnEntity("MobHuman", coords.Offset(new Vector2(0.75f, 0)));
            headset = em.SpawnEntity("ClothingHeadsetGrey", coords.Offset(new Vector2(0.75f, 0)));
            Assert.That(handsSys.TryPickupAnyHand(target, headset), Is.True);
            server.System<SharedCombatModeSystem>().SetInCombatMode(borg, true);
            var enchantSys = server.System<ClockworkItemEnchantSystem>();
            var enchantable = em.GetComponent<EnchantableItemComponent>(spear);

            Assert.That(enchantSys.TryApplyEnchant((spear, enchantable), "ClockworkEnchantSpearConfuse", borg), Is.True);
            Assert.That(server.System<SharedMeleeWeaponSystem>().AttemptLightAttack(borg, spear, em.GetComponent<MeleeWeaponComponent>(spear), target), Is.True);
            Assert.That(server.System<StatusEffectsSystem>().HasStatusEffect(target, ConfusionEffectId), Is.True);
            Assert.That(em.HasComponent<ActiveItemEnchantComponent>(spear), Is.False);
        });

        await pair.RunSeconds(1.2f);

        await server.WaitAssertion(() =>
        {
            var enchantSys = server.System<ClockworkItemEnchantSystem>();
            var enchantable = em.GetComponent<EnchantableItemComponent>(spear);
            Assert.That(enchantSys.TryApplyEnchant((spear, enchantable), "ClockworkEnchantSpearDisable", borg), Is.True);
            Assert.That(server.System<SharedMeleeWeaponSystem>().AttemptLightAttack(borg, spear, em.GetComponent<MeleeWeaponComponent>(spear), target), Is.True);
            Assert.That(em.HasComponent<EmpDisabledComponent>(headset), Is.True);
            Assert.That(em.HasComponent<ActiveItemEnchantComponent>(spear), Is.False);

            var chassis = em.GetComponent<BorgChassisComponent>(borg);
            var toolsModule = chassis.ModuleContainer.ContainedEntities
                .Single(m => em.GetComponent<MetaDataComponent>(m).EntityPrototype?.ID == "SunriseBorgModuleClockworkTools");
            borgSys.SelectModule((borg, chassis), toolsModule);
            Assert.That(handsSys.EnumerateHeld(borg).Any(item =>
                em.GetComponent<MetaDataComponent>(item).EntityPrototype?.ID == "trayScanner"), Is.True);

            // 3. Сборка/разборка сосудом, замена MMI на сосуд при полном апгрейде и снятие культа при гибели с обычным мозгом.
            var ticker = server.System<GameTicker>();
            var ruleEntity = ticker.AddGameRule(RulePrototype);
            ticker.StartGameRule(ruleEntity);
            var rule = em.GetComponent<ClockworkCultRuleComponent>(ruleEntity);
            rule.NeedHeartPowerCostRatio = 0;
            var initialPower = rule.ClockworkPower;
            regBorg = em.SpawnEntity("BorgChassisGeneric", coords);
            var regChassis = em.GetComponent<BorgChassisComponent>(regBorg);
            lockSys.Unlock(regBorg, cultist);
            wiresSys.TogglePanel(regBorg, em.GetComponent<WiresPanelComponent>(regBorg), true, cultist);
            var mmi = em.SpawnEntity("MMI", coords);
            var (regMind, _) = mindSys.CreateMind(null, "RegBrain");
            mindSys.TransferTo(regMind, mmi, ghostCheckOverride: true);
            Assert.That(containerSys.Insert(mmi, regChassis.BrainContainer), Is.True);
            var regUpgrade = em.SpawnEntity("SunriseBorgUpgradeClockwork", coords);
            interactSys.InteractUsing(cultist, regUpgrade, regBorg, coords);
            Assert.That(regChassis.BrainEntity, Is.Not.Null.And.Not.EqualTo(mmi));
            var replVessel = regChassis.BrainEntity!.Value;
            Assert.That(em.GetComponent<MetaDataComponent>(replVessel).EntityPrototype?.ID, Is.EqualTo("SunriseSoulVessel"));
            Assert.That(rolesSys.MindHasRole<ClockworkCultistRoleComponent>(regMind), Is.True);
            Assert.That(rule.ClockworkPower, Is.EqualTo(initialPower + 200));

            containerSys.Remove(replVessel, regChassis.BrainContainer, force: true);
            var posibrain = em.SpawnEntity("PositronicBrain", coords);
            mindSys.TransferTo(regMind, posibrain, ghostCheckOverride: true);
            containerSys.Insert(posibrain, regChassis.BrainContainer);
            Assert.That(rolesSys.MindHasRole<ClockworkCultistRoleComponent>(regMind), Is.True);
            mobStateSys.ChangeMobState(regBorg, MobState.Dead);
            Assert.That(em.HasComponent<ClockworkCultistComponent>(regBorg), Is.False);
            Assert.That(rolesSys.MindHasRole<ClockworkCultistRoleComponent>(regMind), Is.False);

            var spillBorg = em.SpawnEntity("BorgChassisGeneric", coords);
            var spillChassis = em.GetComponent<BorgChassisComponent>(spillBorg);
            var storedMod = em.SpawnEntity("BorgModuleConstruction", coords);
            var heldMod = em.SpawnEntity("BorgModuleCable", coords);
            var miningMod = em.SpawnEntity("BorgModuleMining", coords);
            var combatMod = em.SpawnEntity("BorgModuleCombatAdvanced", coords);
            var sheet = em.SpawnEntity("SheetSteel1", coords);
            var ore = em.SpawnEntity("SteelOre1", coords);
            var cartridge = em.SpawnEntity("CartridgeRifleAP", coords);

            borgSys.SetActive((spillBorg, spillChassis), true);
            borgSys.InsertModule((spillBorg, spillChassis), storedMod);
            borgSys.InsertModule((spillBorg, spillChassis), heldMod);
            borgSys.InsertModule((spillBorg, spillChassis), miningMod);
            borgSys.InsertModule((spillBorg, spillChassis), combatMod);
            borgSys.SelectModule((spillBorg, spillChassis), storedMod);
            Assert.That(handsSys.TryPickup(spillBorg, sheet, $"{em.GetNetEntity(storedMod)}-hand-0", animate: false), Is.True);
            borgSys.SelectModule((spillBorg, spillChassis), miningMod);
            Assert.That(handsSys.TryGetHeldItem(spillBorg, $"{em.GetNetEntity(miningMod)}-hand-3", out var oreBag), Is.True);
            Assert.That(storageSys.Insert(oreBag!.Value, ore, out _), Is.True);
            borgSys.SelectModule((spillBorg, spillChassis), combatMod);
            Assert.That(handsSys.TryGetHeldItem(spillBorg, $"{em.GetNetEntity(combatMod)}-hand-1", out var rifle), Is.True);
            var ammoProv = em.GetComponent<BallisticAmmoProviderComponent>(rifle!.Value);
            gunSys.SetBallisticUnspawned((rifle.Value, ammoProv), ammoProv.Capacity - 1);
            Assert.That(gunSys.TryBallisticInsert((rifle.Value, ammoProv), cartridge, spillBorg), Is.True);
            Assert.That(handsSys.TryGetHeldItem(spillBorg, $"{em.GetNetEntity(combatMod)}-hand-3", out var projector), Is.True);
            var integratedCell = slotsSys.GetItemOrNull(projector!.Value, "cell_slot");
            borgSys.SelectModule((spillBorg, spillChassis), heldMod);
            Assert.That(handsSys.TryGetActiveItem(spillBorg, out var heldCable), Is.True);

            mindSys.TransferTo(mindSys.CreateMind(null, "Wave"), spillBorg);
            Assert.That(upgradeSys.TryConvertBorgFull((spillBorg, spillChassis)), Is.True);
            Assert.That(rule.ClockworkPower, Is.EqualTo(initialPower + 200));
            em.DeleteEntity(ruleEntity);
            Assert.That(containerSys.TryGetContainingContainer(oreBag.Value, out var bagContainer), Is.True);
            Assert.That(bagContainer?.Owner, Is.EqualTo(miningMod));
            Assert.That(slotsSys.GetItemOrNull(projector.Value, "cell_slot"), Is.EqualTo(integratedCell));
            foreach (var item in new[] { sheet, heldCable!.Value, ore, cartridge })
            {
                Assert.That(containerSys.TryGetContainingContainer(item, out _), Is.False);
                Assert.That(xformSys.GetMapCoordinates(item), Is.EqualTo(xformSys.GetMapCoordinates(spillBorg)));
            }
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task EmptyCoreWaitsForLiveAiAndRespectsStationBoundary()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var first = await pair.CreateTestMap();
        var other = await pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            // Две независимые станции находятся на одной карте.
            server.System<SharedTransformSystem>().SetCoordinates(other.Grid,
                new EntityCoordinates(first.MapUid, 40, 0));
            foreach (var grid in new[] { first.Grid, other.Grid })
            {
                var station = em.SpawnEntity(null, new EntityCoordinates(grid, 0, 0));
                em.AddComponent<StationDataComponent>(station);
                server.System<StationSystem>().AddGridToStation(station, grid);
            }

            ClockworkTestSetup.EnsureFloor(server.System<SharedMapSystem>(),
                server.ResolveDependency<ITileDefinitionManager>(), first.Grid, first.GridCoords, 5);
            var core = em.SpawnEntity("PlayerStationAiEmpty", first.GridCoords);
            var source = em.SpawnEntity("MobHuman", first.GridCoords);
            em.EnsureComponent<ClockworkCultistComponent>(source);
            var local = em.SpawnEntity("BorgChassisGeneric", first.GridCoords.Offset(new Vector2(4, 0)));
            var protectedBorg = em.SpawnEntity("BorgChassisGeneric", first.GridCoords.Offset(new Vector2(4, 1)));
            em.EnsureComponent<BlockLawChangeComponent>(protectedBorg);
            var remote = em.SpawnEntity("BorgChassisGeneric", other.GridCoords);
            var containers = server.System<SharedContainerSystem>();
            var slot = containers.GetContainer(core, StationAiCoreComponent.Container);

            em.EventBus.RaiseEvent(EventSource.Local, new ClockworkReconstructionEvent(
                first.GridCoords, 1f, source, "SunriseClockworkReconstructionPenalty"));
            Assert.That(em.HasComponent<ClockworkPendingAiCoreComponent>(core), Is.True);
            Assert.That(em.HasComponent<ClockworkConvertedAiCoreComponent>(core), Is.False);
            Assert.That(em.HasComponent<BlockLawChangeComponent>(core), Is.False);
            Assert.That(em.HasComponent<StationAiTurretControllerComponent>(core), Is.False);
            Assert.That(em.HasComponent<ClockworkCultistComponent>(local), Is.False);

            var dead = em.SpawnEntity("StationAiBrain", first.GridCoords);
            em.RemoveComponent<InputMoverComponent>(dead);
            server.System<MobStateSystem>().ChangeMobState(dead, MobState.Dead);
            Assert.That(containers.Insert(dead, slot), Is.True);
            Assert.That(em.HasComponent<ClockworkConvertedAiCoreComponent>(core), Is.False);
            Assert.That(em.HasComponent<ClockworkCultistComponent>(local), Is.False);
            containers.Remove(dead, slot, force: true);

            var brain = em.SpawnEntity("StationAiBrain", first.GridCoords);
            em.RemoveComponent<InputMoverComponent>(brain);
            Assert.That(containers.Insert(brain, slot), Is.True);
            Assert.That(em.HasComponent<ClockworkPendingAiCoreComponent>(core), Is.False);
            Assert.That(em.HasComponent<ClockworkConvertedAiCoreComponent>(core), Is.True);
            Assert.That(em.HasComponent<ClockworkCultistComponent>(brain), Is.True);
            Assert.That(em.HasComponent<ClockworkCultistComponent>(local), Is.True);
            Assert.That(em.HasComponent<ClockworkCultistComponent>(protectedBorg), Is.False);
            Assert.That(em.HasComponent<ClockworkCultistComponent>(remote), Is.False);
        });

        await server.WaitPost(() => em.DeleteEntity(first.MapUid));
        await pair.CleanReturnAsync();
    }

    /// <summary>
    /// Проверяет Midas Touch по киборгу (слабая конверсия, блокировка выбора типа до конверсии в латунь), ИИ (каскад, перенос ядра, мёртвое ядро) и отмену при деконверсии.
    /// </summary>
    [Test]
    public async Task MidasTouchBorgAndStationAiTest()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var cultistSys = server.System<ClockworkCultistSystem>();
        var enchantSys = server.System<ClockworkItemEnchantSystem>();
        var lawSys = server.System<SiliconLawSystem>();
        var emagSys = server.System<EmagSystem>();
        var chargesSys = server.System<SharedChargesSystem>();
        var containerSys = server.System<SharedContainerSystem>();
        var mobStateSys = server.System<MobStateSystem>();
        var mindSys = server.System<SharedMindSystem>();
        var handsSys = server.System<SharedHandsSystem>();
        var interactSys = server.System<SharedInteractionSystem>();
        var lockSys = server.System<LockSystem>();
        var wiresSys = server.System<SharedWiresSystem>();
        var map = await pair.CreateTestMap();
        var coords = map.GridCoords;

        EntityUid cultist = default, midasBorg = default, weakBrain = default, borgAura = default;
        EntityUid ruleEntity = default;
        ClockworkCultRuleComponent rule = default!;
        var initialPower = 0;
        EntityUid aiCore = default, aiBrain = default, aiAura = default;
        EntityUid stationBorg = default, deadBorg = default, scarab = default, syndieBorg = default, derelictBorg = default;
        EntityUid cancelledBorg = default;

        await server.WaitAssertion(() =>
        {
            var ticker = server.System<GameTicker>();
            ruleEntity = ticker.AddGameRule(RulePrototype);
            ticker.StartGameRule(ruleEntity);
            rule = em.GetComponent<ClockworkCultRuleComponent>(ruleEntity);
            // В этом тесте измеряем начисление до отдельного списания за цель Сердца.
            rule.NeedHeartPowerCostRatio = 0;
            initialPower = rule.ClockworkPower;
            cultist = em.SpawnEntity("MobHuman", coords);
            Assert.That(cultistSys.TryConvertCultist(cultist, giveConversionItem: false), Is.True);

            // 1. Слабая конверсия борга с мозгом.
            midasBorg = em.SpawnEntity("BorgChassisGeneric", coords.Offset(new Vector2(1, 0)));
            weakBrain = em.SpawnEntity("PositronicBrain", coords);
            var (weakMind, _) = mindSys.CreateMind(null, "WeakBorg");
            mindSys.TransferTo(weakMind, weakBrain, ghostCheckOverride: true);
            lockSys.Unlock(midasBorg, cultist);
            wiresSys.TogglePanel(midasBorg, em.GetComponent<WiresPanelComponent>(midasBorg), true, cultist);
            containerSys.Insert(weakBrain, em.GetComponent<BorgChassisComponent>(midasBorg).BrainContainer);

            borgAura = em.SpawnEntity("SunriseTouchSpellMidas", coords);
            em.GetComponent<SunriseTouchSpellMidasComponent>(borgAura).SiliconConvertDelay = TimeSpan.FromSeconds(0.3);
            Assert.That(handsSys.TryPickupAnyHand(cultist, borgAura), Is.True);
            interactSys.InteractUsing(cultist, borgAura, midasBorg, em.GetComponent<TransformComponent>(midasBorg).Coordinates);

            // 2. Станционный ИИ и каскад.
            aiCore = em.SpawnEntity("PlayerStationAi", coords.Offset(new Vector2(0, 1)));
            aiBrain = em.SpawnEntity("StationAiBrain", coords);
            var (aiMind, _) = mindSys.CreateMind(null, "Station AI");
            mindSys.TransferTo(aiMind, aiBrain, ghostCheckOverride: true);
            containerSys.Insert(aiBrain, containerSys.GetContainer(aiCore, StationAiCoreComponent.Container));

            stationBorg = em.SpawnEntity("BorgChassisGeneric", coords.Offset(new Vector2(2, 0)));
            deadBorg = em.SpawnEntity("BorgChassisGeneric", coords.Offset(new Vector2(2, 1)));
            mobStateSys.ChangeMobState(deadBorg, MobState.Dead);
            scarab = em.SpawnEntity("SunriseMobCogscarab", coords.Offset(new Vector2(2, -1)));
            syndieBorg = em.SpawnEntity("BorgChassisSyndicateAssault", coords.Offset(new Vector2(-2, 0)));
            derelictBorg = em.SpawnEntity("JanitorBorgChassisDerelict", coords.Offset(new Vector2(-2, 1)));

        });

        await pair.RunSeconds(0.5f);

        await server.WaitAssertion(() =>
        {
            aiAura = em.SpawnEntity("SunriseTouchSpellMidas", coords);
            em.GetComponent<SunriseTouchSpellMidasComponent>(aiAura).SiliconConvertDelay = TimeSpan.FromSeconds(0.3);
            Assert.That(handsSys.TryPickupAnyHand(cultist, aiAura), Is.True);
            interactSys.InteractUsing(cultist, aiAura, aiCore, em.GetComponent<TransformComponent>(aiCore).Coordinates);
        });
        await pair.RunSeconds(0.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<ClockworkCultistComponent>(midasBorg), Is.True);
            Assert.That(em.HasComponent<ClockworkBorgComponent>(midasBorg), Is.False);
            Assert.That(lawSys.GetLaws(midasBorg).Laws.Count, Is.EqualTo(4));

            // Изъятие мозга откатывает слабую конверсию.
            containerSys.Remove(weakBrain, em.GetComponent<BorgChassisComponent>(midasBorg).BrainContainer, force: true);
            Assert.That(em.HasComponent<ClockworkCultistComponent>(midasBorg), Is.False);
            Assert.That(em.HasComponent<BlockLawChangeComponent>(midasBorg), Is.False);

            Assert.That(rule.ClockworkPower, Is.EqualTo(initialPower + 400));

            // Блокировка обычного выбора типа на BorgChassisSelectable до BorgToggleSelectTypeEvent.
            var unspecBorg = em.SpawnEntity("BorgChassisSelectable", coords);
            var unspecChassis = em.GetComponent<BorgChassisComponent>(unspecBorg);
            var posibrain = em.SpawnEntity("PositronicBrain", coords);
            Assert.That(containerSys.Insert(posibrain, unspecChassis.BrainContainer), Is.True);
            var chassisUi = server.System<SharedUserInterfaceSystem>();
            Assert.That(chassisUi.TryOpenUi(unspecBorg, BorgSwitchableTypeUiKey.SelectBorgType, unspecBorg), Is.True);
            em.EventBus.RaiseEvent(EventSource.Local, new ConvertSiliconToClockworkEvent(unspecBorg, cultist));
            chassisUi.RaiseUiMessage(unspecBorg, BorgSwitchableTypeUiKey.SelectBorgType,
                new BorgSelectTypeMessage("engineering") { Entity = em.GetNetEntity(unspecBorg), Actor = unspecBorg });
            Assert.That(em.GetComponent<BorgSwitchableTypeComponent>(unspecBorg).SelectedBorgType, Is.Null);
            em.EventBus.RaiseLocalEvent(unspecBorg, new BorgToggleSelectTypeEvent { Performer = unspecBorg });
            Assert.That(em.HasComponent<ClockworkBorgComponent>(unspecBorg), Is.True);
            Assert.That(em.HasComponent<ClockworkSoulVesselComponent>(unspecChassis.BrainEntity!.Value), Is.True);

            // ИИ и каскад на станционных боргов.
            Assert.That(em.HasComponent<ClockworkConvertedAiCoreComponent>(aiCore), Is.True);
            Assert.That(em.HasComponent<ClockworkCultistComponent>(aiBrain), Is.True);
            Assert.That(em.GetComponent<CollectiveMindComponent>(aiBrain).Minds, Does.Contain(ClockworkMindId));
            var emag = em.SpawnEntity("Emag", coords);
            var chargesBefore = chargesSys.GetCurrentCharges((emag, em.GetComponent<LimitedChargesComponent>(emag)));
            Assert.That(emagSys.TryEmagEffect(emag, cultist, aiCore), Is.False);
            Assert.That(chargesSys.GetCurrentCharges((emag, em.GetComponent<LimitedChargesComponent>(emag))), Is.EqualTo(chargesBefore));

            Assert.That(em.HasComponent<ClockworkCultistComponent>(stationBorg), Is.True);
            Assert.That(em.HasComponent<ClockworkCultistComponent>(deadBorg), Is.False);
            Assert.That(em.HasComponent<BlockLawChangeComponent>(scarab), Is.False);
            Assert.That(em.HasComponent<ClockworkCultistComponent>(syndieBorg), Is.False);
            Assert.That(em.HasComponent<ClockworkCultistComponent>(derelictBorg), Is.False);

            // Перенос ядра ИИ и превращение мёртвого ядра в оболочку мародёра.
            var newAiCore = em.SpawnEntity("PlayerStationAiEmpty", coords.Offset(new Vector2(0, -1)));
            var oldSlot = containerSys.GetContainer(aiCore, StationAiCoreComponent.Container);
            var newSlot = containerSys.GetContainer(newAiCore, StationAiCoreComponent.Container);
            containerSys.Remove(aiBrain, oldSlot, force: true);
            Assert.That(em.HasComponent<ClockworkConvertedAiCoreComponent>(aiCore), Is.True);
            containerSys.Insert(aiBrain, newSlot);
            Assert.That(em.HasComponent<ClockworkConvertedAiCoreComponent>(newAiCore), Is.True);
            containerSys.Remove(aiBrain, newSlot, force: true);
            containerSys.Insert(aiBrain, oldSlot);

            mobStateSys.ChangeMobState(aiBrain, MobState.Dead);
            var shellAura = em.SpawnEntity("SunriseTouchSpellMidas", coords);
            Assert.That(handsSys.TryPickupAnyHand(cultist, shellAura), Is.True);
            Assert.That(enchantSys.TryApplyMidasTouch(shellAura, aiCore, cultist), Is.True);
            Assert.That(em.IsQueuedForDeletion(aiCore), Is.True);
            Assert.That(em.EntityQuery<MarauderShellComponent>(), Is.Not.Empty);

            // Мидас превращает даже ожидающее ИИ ядро в оболочку без каскада.
            var empty = em.SpawnEntity("PlayerStationAiEmpty", coords);
            em.EventBus.RaiseEvent(EventSource.Local, new ConvertSiliconToClockworkEvent(empty, cultist));
            Assert.That(em.HasComponent<ClockworkPendingAiCoreComponent>(empty), Is.True);
            var emptyAura = em.SpawnEntity("SunriseTouchSpellMidas", coords);
            Assert.That(handsSys.TryPickupAnyHand(cultist, emptyAura), Is.True);
            Assert.That(enchantSys.TryApplyMidasTouch(emptyAura, empty, cultist), Is.True);
            em.DeleteEntity(emptyAura);
            Assert.That(em.IsQueuedForDeletion(empty), Is.True);
            Assert.That(em.HasComponent<ClockworkConvertedAiCoreComponent>(empty), Is.False);

            // Отмена Midas Touch по боргу при деконверсии культиста в процессе.
            cancelledBorg = em.SpawnEntity("BorgChassisGeneric", coords.Offset(new Vector2(1, -1)));
            var cancelledAura = em.SpawnEntity("SunriseTouchSpellMidas", coords);
            em.GetComponent<SunriseTouchSpellMidasComponent>(cancelledAura).SiliconConvertDelay = TimeSpan.FromSeconds(0.5);
            Assert.That(handsSys.TryPickupAnyHand(cultist, cancelledAura), Is.True);
            interactSys.InteractUsing(cultist, cancelledAura, cancelledBorg, em.GetComponent<TransformComponent>(cancelledBorg).Coordinates);
        });

        await pair.RunSeconds(0.2f);
        await server.WaitPost(() => Assert.That(cultistSys.TryDeconvertCultist(cultist), Is.True));
        await pair.RunSeconds(0.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<ClockworkCultistComponent>(cancelledBorg), Is.False);
            Assert.That(rule.ClockworkPower, Is.EqualTo(initialPower + 400));
            em.DeleteEntity(ruleEntity);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task VesselAcceptsBrainAfterHumanGib()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var minds = server.System<SharedMindSystem>();
        var capture = server.System<SoulCaptureSystem>();
        EntityUid brain = default, vessel = default, mind = default;

        await server.WaitPost(() =>
        {
            var victim = em.SpawnEntity("MobHuman", map.GridCoords);
            mind = minds.CreateMind(null, "Жертва").Owner;
            minds.TransferTo(mind, victim);
            var giblets = server.System<Content.Shared.Gibbing.GibbingSystem>().Gib(victim);
            brain = giblets.Single(uid => em.HasComponent<Content.Shared.Body.Components.BrainComponent>(uid));
        });
        await pair.RunTicksSync(3);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.GetComponent<MindComponent>(mind).OwnedEntity, Is.EqualTo(brain));
            var user = em.SpawnEntity("MobHuman", map.GridCoords);
            em.EnsureComponent<ClockworkCultistComponent>(user);
            vessel = em.SpawnEntity("SunriseSoulVessel", map.GridCoords);
            Assert.That(capture.CanCaptureSoul((vessel, null), user, brain, out var isBrain), Is.True);
            Assert.That(isBrain, Is.True);
            Assert.That(capture.TryCaptureSoul((vessel, null), user, brain), Is.True);
            Assert.That(capture.TryCaptureSoul((vessel, null), user, brain), Is.False);
        });
        await pair.RunTicksSync(3);
        await server.WaitAssertion(() =>
        {
            Assert.That(em.Deleted(brain), Is.True);
            Assert.That(em.HasComponent<GhostTakeoverAvailableComponent>(vessel), Is.True);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task ConvertSiliconEventPropagatesToParentAiBorgsOnly()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        var containers = server.System<SharedContainerSystem>();
        EntityUid coreA = default, brainA = default, brainB = default, borgA = default, borgB = default;

        await server.WaitPost(() =>
        {
            SunriseTestHelpers.EnsureFloor(server.System<SharedMapSystem>(),
                server.ResolveDependency<ITileDefinitionManager>(), map.Grid, map.GridCoords, 7);
            var station = em.SpawnEntity(null, map.GridCoords);
            em.AddComponent<StationDataComponent>(station);
            server.System<StationSystem>().AddGridToStation(station, map.Grid);

            coreA = em.SpawnEntity("PlayerStationAiEmpty", map.GridCoords.Offset(new Vector2(-5, 0)));
            brainA = em.SpawnEntity("StationAiBrain", map.GridCoords);
            em.RemoveComponent<InputMoverComponent>(brainA);
            containers.Insert(brainA, containers.GetContainer(coreA, StationAiCoreComponent.Container));

            var coreB = em.SpawnEntity("PlayerStationAiEmpty", map.GridCoords.Offset(new Vector2(5, 0)));
            brainB = em.SpawnEntity("StationAiBrain", map.GridCoords);
            em.RemoveComponent<InputMoverComponent>(brainB);
            containers.Insert(brainB, containers.GetContainer(coreB, StationAiCoreComponent.Container));

            borgA = em.SpawnEntity("PlayerBorgBattery", map.GridCoords.Offset(new Vector2(-3, 0)));
            borgB = em.SpawnEntity("BorgChassisGeneric", map.GridCoords.Offset(new Vector2(3, 0)));
        });
        await pair.RunTicksSync(3);

        await server.WaitPost(() =>
            em.EventBus.RaiseEvent(EventSource.Local, new ConvertSiliconToClockworkEvent(coreA, brainA)));
        await server.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<ClockworkCultistComponent>(borgA), Is.True);
            Assert.That(em.HasComponent<ClockworkCultistComponent>(borgB), Is.False);
            Assert.That(em.HasComponent<ClockworkCultistComponent>(brainB), Is.False);
            var late = em.SpawnEntity("PlayerBorgBattery", map.GridCoords.Offset(new Vector2(-6, 0)));
            Assert.That(server.System<StationAiBorgParentSystem>().ResolveParent(late), Is.EqualTo(brainB));
            Assert.That(em.HasComponent<ClockworkCultistComponent>(late), Is.False);
        });
        await pair.CleanReturnAsync();
    }
}
