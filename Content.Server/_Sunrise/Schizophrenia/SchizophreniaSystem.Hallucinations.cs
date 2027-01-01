using Content.Server.Chat.Managers;
using Content.Server.Chemistry.Components;
using Content.Server.Ghost.Roles.Components;
using Content.Server.NPC.Components;
using Content.Server.NPC.HTN;
using Content.Server.NPC.Systems;
using Content.Shared._Sunrise.Schizophrenia;
using Content.Shared._Sunrise.TTS;
using Content.Shared.Bed.Sleep;
using Content.Shared.Body;
using Content.Shared.Body.Components;
using Content.Shared.Chat;
using Content.Shared.Chemistry.Components.SolutionManager;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.CombatMode;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement;
using Content.Shared.Inventory;
using Content.Shared.Medical.SuitSensors;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Components;
using Content.Shared.NPC;
using Content.Shared.NPC.Components;
using Content.Shared.NPC.Prototypes;
using Content.Shared.NPC.Systems;
using Content.Shared.NukeOps;
using Content.Shared.Nutrition.Components;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.Standing;
using Content.Shared.Starlight.Medical.Surgery;
using Content.Shared.Tag;
using Content.Shared.Weapons.Melee;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Serialization.Manager;
using Robust.Shared.Utility;

namespace Content.Server._Sunrise.Schizophrenia;

public sealed partial class SchizophreniaSystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private IChatManager _chatManager = default!;
    [Dependency] private IdentitySystem _identity = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private ISerializationManager _serialization = default!;
    [Dependency] private ITileDefinitionManager _tileDefManager = default!;
    [Dependency] private MetaDataSystem _metaData = default!;
    [Dependency] private NpcFactionSystem _faction = default!;
    [Dependency] private NPCSystem _npc = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedCombatModeSystem _combat = default!;
    [Dependency] private SharedEyeSystem _eye = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedSolutionContainerSystem _solution = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedVisualBodySystem _visualBody = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private VisibilitySystem _visibility = default!;
    [Dependency] private SharedSchizophreniaSystem _sharedSchizo = default!;
    [Dependency] private TagSystem _tag = default!;

    private static readonly ushort[] VisibilityLayerPool =
    [
        1 << 10,
        1 << 11,
        1 << 12,
        1 << 13,
        1 << 14,
        1 << 15
    ];

    private readonly Dictionary<EntityUid, ushort> _activeViewerLayers = new();

    private static readonly ProtoId<HTNCompoundPrototype> HostileCritterTask = "SimpleHostileCompound";
    private static readonly ProtoId<NpcFactionPrototype> HostileFaction = "SimpleHostile";
    private static readonly ProtoId<TagPrototype> FootstepSoundTag = "FootstepSound";

    #region Публичные методы

    [SubscribeLocalEvent]
    private void OnUpdateSuicideClone(Entity<HallucinationEntityComponent> ent, ref UpdateSuicideCloneEvent args)
    {
        UpdateSuicideClone(ent.Owner, args.Component);
    }

    [SubscribeLocalEvent]
    private void OnPhantomCleanedUp(Entity<MetaDataComponent> ent, ref PhantomCleanedUpEvent args)
    {
        ReleaseViewerVisibilityIfEmpty(ent.Owner, args.DeletingUid);
    }

    /// <summary>
    /// Пытается заспавнить агрессивного фантома рядом с целью.
    /// </summary>
    /// <returns>True, если фантом успешно заспавнен.</returns>
    public bool TrySpawnServerAttacker(EntityUid target, SchizophreniaComponent comp, bool isCritter)
    {
        return CanSpawnServerAttacker(target, comp, isCritter, out var spawnCoords) &&
               DoSpawnServerAttacker(target, comp, isCritter, spawnCoords);
    }

    /// <summary>
    /// Проверяет наличие прототипов и свободной точки для спавна фантома.
    /// </summary>
    /// <returns>True, если спавн возможен.</returns>
    public bool CanSpawnServerAttacker(EntityUid target, SchizophreniaComponent comp, bool isCritter, out MapCoordinates spawnCoords)
    {
        var cfg = _proto.Index(comp.Config);
        spawnCoords = default;
        var list = isCritter ? cfg.CritterPrototypes : cfg.EnemyPrototypes;
        if (list.Count == 0 || !CanAssignPersonalLayer(target))
            return false;

        return _sharedSchizo.TryFindFreeSpawnCoords(target, cfg.MinAttackerSpawnRadius, cfg.MaxAttackerSpawnRadius, out spawnCoords);
    }

    /// <summary>
    /// Спавнит фантомного врага, существо или агрессивного двойника случайного живого игрока с ИИ, видимого только владельцу и наносящего 0 урона.
    /// </summary>
    /// <returns>True, если фантом успешно заспавнен.</returns>
    public bool DoSpawnServerAttacker(EntityUid target, SchizophreniaComponent comp, bool isCritter, MapCoordinates spawnCoords)
    {
        if (!TryGetOrAssignPersonalLayer(target, out _))
            return false;

        var cfg = _proto.Index(comp.Config);
        var duration = _random.NextFloat(cfg.MinAttackerDuration, cfg.MaxAttackerDuration);

        EntityUid mob;
        if (!isCritter && _random.Prob(cfg.PlayerCloneAttackChance))
        {
            mob = SpawnRandomPlayerClone(target, spawnCoords, duration, despawnOnHit: true, despawnOnInteract: false);
        }
        else
        {
            var list = isCritter ? cfg.CritterPrototypes : cfg.EnemyPrototypes;
            mob = SpawnPhantomMob(_random.Pick(list), spawnCoords, target, duration, despawnOnHit: true, despawnOnInteract: false);
        }

        EnsureComp<InputMoverComponent>(mob);
        EnsureComp<MobMoverComponent>(mob);
        _tag.RemoveTag(mob, FootstepSoundTag);

        if (!isCritter && cfg.EnemyWeapons.Count > 0 && TryComp<HandsComponent>(mob, out var hands) && hands.Count > 0)
        {
            var weapon = SpawnPhantomProp(_random.Pick(cfg.EnemyWeapons), spawnCoords, target, duration, runMapInit: true);
            _hands.TryPickupAnyHand(mob, weapon, checkActionBlocker: false);
        }

        EnsureComp<MeleeWeaponComponent>(mob);
        _combat.SetInCombatMode(mob, true);

        var factionComp = EnsureComp<NpcFactionMemberComponent>(mob);
        _faction.ClearFactions((mob, factionComp));
        _faction.AggroEntity((mob, EnsureComp<FactionExceptionComponent>(mob)), target);

        var htn = EnsureComp<HTNComponent>(mob);
        htn.RootTask = new HTNCompoundTask { Task = HostileCritterTask };
        _npc.WakeNPC(mob, htn);
        return true;
    }

    /// <summary>
    /// Спавнит стремительного фантома-двойника, бегущего на игрока.
    /// </summary>
    /// <returns>True, если фантом успешно заспавнен.</returns>
    public bool SpawnRusherPhantom(EntityUid target, SchizophreniaComponent comp)
    {
        var cfg = _proto.Index(comp.Config);
        if (!_sharedSchizo.TryFindFreeSpawnCoords(target, cfg.MinSuicideSpawnRadius, cfg.MaxSuicideSpawnRadius, out var spawnCoords, requireReachablePath: true) ||
            !TryGetOrAssignPersonalLayer(target, out _))
            return false;

        var phantom = SpawnRandomPlayerClone(target, spawnCoords, cfg.RusherMaxDuration, despawnOnHit: false, despawnOnInteract: false);

        if (TryComp<HallucinationEntityComponent>(phantom, out var hallu))
        {
            hallu.IsRusher = true;
            Dirty(phantom, hallu);
            hallu.NextFootstepTime = _timing.CurTime;
        }

        _physics.SetCanCollide(phantom, false);
        if (TryComp<FixturesComponent>(phantom, out var fixtures))
        {
            foreach (var fixture in fixtures.Fixtures.Values)
                _physics.SetHard(phantom, fixture, false, fixtures);
        }

        _sharedSchizo.FacePhantomToTarget(phantom, spawnCoords, target);
        return true;
    }


    [SubscribeLocalEvent]
    private void OnShadowStalkerCaught(Entity<HallucinationEntityComponent> ent, ref ShadowStalkerCaughtEvent args)
    {
        var viewer = args.Viewer;
        if (!Exists(viewer))
            return;

        var comp = CompOrNull<SchizophreniaComponent>(viewer) ?? new SchizophreniaComponent();
        var cfg = _proto.Index(comp.Config);

        // Вводим игрока в стамина-крит и проигрываем крик
        _stamina.TakeStaminaDamage(viewer, cfg.ShadowStalkerStaminaDamage, visual: false);
        _chat.TryEmoteWithChat(viewer, cfg.ShadowStalkerScreamEmote, ignoreActionBlocker: true);

        // Досрочно завершаем эффект виньетки и скрытия людей на клиенте
        if (TryComp<SchizophreniaComponent>(viewer, out var ownedComp))
        {
            ownedComp.ActiveHallucinationEndTime = TimeSpan.Zero;
            Dirty(viewer, ownedComp);
        }

        if (TryComp<ActorComponent>(viewer, out var actor))
            RaiseNetworkEvent(new SchizophreniaClearEffectsEvent(), actor.PlayerSession);
    }

    /// <summary>
    /// Спавнит чёрный силуэт гуманоида с ИИ за пределами прямой видимости, проходящий сквозь мебель, но не сквозь стены.
    /// </summary>
    /// <returns>True, если силуэт успешно заспавнен.</returns>
    public bool SpawnShadowStalker(EntityUid target, SchizophreniaComponent comp, float duration)
    {
        if (!CanAssignPersonalLayer(target))
            return false;

        var cfg = _proto.Index(comp.Config);
        MapCoordinates spawnCoords = default;
        var found = false;
        for (var attempt = 0; attempt < 15; attempt++)
        {
            if (!_sharedSchizo.TryFindFreeSpawnCoords(
                    target,
                    cfg.MinShadowStalkerSpawnRadius,
                    cfg.MaxShadowStalkerSpawnRadius,
                    out var candidate,
                    requireReachablePath: true))
            {
                continue;
            }

            spawnCoords = candidate;
            found = true;

            if (!_examine.InRangeUnOccluded(target, candidate, cfg.MaxShadowStalkerSpawnRadius))
                break;
        }

        if (!found)
        {
            found = _sharedSchizo.TryFindFreeSpawnCoords(
                target,
                3f,
                cfg.MaxShadowStalkerSpawnRadius,
                out spawnCoords,
                requireReachablePath: true);
        }

        if (!found || !TryGetOrAssignPersonalLayer(target, out _))
            return false;

        var stalker = SpawnPhantomMob("MobHuman", spawnCoords, target, duration, despawnOnHit: false, despawnOnInteract: false);
        _standing.Stand(stalker, force: true);
        _metaData.SetEntityName(stalker, "???");

        if (_inventory.TryGetSlots(stalker, out var slots))
        {
            foreach (var slot in slots)
            {
                if (_inventory.TryGetSlotEntity(stalker, slot.Name, out var item))
                {
                    _inventory.TryUnequip(stalker, slot.Name, silent: true, force: true);
                    QueueDel(item.Value);
                }
            }
        }

        _visualBody.ApplyProfile(stalker, new OrganProfileData
        {
            Sex = Sex.Male,
            SkinColor = Color.Black,
            EyeColor = Color.Black
        });

        if (TryComp<HallucinationEntityComponent>(stalker, out var hallu))
        {
            hallu.IsShadowStalker = true;
            Dirty(stalker, hallu);
        }

        if (TryComp<FixturesComponent>(stalker, out var fixtures))
        {
            foreach (var (id, fixture) in fixtures.Fixtures)
            {
                _physics.SetCollisionMask(stalker, id, fixture, (int)(CollisionGroup.WallLayer | CollisionGroup.MobMask), manager: fixtures);
                _physics.SetCollisionLayer(stalker, id, fixture, 0, manager: fixtures);
            }
        }

        var targetSprint = TryComp<MovementSpeedModifierComponent>(target, out var targetMove)
            ? targetMove.CurrentSprintSpeed
            : 4.5f;
        var stalkerSpeed = Math.Max(1.0f, targetSprint - cfg.ShadowStalkerSpeedOffset);
        _moveSpeed.ChangeBaseSpeed(stalker, stalkerSpeed * 0.6f, stalkerSpeed, 20f);

        RemComp<HandsComponent>(stalker);
        RemComp<MeleeWeaponComponent>(stalker);
        _combat.SetInCombatMode(stalker, false);

        EnsureComp<InputMoverComponent>(stalker);
        EnsureComp<MobMoverComponent>(stalker);
        _tag.RemoveTag(stalker, FootstepSoundTag);

        StartPhantomSteering(stalker, target, 0.3f);
        return true;
    }

    /// <summary>
    /// Возвращает true, если у слушателя активна галлюцинация исчезновения людей и он не должен слышать речь и радио других персонажей.
    /// </summary>
    /// <returns>True, если звук речи/радио нужно заглушить для этого игрока.</returns>
    public bool IsHumansMutedForListener(EntityUid listener, EntityUid? speaker = null)
    {
        if (speaker != null && listener == speaker.Value)
            return false;

        if (!TryComp<MuteHumansComponent>(listener, out var muteHumans) ||
            _timing.CurTime >= muteHumans.EndTime)
        {
            return false;
        }

        if (TryComp<SchizophreniaComponent>(listener, out var comp) &&
            _status.HasStatusEffect(listener, _proto.Index(comp.Config).SuppressionStatusEffect))
        {
            return false;
        }

        return true;
    }

    private void HandleShadowStalkerCatch(EntityUid stalkerUid, EntityUid viewer, SchizophreniaComponent comp)
    {
        var cfg = _proto.Index(comp.Config);
        CleanupHallucination(stalkerUid);
        RemComp<MuteHumansComponent>(viewer);

        var pendingDown = EnsureComp<PendingShadowStalkerDownComponent>(viewer);
        pendingDown.Config = comp.Config;
        pendingDown.DownTime = _timing.CurTime + TimeSpan.FromSeconds(cfg.ShadowStalkerCrashDuration);

        if (TryComp<SchizophreniaComponent>(viewer, out var ownedComp))
        {
            ownedComp.ActiveHallucinationEndTime = TimeSpan.Zero;
            Dirty(viewer, ownedComp);
        }

        if (TryComp<ActorComponent>(viewer, out var actor))
        {
            RaiseNetworkEvent(
                new SchizophreniaHallucinationEvent(
                    HallucinationType.ShadowStalkerCaught,
                    GetNetEntity(viewer),
                    cfg.ShadowStalkerCrashDuration),
                actor.PlayerSession);
        }
    }

    /// <summary>
    /// Спавнит вокруг цели окровавленные трупы экипажа и разбросанные органы, видимые только игроку.
    /// </summary>
    /// <returns>True, если заспавнен хотя бы один труп или орган.</returns>
    public bool SpawnBloodyCorpses(EntityUid target, SchizophreniaComponent comp, float duration)
    {
        var cfg = _proto.Index(comp.Config);
        var spawnedAny = false;
        var nearbyPool = GetCrewTemplates(target, cfg.HideLivingRadius);
        var corpseCount = Math.Max(nearbyPool.Count, _random.Next(cfg.MinCorpseCount, cfg.MaxCorpseCount + 1));
        var targetMapId = _transform.GetMapCoordinates(target).MapId;

        for (var i = 0; i < corpseCount; i++)
        {
            EntityUid? template = null;
            MapCoordinates spawnCoords = default;
            var hasCoords = false;

            if (nearbyPool.Count > 0)
            {
                var idx = _random.Next(nearbyPool.Count);
                template = nearbyPool[idx];
                nearbyPool.RemoveAt(idx);

                var nearbyCoords = _transform.GetMapCoordinates(template.Value);
                if (nearbyCoords.MapId == targetMapId)
                {
                    spawnCoords = nearbyCoords;
                    hasCoords = true;
                }
            }

            if (!hasCoords && !_sharedSchizo.TryFindFreeSpawnCoords(target, 1.5f, cfg.CorpseSpawnRadius, out spawnCoords, requireReachablePath: true))
                continue;

            if (!TryGetOrAssignPersonalLayer(target, out _))
                return false;

            var corpse = SpawnPlayerCloneFromTemplate(target, template, spawnCoords, duration, despawnOnHit: true, despawnOnInteract: true);
            _physics.SetCanCollide(corpse, false);
            _sharedSchizo.KillPhantomBody(corpse, "Slash", 250);
            spawnedAny = true;
        }

        if (cfg.HallucinationOrganPrototypes.Count > 0)
        {
            var organCount = _random.Next(cfg.MinOrganCount, cfg.MaxOrganCount + 1);
            for (var i = 0; i < organCount; i++)
            {
                if (!_sharedSchizo.TryFindFreeSpawnCoords(target, 1.0f, cfg.CorpseSpawnRadius, out var organCoords, requireReachablePath: true))
                    continue;

                if (!TryGetOrAssignPersonalLayer(target, out _))
                    return spawnedAny;

                SpawnPhantomProp(
                    _random.Pick(cfg.HallucinationOrganPrototypes),
                    organCoords,
                    target,
                    duration,
                    runMapInit: true,
                    despawnOnHit: true,
                    despawnOnInteract: true);
                spawnedAny = true;
            }
        }

        return spawnedAny;
    }

    /// <summary>
    /// Спавнит визуального двойника случайного живого игрока в радиусе вокруг цели; когда игрок его находит, двойник идёт по прямой и застреливается.
    /// </summary>
    /// <returns>True, если двойник успешно заспавнен.</returns>
    public bool SpawnFakeSuicide(EntityUid target, SchizophreniaComponent comp)
    {
        var cfg = _proto.Index(comp.Config);
        var existingQuery = EntityQueryEnumerator<HallucinationEntityComponent>();
        while (existingQuery.MoveNext(out _, out var existing))
        {
            if (existing.Viewer == target && existing.IsSuicideClone)
                return false;
        }

        if (!_sharedSchizo.TryFindFreeSpawnCoords(target, cfg.MinSuicideSpawnRadius, cfg.MaxSuicideSpawnRadius, out var spawnCoords, requireReachablePath: true) ||
            !TryGetOrAssignPersonalLayer(target, out _))
            return false;

        var waitDuration = cfg.FakeSuicideWaitTimeout;
        var clone = SpawnRandomPlayerClone(target, spawnCoords, waitDuration, despawnOnHit: true, despawnOnInteract: true);

        if (TryComp<HallucinationEntityComponent>(clone, out var cloneHallu))
        {
            cloneHallu.IsSuicideClone = true;
            Dirty(clone, cloneHallu);
        }

        if (TryComp<FixturesComponent>(clone, out var fixtures))
        {
            foreach (var (id, fixture) in fixtures.Fixtures)
            {
                _physics.SetCollisionMask(clone, id, fixture, (int)CollisionGroup.SmallMobMask, manager: fixtures);
                _physics.SetCollisionLayer(clone, id, fixture, (int)CollisionGroup.SmallMobLayer, manager: fixtures);
            }
        }

        var gun = SpawnPhantomProp(cfg.FakeSuicideGunPrototype, spawnCoords, target, waitDuration, runMapInit: true);
        if (!TryComp<HandsComponent>(clone, out var hands) || hands.Count == 0)
            _hands.AddHand(clone, "right", HandLocation.Right);

        _hands.TryPickupAnyHand(clone, gun, checkActionBlocker: false);

        EnsureComp<InputMoverComponent>(clone);
        EnsureComp<MobMoverComponent>(clone);
        _tag.RemoveTag(clone, FootstepSoundTag);
        StartPhantomSteering(clone, target, cfg.FakeSuicideStopDistance);
        return true;
    }
    /// <summary>
    /// Спавнит вокруг спящего игрока фантомных культистов, один из которых медленно приближается к нему по прямой.
    /// </summary>
    /// <returns>True, если заспавнен хотя бы один культист.</returns>
    public bool SpawnCultistAbduction(EntityUid target, SchizophreniaComponent comp)
    {
        var cfg = _proto.Index(comp.Config);
        var hadActiveAbduction =
            (TryComp<SchizophreniaComponent>(target, out var existingSchizo) &&
             (existingSchizo.CultistAbductionEndTime != TimeSpan.Zero || existingSchizo.SavedWakeThreshold != null)) ||
            (_tempAbductions.TryGetValue(target, out var existingTemp) &&
             (existingTemp.CultistAbductionEndTime != TimeSpan.Zero || existingTemp.SavedWakeThreshold != null));

        var hadForcedSleeping = !hadActiveAbduction &&
            _status.HasStatusEffect(target, SleepingSystem.StatusEffectForcedSleeping);
        var wasAlreadySleeping = !hadActiveAbduction &&
            (hadForcedSleeping || HasComp<SleepingComponent>(target));

        if (TryComp<SchizophreniaComponent>(target, out var ownedSchizo))
            EndCultistAbduction(target, ownedSchizo, screamOnWake: false, wakeUp: false);

        if (_tempAbductions.Remove(target, out var oldTempComp))
            EndCultistAbduction(target, oldTempComp, screamOnWake: false, wakeUp: false);

        EndCultistAbduction(target, comp, screamOnWake: false, wakeUp: false);

        if (!CanAssignPersonalLayer(target))
            return false;

        var duration = cfg.CultistAbductionDuration;
        comp.IsSpawningCultistAbduction = true;
        // Try-finally: гарантированный сброс флага защиты при добавлении статуса сна
        try
        {
            _status.TryAddStatusEffectDuration(target, SleepingSystem.StatusEffectForcedSleeping, TimeSpan.FromSeconds(duration));

            if (!HasComp<SleepingComponent>(target))
            {
                if (!hadForcedSleeping)
                    _status.TryRemoveStatusEffect(target, SleepingSystem.StatusEffectForcedSleeping);
                return false;
            }
        }
        finally
        {
            comp.IsSpawningCultistAbduction = false;
        }

        var spawnPositions = new List<MapCoordinates>(cfg.CultistCount);
        for (var i = 0; i < cfg.CultistCount; i++)
        {
            if (_sharedSchizo.TryFindFreeSpawnCoords(target, cfg.MinCultistSpawnRadius, cfg.MaxCultistSpawnRadius, out var coords, requireReachablePath: true))
                spawnPositions.Add(coords);
        }

        if (spawnPositions.Count == 0)
        {
            if (!hadForcedSleeping)
                _status.TryRemoveStatusEffect(target, SleepingSystem.StatusEffectForcedSleeping);

            if (!wasAlreadySleeping)
                RemCompDeferred<SleepingComponent>(target);

            return false;
        }

        comp.WasSleepingBeforeAbduction = wasAlreadySleeping;
        comp.CultistAbductionEndTime = _timing.CurTime + TimeSpan.FromSeconds(duration);
        if (TryComp<SchizophreniaComponent>(target, out var ownedComp) && ReferenceEquals(ownedComp, comp))
            Dirty(target, comp);
        else
            _tempAbductions[target] = comp;

        if (TryComp<SleepingComponent>(target, out var sleeping))
        {
            comp.SavedWakeThreshold ??= sleeping.WakeThreshold;
            sleeping.WakeThreshold = FixedPoint2.New(999);
            Dirty(target, sleeping);
        }

        var approacherIdx = _random.Next(spawnPositions.Count);
        for (var i = 0; i < spawnPositions.Count; i++)
        {
            var coords = spawnPositions[i];
            var cultist = SpawnRandomPlayerClone(target, coords, duration + 0.5f, despawnOnHit: false, despawnOnInteract: false);
            _physics.SetCanCollide(cultist, false);
            EquipCultistOutfit(cultist, target, comp, duration + 0.5f);
            _sharedSchizo.FacePhantomToTarget(cultist, coords, target);

            if (i == approacherIdx && TryComp<HallucinationEntityComponent>(cultist, out var hallu))
            {
                hallu.IsCultistApproacher = true;
                Dirty(cultist, hallu);
            }
        }

        _audio.PlayGlobal(cfg.CultistAbductionSound, Filter.Entities(target), false, AudioParams.Default.WithVolume(2f));

        if (cfg.CultistPopupPhraseCount > 0)
        {
            var phraseId = _random.Next(1, cfg.CultistPopupPhraseCount + 1);
            _popup.PopupEntity(Loc.GetString($"schizophrenia-cultist-popup-{phraseId}"), target, target, PopupType.LargeCaution);
        }

        return true;
    }

    #endregion

    #region Вспомогательные методы
    private List<EntityUid> GetCrewTemplates(EntityUid viewer, float? radius = null)
    {
        var candidates = new List<EntityUid>();

        if (radius.HasValue)
        {
            var origin = _transform.GetMapCoordinates(viewer);
            foreach (var ent in _lookup.GetEntitiesInRange<HumanoidProfileComponent>(origin, radius.Value))
            {
                var uid = ent.Owner;
                if (uid != viewer && !HasComp<HallucinationEntityComponent>(uid) &&
                    TryComp<MobStateComponent>(uid, out var mobState) && _mobState.IsAlive(uid, mobState))
                {
                    candidates.Add(uid);
                }
            }
            return candidates;
        }

        var targetMap = Transform(viewer).MapID;
        if (targetMap == MapId.Nullspace)
            return candidates;

        var query = EntityQueryEnumerator<HumanoidProfileComponent, MobStateComponent, ActorComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var mobState, out _, out var xform))
        {
            if (uid != viewer &&
                xform.MapID == targetMap &&
                !HasComp<HallucinationEntityComponent>(uid) &&
                _mobState.IsAlive(uid, mobState))
            {
                candidates.Add(uid);
            }
        }

        return candidates;
    }


    private EntityUid SpawnPhantomMob(
        EntProtoId proto,
        MapCoordinates spawnCoords,
        EntityUid viewer,
        float duration,
        bool despawnOnHit,
        bool despawnOnInteract)
    {
        var mob = Spawn(proto, spawnCoords);
        EntityManager.RunMapInit(mob, MetaData(mob));
        MarkStartingGearAsPhantom(mob, viewer, duration);
        PreparePhantomComponents(mob);
        SetupPhantomVisibility(mob, viewer, duration, despawnOnHit, despawnOnInteract);
        return mob;
    }

    private EntityUid SpawnPhantomProp(
        EntProtoId proto,
        MapCoordinates spawnCoords,
        EntityUid viewer,
        float duration,
        bool runMapInit = false,
        bool despawnOnHit = false,
        bool despawnOnInteract = false)
    {
        var item = Spawn(proto, spawnCoords);
        if (runMapInit)
            EntityManager.RunMapInit(item, MetaData(item));

        SetupPhantomVisibility(item, viewer, duration, despawnOnHit, despawnOnInteract);
        _physics.SetCanCollide(item, false);
        return item;
    }

    private EntityUid SpawnRandomPlayerClone(
        EntityUid viewer,
        MapCoordinates spawnCoords,
        float duration,
        bool despawnOnHit,
        bool despawnOnInteract)
    {
        var candidates = GetCrewTemplates(viewer);
        var template = candidates.Count > 0 ? _random.Pick(candidates) : (EntityUid?)null;
        return SpawnPlayerCloneFromTemplate(viewer, template, spawnCoords, duration, despawnOnHit, despawnOnInteract);
    }

    private EntityUid SpawnPlayerCloneFromTemplate(
        EntityUid viewer,
        EntityUid? preferredTemplate,
        MapCoordinates spawnCoords,
        float duration,
        bool despawnOnHit,
        bool despawnOnInteract)
    {
        var template = preferredTemplate is { } tpl && Exists(tpl) ? tpl : viewer;
        var protoId = MetaData(template).EntityPrototype?.ID ?? "MobHuman";

        var clone = SpawnPhantomMob(protoId, spawnCoords, viewer, duration, despawnOnHit, despawnOnInteract);
        _standing.Stand(clone, force: true);

        if (TryComp<HumanoidProfileComponent>(template, out var srcProfile) &&
            TryComp<HumanoidProfileComponent>(clone, out var dstProfile))
        {
            _serialization.CopyTo(srcProfile, ref dstProfile, notNullableOverride: true);
            Dirty(clone, dstProfile);
        }

        _visualBody.CopyAppearanceFrom(template, clone);
        _metaData.SetEntityName(clone, MetaData(template).EntityName);
        _identity.QueueIdentityUpdate(clone);

        CopyEquippedClothing(template, clone, viewer, duration);
        return clone;
    }

    private void EquipCultistOutfit(EntityUid cultist, EntityUid viewer, SchizophreniaComponent comp, float duration)
    {
        var cfg = _proto.Index(comp.Config);
        var coords = _transform.GetMapCoordinates(cultist);
        var slotsToEquip = new (string Slot, EntProtoId Proto)[]
        {
            ("outerClothing", cfg.CultistRobePrototype),
            ("head", cfg.CultistHoodPrototype),
            ("shoes", cfg.CultistShoesPrototype),
        };

        foreach (var (slot, proto) in slotsToEquip)
        {
            if (_inventory.TryGetSlotEntity(cultist, slot, out var existing))
            {
                _inventory.TryUnequip(cultist, slot, silent: true, force: true);
                QueueDel(existing.Value);
            }

            var item = SpawnPhantomProp(proto, coords, viewer, duration);
            if (!_inventory.TryEquip(cultist, item, slot, silent: true, force: true))
                QueueDel(item);
        }
    }


    private void CopyEquippedClothing(EntityUid source, EntityUid destination, EntityUid viewer, float duration)
    {
        if (!_inventory.TryGetSlots(source, out var slots))
            return;

        var coords = _transform.GetMapCoordinates(destination);
        foreach (var slot in slots)
        {
            if (!_inventory.TryGetSlotEntity(source, slot.Name, out var item))
                continue;

            var itemProto = MetaData(item.Value).EntityPrototype?.ID;
            if (itemProto == null)
                continue;

            var fakeItem = SpawnPhantomProp(itemProto, coords, viewer, duration);
            RemComp<SuitSensorComponent>(fakeItem);
            if (!_inventory.TryEquip(destination, fakeItem, slot.Name, silent: true, force: true))
                QueueDel(fakeItem);
        }
    }

    private void TryDespawnOnHit(Entity<HallucinationEntityComponent> ent)
    {
        if (ent.Comp.DespawnOnHit)
            CleanupHallucination(ent.Owner);
    }


    private void StartPhantomSteering(EntityUid uid, EntityUid target, float stopDistance)
    {
        EnsureComp<ActiveNPCComponent>(uid);
        var steering = EnsureComp<NPCSteeringComponent>(uid);
        steering.Range = stopDistance;
        steering.Coordinates = Transform(target).Coordinates;
    }

    private void StopPhantomSteering(EntityUid uid)
    {
        RemComp<NPCSteeringComponent>(uid);
        RemComp<ActiveNPCComponent>(uid);
    }

    private void UpdateSuicideClone(EntityUid uid, HallucinationEntityComponent comp)
    {
        var schizo = TryComp<SchizophreniaComponent>(comp.Viewer, out var viewerComp)
            ? viewerComp
            : new SchizophreniaComponent();
        var cfg = _proto.Index(schizo.Config);

        var viewerCoords = _transform.GetMapCoordinates(comp.Viewer);
        var cloneCoords = _transform.GetMapCoordinates(uid);
        var distToViewer = viewerCoords.MapId == cloneCoords.MapId
            ? (cloneCoords.Position - viewerCoords.Position).Length()
            : float.MaxValue;

        var isVisible = _examine.InRangeUnOccluded(comp.Viewer, uid, cfg.FakeSuicideDetectRadius);
        var hasStopped = distToViewer <= cfg.FakeSuicideStopDistance && isVisible;

        if (hasStopped)
            StopPhantomSteering(uid);
        else if (!comp.SuicideTriggered)
            StartPhantomSteering(uid, comp.Viewer, cfg.FakeSuicideStopDistance);

        if (!comp.SuicideTriggered)
        {
            if (!hasStopped)
                return;

            comp.SuicideTriggered = true;
            comp.SuicideShotTime = _timing.CurTime + TimeSpan.FromSeconds(cfg.FakeSuicideShotDelay);
            comp.DespawnTime = _timing.CurTime + TimeSpan.FromSeconds(
                cfg.FakeSuicideShotDelay + cfg.FakeSuicidePostShotDuration + 2f);

            _sharedSchizo.SyncPhantomEquipmentDespawn(uid, comp.DespawnTime);
            Dirty(uid, comp);

            if (_random.Prob(cfg.FakeSuicideSpeakChance) &&
                _examine.InRangeUnOccluded(comp.Viewer, uid, cfg.FakeSuicideSpeakRadius) &&
                TryComp<ActorComponent>(comp.Viewer, out var viewerActor))
            {
                var phraseId = _random.Next(1, cfg.FakeSuicidePhraseCount + 1);
                var phrase = Loc.GetString($"schizophrenia-suicide-{phraseId}", ("name", MetaData(comp.Viewer).EntityName));
                var wrapped = Loc.GetString(
                    "chat-manager-entity-say-wrap-message",
                    ("entityName", MetaData(uid).EntityName),
                    ("verb", Loc.GetString("chat-speech-verb-default")),
                    ("fontType", "Default"),
                    ("fontSize", 12),
                    ("message", FormattedMessage.EscapeText(phrase)));
                _chatManager.ChatMessageToOne(ChatChannel.Local, phrase, wrapped, uid, false, viewerActor.PlayerSession.Channel);
            }

            return;
        }

        if (comp.SuicideShotTime != TimeSpan.Zero && _timing.CurTime >= comp.SuicideShotTime)
        {
            StopPhantomSteering(uid);
            comp.HasShot = true;
            ExecuteFakeSuicideShot(uid, comp);
        }
    }

    private void ExecuteFakeSuicideShot(EntityUid clone, HallucinationEntityComponent comp)
    {
        if (!Exists(clone))
            return;

        var schizo = TryComp<SchizophreniaComponent>(comp.Viewer, out var viewerComp)
            ? viewerComp
            : new SchizophreniaComponent();
        var cfg = _proto.Index(schizo.Config);

        var viewerFilter = Filter.Entities(comp.Viewer);
        _audio.PlayEntity(cfg.FakeGunshotSound, viewerFilter, clone, false, AudioParams.Default.WithVolume(2f));
        _audio.PlayGlobal(cfg.FakeSuicideShockedSound, viewerFilter, false, AudioParams.Default.WithVolume(4f));

        if (TryComp<ActorComponent>(comp.Viewer, out var viewerActor))
        {
            RaiseNetworkEvent(
                new SchizophreniaHallucinationEvent(
                    HallucinationType.FakeSuicide,
                    GetNetEntity(comp.Viewer),
                    cfg.FakeSuicideVignetteDuration),
                viewerActor.PlayerSession);
        }

        comp.DespawnTime = _timing.CurTime + TimeSpan.FromSeconds(cfg.FakeSuicidePostShotDuration);
        Dirty(clone, comp);

        _sharedSchizo.SyncPhantomEquipmentDespawn(clone, comp.DespawnTime);
        if (TryComp<SchizophreniaComponent>(comp.Viewer, out var activeSchizo))
            activeSchizo.ActiveHallucinationEndTime = comp.DespawnTime;

        if (TryComp<HandsComponent>(clone, out var hands))
        {
            foreach (var held in _hands.EnumerateHeld((clone, hands)))
            {
                _hands.TryDrop((clone, hands), held);
                if (TryComp<HallucinationEntityComponent>(held, out var gunHallu))
                {
                    gunHallu.DespawnTime = comp.DespawnTime;
                    Dirty(held, gunHallu);
                }
            }
        }

        _sharedSchizo.KillPhantomBody(clone, "Piercing", 300);
    }

    /// <summary>
    /// Возвращает подменённый голос TTS говорящего, если у слушателя активна галлюцинация одинаковых лиц.
    /// </summary>
    /// <returns>True, если голос нужно подменить.</returns>
    public bool TryGetSameFaceVoice(EntityUid listener, EntityUid speaker, out ProtoId<TTSVoicePrototype> voiceId)
    {
        voiceId = default;
        if (listener == speaker || !HasComp<HumanoidProfileComponent>(speaker))
            return false;

        if (!_activeSameFace.TryGetValue(listener, out var state) ||
            state.VoiceId == null ||
            _timing.CurTime >= state.EndTime)
        {
            return false;
        }

        ProtoId<SchizophreniaPrototype> configId = TryComp<SchizophreniaComponent>(listener, out var comp)
            ? comp.Config
            : "DefaultSchizophrenia";
        var cfg = _proto.Index(configId);

        if (_status.HasStatusEffect(listener, cfg.SuppressionStatusEffect))
            return false;

        var listenerCoords = _transform.GetMapCoordinates(listener);
        var speakerCoords = _transform.GetMapCoordinates(speaker);
        if (listenerCoords.MapId != speakerCoords.MapId ||
            (listenerCoords.Position - speakerCoords.Position).Length() > cfg.SameFaceRadius)
        {
            return false;
        }

        voiceId = state.VoiceId.Value;
        return true;
    }


    private void PreparePhantomComponents(EntityUid uid)
    {
        RemComp<GhostRoleComponent>(uid);
        RemComp<GhostTakeoverAvailableComponent>(uid);
        RemComp<ButcherableComponent>(uid);
        RemComp<SurgeryTargetComponent>(uid);
        RemComp<BloodstreamComponent>(uid);
        RemComp<NukeOperativeComponent>(uid);
        RemComp<MeleeChemicalInjectorComponent>(uid);
        RemComp<SolutionManagerComponent>(uid);
        _sharedSchizo.PrepareCommonPhantomComponents(uid);
    }


    private bool TryFindPersonalLayer(EntityUid viewer, out ushort layer)
    {
        if (_activeViewerLayers.TryGetValue(viewer, out layer))
            return true;

        if (TryComp<SchizophreniaComponent>(viewer, out var comp) &&
            comp.PersonalVisibilityLayer != 0 &&
            !_activeViewerLayers.ContainsValue(comp.PersonalVisibilityLayer))
        {
            layer = comp.PersonalVisibilityLayer;
            return true;
        }

        foreach (var candidate in VisibilityLayerPool)
        {
            if (!_activeViewerLayers.ContainsValue(candidate))
            {
                layer = candidate;
                return true;
            }
        }

        layer = 0;
        return false;
    }

    private bool CanAssignPersonalLayer(EntityUid viewer)
    {
        return TryFindPersonalLayer(viewer, out _);
    }

    private bool TryGetOrAssignPersonalLayer(EntityUid viewer, out ushort layer)
    {
        if (!TryFindPersonalLayer(viewer, out layer))
            return false;

        if (TryComp<SchizophreniaComponent>(viewer, out var schizoComp))
        {
            schizoComp.PersonalVisibilityLayer = layer;
            Dirty(viewer, schizoComp);
        }

        _activeViewerLayers[viewer] = layer;
        return true;
    }


    private void CleanupHallucination(EntityUid uid)
    {
        EntityUid? viewer = TryComp<HallucinationEntityComponent>(uid, out var hallu) ? hallu.Viewer : null;

        _sharedSchizo.ForEachPhantomGear(uid, item => QueueDel(item));
        QueueDel(uid);

        if (viewer != null && Exists(viewer.Value))
            ReleaseViewerVisibilityIfEmpty(viewer.Value, uid);
    }

    private void CleanupAllHallucinationsForViewer(EntityUid viewer)
    {
        var toDelete = new List<EntityUid>();
        var query = EntityQueryEnumerator<HallucinationEntityComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (comp.Viewer == viewer)
                toDelete.Add(uid);
        }

        foreach (var uid in toDelete)
            CleanupHallucination(uid);

        ClearViewerVisibilityMask(viewer);
    }

    private void ReleaseViewerVisibilityIfEmpty(EntityUid viewer, EntityUid deletingUid)
    {
        var query = EntityQueryEnumerator<HallucinationEntityComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (uid == deletingUid || TerminatingOrDeleted(uid) || EntityManager.IsQueuedForDeletion(uid))
                continue;

            if (comp.Viewer == viewer)
                return;
        }

        ClearViewerVisibilityMask(viewer);
    }

    private void ClearViewerVisibilityMask(EntityUid viewer)
    {
        _activeViewerLayers.Remove(viewer);

        if (TryComp<SchizophreniaComponent>(viewer, out var schizoComp))
        {
            schizoComp.PersonalVisibilityLayer = 0;
            Dirty(viewer, schizoComp);
        }

        _eye.RefreshVisibilityMask(viewer);
    }

    private void SetupPhantomVisibility(
        EntityUid phantom,
        EntityUid viewer,
        float duration,
        bool despawnOnHit,
        bool despawnOnInteract)
    {
        if (!TryGetOrAssignPersonalLayer(viewer, out var layer))
            return;

        SetupPhantomVisibilityRecursive(phantom, viewer, layer, duration, despawnOnHit, despawnOnInteract);
        _eye.RefreshVisibilityMask(viewer);
    }

    private void SetupPhantomVisibilityRecursive(
        EntityUid entity,
        EntityUid viewer,
        ushort layer,
        float duration,
        bool despawnOnHit,
        bool despawnOnInteract)
    {
        var comp = EnsureComp<HallucinationEntityComponent>(entity);
        comp.Viewer = viewer;
        comp.DespawnTime = _timing.CurTime + TimeSpan.FromSeconds(duration);
        comp.DespawnOnHit = despawnOnHit;
        comp.DespawnOnInteract = despawnOnInteract;

        Dirty(entity, comp);

        var vis = EnsureComp<VisibilityComponent>(entity);
        _visibility.SetLayer((entity, vis), layer);

        var children = Transform(entity).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            SetupPhantomVisibilityRecursive(child, viewer, layer, duration, despawnOnHit, despawnOnInteract);
        }
    }


    private void MarkStartingGearAsPhantom(EntityUid mob, EntityUid viewer, float duration)
    {
        _sharedSchizo.ForEachPhantomGear(mob, item => MarkEntityTreeAsPhantom(item, viewer, duration));
    }

    private void MarkEntityTreeAsPhantom(EntityUid root, EntityUid viewer, float duration)
    {
        SetupPhantomVisibility(root, viewer, duration, despawnOnHit: false, despawnOnInteract: false);
        if (TryComp<PhysicsComponent>(root, out var physics))
            _physics.SetCanCollide(root, false, body: physics);

        if (!TryComp<ContainerManagerComponent>(root, out var containerMgr))
            return;

        foreach (var container in containerMgr.Containers.Values)
        {
            foreach (var contained in container.ContainedEntities)
                MarkEntityTreeAsPhantom(contained, viewer, duration);
        }
    }

    #endregion
}
