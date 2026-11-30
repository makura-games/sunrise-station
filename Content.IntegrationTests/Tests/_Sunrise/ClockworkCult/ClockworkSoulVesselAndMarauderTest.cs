using Content.Shared._Sunrise.ClockworkCult.ItemEnchant;
using Content.Shared._Sunrise.Weapons.Melee.Events;
using System.Linq;
using System.Numerics;
using Content.Server._Sunrise.ClockworkCult;
using Content.Server.Ghost.Roles;
using Content.Server.Ghost.Roles.Components;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.ItemEnchant;
using Content.Shared.Actions.Components;
using Content.Shared.Bible.Components;
using Content.Shared.Chat.TypingIndicator;
using Content.Shared.CombatMode;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.DoAfter;
using Content.Shared.Ghost;
using Content.Shared.Ghost.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Components;
using Content.Shared.Interaction.Events;
using Content.Shared.Mind;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Components;
using Content.Shared.NameIdentifier;
using Content.Shared.Overlays;
using Content.Shared.Projectiles;
using Content.Shared.Speech;
using Content.Shared.Tag;
using Content.Shared.Verbs;
using Content.Shared.Weapons.Hitscan.Events;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Reflect;
using Robust.Server.GameObjects;
using Robust.Server.Player;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.ClockworkCult;

[TestFixture]
public sealed class ClockworkSoulVesselAndMarauderTest
{
    private static readonly ProtoId<TagPrototype> CannotSuicideTag = "CannotSuicide";

    [Test]
    public async Task SoulVesselUseAndGhostTakeoverTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, DummyTicker = false });
        var server = pair.Server;
        var entMan = server.EntMan;
        var cultistSys = server.System<ClockworkCultistSystem>();
        var mindSys = server.System<SharedMindSystem>();
        var tagSys = server.System<TagSystem>();
        var verbSys = server.System<SharedVerbSystem>();
        var ghostRoleSys = server.System<GhostRoleSystem>();
        var handsSys = server.System<SharedHandsSystem>();
        var interactSys = server.System<SharedInteractionSystem>();
        var playerMan = server.ResolveDependency<IPlayerManager>();

        var mapData = await pair.CreateTestMap();
        var coords = mapData.MapCoords;

        EntityUid cultist = default;
        EntityUid nonCultist = default;
        EntityUid vessel = default;
        EntityUid offlineVessel = default;
        EntityUid offlineBrain = default;

        await server.WaitAssertion(() =>
        {
            cultist = entMan.SpawnEntity("MobHuman", coords);
            Assert.That(cultistSys.TryConvertCultist(cultist, giveConversionItem: false), Is.True);

            nonCultist = entMan.SpawnEntity("MobHuman", coords.Offset(new Vector2(1f, 0f)));
            vessel = entMan.SpawnEntity("SunriseSoulVessel", coords);

            // Проверяем компоненты из эталона позитронного мозга + InputMover (без ошибки WASD)
            Assert.That(entMan.HasComponent<SpeechComponent>(vessel), Is.True);
            Assert.That(entMan.HasComponent<TypingIndicatorComponent>(vessel), Is.True);
            Assert.That(entMan.HasComponent<ActionsComponent>(vessel), Is.True);
            Assert.That(entMan.HasComponent<DoAfterComponent>(vessel), Is.True);
            Assert.That(entMan.HasComponent<NameIdentifierComponent>(vessel), Is.True);
            Assert.That(entMan.HasComponent<InputMoverComponent>(vessel), Is.True);
            Assert.That(entMan.HasComponent<BlockMovementComponent>(vessel), Is.True);
            Assert.That(tagSys.HasTag(vessel, CannotSuicideTag), Is.True);

            // Не-культист не может активировать ToggleableGhostRole и не видит глагол остановки поиска
            interactSys.InteractHand(nonCultist, vessel);
            Assert.That(entMan.HasComponent<GhostTakeoverAvailableComponent>(vessel), Is.False);

            // Культист запускает поиск, но не-культист не видит StopSearchVerb
            Assert.That(handsSys.TryPickupAnyHand(cultist, vessel), Is.True);
            Assert.That(interactSys.UseInHandInteraction(cultist, vessel, checkCanInteract: false), Is.True);
            Assert.That(entMan.HasComponent<GhostTakeoverAvailableComponent>(vessel), Is.True);

            var toggleable = entMan.GetComponent<ToggleableGhostRoleComponent>(vessel);
            var stopText = Loc.GetString(toggleable.StopSearchVerbText);
            var nonCultVerbs = verbSys.GetLocalVerbs(vessel, nonCultist, typeof(ActivationVerb));
            Assert.That(nonCultVerbs.Any(v => v.Text == stopText), Is.False);

            // Нельзя захватывать душу в уже ищущий сосуд
            offlineBrain = entMan.SpawnEntity("PositronicBrain", coords.Offset(new Vector2(0f, 1f)));
            var (offMindId, _) = mindSys.CreateMind(null, "Offline Brain");
            mindSys.TransferTo(offMindId, offlineBrain);
            Assert.That(interactSys.InteractUsing(cultist, vessel, offlineBrain, entMan.GetComponent<TransformComponent>(offlineBrain).Coordinates, checkCanInteract: false), Is.False);

            // Захват мозга с оффлайн-Mind за 4 с в чистый сосуд: HasMind остаётся false, роль открыта для призрака
            handsSys.TryDrop(cultist, vessel, checkActionBlocker: false);
            offlineVessel = entMan.SpawnEntity("SunriseSoulVessel", coords);
            Assert.That(handsSys.TryPickupAnyHand(cultist, offlineVessel), Is.True);
            Assert.That(interactSys.InteractUsing(cultist, offlineVessel, offlineBrain, entMan.GetComponent<TransformComponent>(offlineBrain).Coordinates, checkCanInteract: false), Is.True);
        });

        await pair.RunSeconds(4.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(offlineBrain), Is.True);
            Assert.That(mindSys.TryGetMind(offlineVessel, out _, out _), Is.False);
            Assert.That(entMan.HasComponent<GhostTakeoverAvailableComponent>(offlineVessel), Is.True);
            Assert.That(entMan.TryGetComponent<GhostRoleComponent>(offlineVessel, out var ghostRole), Is.True);

            // Призрак игрока реально вселяется в offlineVessel (роль не забрикана!)
            var playerSession = playerMan.Sessions.First();
            Assert.That(ghostRoleSys.Takeover(playerSession, ghostRole!.Identifier), Is.True);
            Assert.That(mindSys.TryGetMind(offlineVessel, out _, out _), Is.True);
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SoulVesselBodyCaptureAndExorcismTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, DummyTicker = false });
        var server = pair.Server;
        var entMan = server.EntMan;
        var cultistSys = server.System<ClockworkCultistSystem>();
        var mindSys = server.System<SharedMindSystem>();
        var damageSys = server.System<DamageableSystem>();
        var handsSys = server.System<SharedHandsSystem>();
        var interactSys = server.System<SharedInteractionSystem>();
        var lookupSys = server.System<EntityLookupSystem>();
        var playerMan = server.ResolveDependency<IPlayerManager>();

        var mapData = await pair.CreateTestMap();
        var coords = mapData.MapCoords;

        EntityUid cultist = default;
        EntityUid nonCultist = default;
        EntityUid vessel = default;
        EntityUid victim = default;
        EntityUid bible = default;
        EntityUid victimMind = default;
        EntityUid hat = default;

        await server.WaitAssertion(() =>
        {
            cultist = entMan.SpawnEntity("MobHuman", coords);
            Assert.That(cultistSys.TryConvertCultist(cultist, giveConversionItem: false), Is.True);
            nonCultist = entMan.SpawnEntity("MobHuman", coords.Offset(new Vector2(1f, 0f)));

            var playerSession = playerMan.Sessions.First();
            vessel = entMan.SpawnEntity("SunriseSoulVessel", coords);
            Assert.That(handsSys.TryPickupAnyHand(cultist, vessel), Is.True);

            victim = entMan.SpawnEntity("MobHuman", coords.Offset(new Vector2(0f, -1f)));
            hat = entMan.SpawnEntity("ClothingHeadHatGreyFlatcap", coords);
            handsSys.TryPickupAnyHand(victim, hat);

            var (mindId, mindComp) = mindSys.CreateMind(playerSession.UserId, "Live Player");
            victimMind = mindId;
            mindSys.TransferTo(mindId, victim, ghostCheckOverride: true, mind: mindComp);
            var ghost = entMan.SpawnEntity("MobObserver", coords);
            mindSys.Visit(mindId, ghost, mindComp);

            damageSys.TryChangeDamage(victim, new DamageSpecifier { DamageDict = { ["Blunt"] = 250 } }, ignoreResistances: true, ignoreVariance: true);

            Assert.That(interactSys.InteractUsing(cultist, vessel, victim, entMan.GetComponent<TransformComponent>(victim).Coordinates, checkCanInteract: false), Is.True);
        });

        await pair.RunSeconds(9.5f);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(victim), Is.True);
            Assert.That(entMan.Deleted(hat), Is.False); // Предмет сброшен на пол, не удалён
            Assert.That(mindSys.TryGetMind(vessel, out var currentMind, out _), Is.True);
            Assert.That(currentMind, Is.EqualTo(victimMind));
            Assert.That(entMan.HasComponent<ClockworkCultistComponent>(vessel), Is.True);

            var foundAsh = false;
            foreach (var ent in lookupSys.GetEntitiesInRange(coords, 2f))
            {
                if (entMan.GetComponent<MetaDataComponent>(ent).EntityPrototype?.ID == "Ash")
                {
                    foundAsh = true;
                    break;
                }
            }
            Assert.That(foundAsh, Is.True);

            // Перекладываем сосуд на землю, чтобы не-культист мог провести экзорцизм
            handsSys.TryDrop(cultist, vessel, checkActionBlocker: false);

            // Не-культист без BibleUserComponent не может провести экзорцизм
            bible = entMan.SpawnEntity("Bible", coords);
            Assert.That(handsSys.TryPickupAnyHand(nonCultist, bible), Is.True);
            Assert.That(interactSys.InteractUsing(nonCultist, bible, vessel, entMan.GetComponent<TransformComponent>(vessel).Coordinates, checkCanInteract: false), Is.False);

            // Добавляем BibleUserComponent не-культисту -> экзорцизм за 4 с
            entMan.EnsureComponent<BibleUserComponent>(nonCultist);
            Assert.That(interactSys.InteractUsing(nonCultist, bible, vessel, entMan.GetComponent<TransformComponent>(vessel).Coordinates, checkCanInteract: false), Is.True);
        });

        await pair.RunSeconds(4.5f);

        await server.WaitAssertion(() =>
        {
            // Старый сосуд удалён (без дюпа позитронок), а Mind перенесён в новый PositronicBrain
            Assert.That(entMan.Deleted(vessel), Is.True);

            var owner = entMan.GetComponent<MindComponent>(victimMind).OwnedEntity;
            Assert.That(owner, Is.Not.Null);
            Assert.That(entMan.GetComponent<MetaDataComponent>(owner!.Value).EntityPrototype?.ID, Is.EqualTo("PositronicBrain"));
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task MarauderThresholdOnlyBlocksMeleeAndCannotAttackCultists()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var map = await pair.CreateTestMap();
        await server.WaitPost(() =>
        {
            var marauder = em.SpawnEntity("SunriseMobClockworkMarauder", map.GridCoords);
            var ally = em.SpawnEntity("MobHuman", map.GridCoords.Offset(new Vector2(0.5f, 0f)));
            var enemy = em.SpawnEntity("MobHuman", map.GridCoords.Offset(new Vector2(-0.5f, 0f)));
            server.System<ClockworkCultistSystem>().TryConvertCultist(ally, giveConversionItem: false);
            var damage = server.System<DamageableSystem>();
            var weak = new SunriseMeleeDamageEvent(enemy, enemy, new DamageSpecifier { DamageDict = { ["Blunt"] = 7 } });
            em.EventBus.RaiseLocalEvent(marauder, ref weak);
            Assert.That(weak.Cancelled, Is.True);
            var strong = new SunriseMeleeDamageEvent(enemy, enemy, new DamageSpecifier { DamageDict = { ["Blunt"] = 8 } });
            em.EventBus.RaiseLocalEvent(marauder, ref strong);
            Assert.That(strong.Cancelled, Is.False);
            damage.TryChangeDamage(marauder, new DamageSpecifier { DamageDict = { ["Heat"] = 5 } }, ignoreResistances: true, ignoreVariance: true);
            Assert.That(damage.GetTotalDamage(marauder).Float(), Is.GreaterThan(0f));
            var weapon = em.GetComponent<MeleeWeaponComponent>(marauder);
            server.System<SharedCombatModeSystem>().SetInCombatMode(marauder, true);
            Assert.That(server.System<SharedMeleeWeaponSystem>().AttemptLightAttack(marauder, marauder, weapon, ally), Is.False);
            Assert.That(damage.GetTotalDamage(ally).Float(), Is.Zero);
            Assert.That(server.System<SharedMeleeWeaponSystem>().AttemptLightAttack(marauder, marauder, weapon, enemy), Is.True);
            Assert.That(damage.GetTotalDamage(enemy).Float(), Is.GreaterThan(0f));
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task MarauderShellShieldDisarmAndDeathTest()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, DummyTicker = false });
        var server = pair.Server;
        var entMan = server.EntMan;
        var cultistSys = server.System<ClockworkCultistSystem>();
        var mindSys = server.System<SharedMindSystem>();
        var damageSys = server.System<DamageableSystem>();
        var enchantSys = server.System<ClockworkItemEnchantSystem>();
        var xformSys = server.System<SharedTransformSystem>();
        var physicsSys = server.System<SharedPhysicsSystem>();
        var meleeSys = server.System<SharedMeleeWeaponSystem>();
        var combatSys = server.System<SharedCombatModeSystem>();
        var handsSys = server.System<SharedHandsSystem>();
        var interactSys = server.System<SharedInteractionSystem>();
        var lookupSys = server.System<EntityLookupSystem>();
        var playerMan = server.ResolveDependency<IPlayerManager>();

        var mapData = await pair.CreateTestMap();
        var coords = mapData.MapCoords;

        EntityUid marauder = default;
        EntityUid cultist = default;
        EntityUid nonCultist = default;
        EntityUid slab = default;
        EntityUid marauderMind = default;

        await server.WaitAssertion(() =>
        {
            cultist = entMan.SpawnEntity("MobHuman", coords.Offset(new Vector2(0.8f, 0f)));
            Assert.That(cultistSys.TryConvertCultist(cultist, giveConversionItem: false), Is.True);

            nonCultist = entMan.SpawnEntity("MobHuman", coords.Offset(new Vector2(-0.8f, 0f)));
            slab = entMan.SpawnEntity("SunriseClockworkSlab", coords);

            // Сборка Мародёра из SunriseMarauderShell + SunriseSoulVessel с Mind игрока
            var playerSession = playerMan.Sessions.First();
            var (mindId, mindComp) = mindSys.CreateMind(playerSession.UserId, "Marauder Soul");
            marauderMind = mindId;

            var vessel = entMan.SpawnEntity("SunriseSoulVessel", coords);
            mindSys.TransferTo(mindId, vessel, ghostCheckOverride: true, mind: mindComp);
            var shell = entMan.SpawnEntity("SunriseMarauderShell", coords);

            Assert.That(handsSys.TryPickupAnyHand(cultist, vessel), Is.True);
            Assert.That(interactSys.InteractUsing(cultist, vessel, shell, entMan.GetComponent<TransformComponent>(shell).Coordinates, checkCanInteract: false), Is.True);

            marauder = entMan.GetComponent<MindComponent>(marauderMind).OwnedEntity!.Value;
            Assert.That(entMan.GetComponent<MetaDataComponent>(marauder).EntityPrototype?.ID, Is.EqualTo("SunriseMobClockworkMarauder"));

            // Проверяем компоненты, CombatMode.canDisarm, отсутствие ReflectComponent и ActionPrepareClockworkMagic
            Assert.That(entMan.HasComponent<ReflectComponent>(marauder), Is.False);
            Assert.That(entMan.HasComponent<ClockworkMarauderComponent>(marauder), Is.True);
            Assert.That(entMan.HasComponent<PointLightComponent>(marauder), Is.True);
            Assert.That(entMan.HasComponent<NightVisionComponent>(marauder), Is.True);
            Assert.That(entMan.HasComponent<MovementIgnoreGravityComponent>(marauder), Is.True);

            var combat = entMan.GetComponent<CombatModeComponent>(marauder);
            Assert.That(combat.CanDisarm, Is.True);
            combatSys.SetInCombatMode(marauder, true, combat);

            var melee = entMan.GetComponent<MeleeWeaponComponent>(marauder);
            Assert.That(melee.Damage.DamageDict["Slash"].Float(), Is.EqualTo(18f).Within(0.01f));

            var cultComp = entMan.GetComponent<ClockworkCultistComponent>(marauder);
            Assert.That(cultComp.StudyVeilAction, Is.Not.Null);
            Assert.That(cultComp.PrepareMagicAction, Is.Null);

            var marauderDmg = entMan.GetComponent<DamageableComponent>(marauder);
            // Неконтактный урон ниже порога проходит: порог защищает только от ближнего боя.
            damageSys.TryChangeDamage(marauder, new DamageSpecifier { DamageDict = { ["Piercing"] = 5 } }, origin: nonCultist);
            Assert.That(damageSys.GetPositiveDamage((marauder, marauderDmg)).GetTotal().Float(), Is.GreaterThan(0f));
            damageSys.SetAllDamage(marauder, 0);

            // CanSlabHeal отказывает при полном здоровье
            Assert.That(enchantSys.CanSlabHeal(slab, marauder, marauder, quiet: true), Is.False);

            damageSys.TryChangeDamage(marauder, new DamageSpecifier { DamageDict = { ["Blunt"] = 12 } }, origin: nonCultist);
            Assert.That(damageSys.GetPositiveDamage((marauder, marauderDmg)).GetTotal().Float(), Is.GreaterThan(0f));

            // Честный тест фронтального щита с явными мировыми векторами: 0° = юг (0, -1)
            xformSys.SetWorldRotation(marauder, Angle.Zero);
            var facing = xformSys.GetWorldRotation(marauder).ToWorldVec();
            Assert.That(facing.Y, Is.EqualTo(-1f).Within(0.01f));

            var disablerBolt = entMan.SpawnEntity("BulletDisabler", coords.Offset(new Vector2(0f, -2f)));
            var boltProj = entMan.GetComponent<ProjectileComponent>(disablerBolt);
            var boltPhys = entMan.GetComponent<PhysicsComponent>(disablerBolt);

            // Летящий с юга на север (0, +10) -> навстречу взгляду (0, -1) -> фронтальный -> отражён (100%)
            physicsSys.SetLinearVelocity(disablerBolt, new Vector2(0f, 10f), body: boltPhys);
            var frontAttempt = new ProjectileReflectAttemptEvent(disablerBolt, boltProj, false);
            entMan.EventBus.RaiseLocalEvent(marauder, ref frontAttempt);
            Assert.That(frontAttempt.Cancelled, Is.True);

            // Летящий с севера на юг (0, -10) -> в спину -> не отражается
            physicsSys.SetLinearVelocity(disablerBolt, new Vector2(0f, -10f), body: boltPhys);
            var backAttempt = new ProjectileReflectAttemptEvent(disablerBolt, boltProj, false);
            entMan.EventBus.RaiseLocalEvent(marauder, ref backAttempt);
            Assert.That(backAttempt.Cancelled, Is.False);

            var shield = entMan.GetComponent<ClockworkMarauderComponent>(marauder);
            var originalReflectChance = shield.EnergyReflectChance;
            var originalBallisticChance = shield.BallisticMinReflectChance;
            var originalDivisor = shield.BallisticDamageChanceDivisor;
            var originalScatter = shield.ReflectScatter;
            var bullet = entMan.SpawnEntity("BulletPistol", coords);
            var bulletProjectile = entMan.GetComponent<ProjectileComponent>(bullet);
            var bulletPhysics = entMan.GetComponent<PhysicsComponent>(bullet);
            shield.EnergyReflectChance = 0f;
            shield.BallisticMinReflectChance = 1f;
            shield.ReflectScatter = 0f;
            physicsSys.SetLinearVelocity(bullet, new Vector2(0f, 10f), body: bulletPhysics);
            var guaranteedBallistic = new ProjectileReflectAttemptEvent(bullet, bulletProjectile, false);
            entMan.EventBus.RaiseLocalEvent(marauder, ref guaranteedBallistic);
            Assert.That(guaranteedBallistic.Cancelled, Is.True);
            Assert.That(bulletPhysics.LinearVelocity, Is.EqualTo(new Vector2(0f, -10f)));
            shield.BallisticMinReflectChance = 0f;
            physicsSys.SetLinearVelocity(bullet, new Vector2(0f, 10f), body: bulletPhysics);
            var disabledBallistic = new ProjectileReflectAttemptEvent(bullet, bulletProjectile, false);
            entMan.EventBus.RaiseLocalEvent(marauder, ref disabledBallistic);
            Assert.That(disabledBallistic.Cancelled, Is.False);
            shield.EnergyReflectChance = 1f;
            shield.BallisticDamageChanceDivisor = float.MaxValue;
            var negligiblePenalty = new ProjectileReflectAttemptEvent(bullet, bulletProjectile, false);
            entMan.EventBus.RaiseLocalEvent(marauder, ref negligiblePenalty);
            Assert.That(negligiblePenalty.Cancelled, Is.True);
            Assert.That(bulletPhysics.LinearVelocity, Is.EqualTo(new Vector2(0f, -10f)));
            entMan.DeleteEntity(bullet);
            shield.BallisticMinReflectChance = originalBallisticChance;
            shield.BallisticDamageChanceDivisor = originalDivisor;
            shield.ReflectScatter = originalScatter;
            shield.EnergyReflectChance = 1f;
            var frontHitscan = new HitScanReflectAttemptEvent(nonCultist, nonCultist, ReflectType.Energy, new Vector2(0f, 1f), false);
            entMan.EventBus.RaiseLocalEvent(marauder, ref frontHitscan);
            Assert.That(frontHitscan.Reflected, Is.True);
            Assert.That(frontHitscan.Reflector, Is.EqualTo(marauder));
            shield.EnergyReflectChance = originalReflectChance;

            // Хитскан в спину (0, -1) никогда не отражается
            var backHitscan = new HitScanReflectAttemptEvent(nonCultist, nonCultist, ReflectType.Energy, new Vector2(0f, -1f), false);
            entMan.EventBus.RaiseLocalEvent(marauder, ref backHitscan);
            Assert.That(backHitscan.Reflected, Is.False);

            // Реальный AttemptDisarmAttack: 25 стамины врагу (возвращает false, т.к. отменяет ванильный толчок) и 0 по союзному культисту
            meleeSys.AttemptDisarmAttack(marauder, marauder, melee, nonCultist);
            var stamina = entMan.GetComponent<StaminaComponent>(nonCultist);
            Assert.That(stamina.StaminaDamage, Is.EqualTo(25f).Within(0.1f));

            meleeSys.AttemptDisarmAttack(marauder, marauder, melee, cultist);
            if (entMan.TryGetComponent<StaminaComponent>(cultist, out var cultistStamina))
                Assert.That(cultistStamina.StaminaDamage, Is.EqualTo(0f).Within(0.1f));

            // Смерть спавнит SunriseFallenArmor, удаляет Мародёра и переводит игрока в призрака
            damageSys.TryChangeDamage(marauder, new DamageSpecifier { DamageDict = { ["Blunt"] = 250 } }, ignoreResistances: true, ignoreVariance: true);
        });

        await pair.RunTicksSync(2);

        await server.WaitAssertion(() =>
        {
            Assert.That(entMan.Deleted(marauder), Is.True);

            var ownedAfterDeath = entMan.GetComponent<MindComponent>(marauderMind).OwnedEntity;
            Assert.That(ownedAfterDeath, Is.Not.Null);
            Assert.That(entMan.HasComponent<GhostComponent>(ownedAfterDeath!.Value), Is.True);

            var foundArmor = false;
            foreach (var ent in lookupSys.GetEntitiesInRange(coords, 1.5f))
            {
                if (entMan.GetComponent<MetaDataComponent>(ent).EntityPrototype?.ID == "SunriseFallenArmor")
                {
                    foundArmor = true;
                    break;
                }
            }
            Assert.That(foundArmor, Is.True);
        });

        await pair.CleanReturnAsync();
    }
}
