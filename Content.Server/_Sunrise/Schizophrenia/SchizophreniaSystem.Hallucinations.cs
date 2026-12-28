using Content.Server.Chat.Managers;
using Content.Server.Chemistry.Components;
using Content.Server.Ghost.Roles.Components;
using Content.Server.NPC.Components;
using Content.Server.NPC.HTN;
using Content.Server.NPC.Systems;
using Content.Shared.NPC;
using Content.Shared._Sunrise.Schizophrenia;
using Content.Shared.Body.Components;
using Content.Shared.Chat;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.CombatMode;
using Content.Shared.Damage;
using Content.Shared.Examine;
using Content.Shared.Explosion;
using Content.Shared.FixedPoint;
using Content.Shared.Hands;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Components;
using Content.Shared.NPC.Components;
using Content.Shared.NPC.Prototypes;
using Content.Shared.NPC.Systems;
using Content.Shared.Physics;
using Content.Shared.Projectiles;
using Content.Shared.SSDIndicator;
using Content.Shared.Standing;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Events;
using Robust.Server.GameObjects;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Serialization.Manager;
using Robust.Shared.Utility;
using Content.Shared.Body;
using Content.Shared.Item;
using Robust.Shared.Audio;
using Content.Shared.IdentityManagement;
using Content.Shared.Mobs;
using Content.Shared.Emoting;
using Content.Shared.Speech.Components;
using Robust.Shared.Map.Components;
using Content.Shared.Maps;
using Content.Shared.Nutrition.Components;
using Robust.Shared.Containers;
using Content.Shared.Weapons.Ranged.Systems;
using Content.Shared.Popups;
using Content.Shared.Bed.Sleep;

namespace Content.Server._Sunrise.Schizophrenia;

public sealed partial class SchizophreniaSystem
{
    [Dependency] private IdentitySystem _identity = default!;
    [Dependency] private ISerializationManager _serialization = default!;
    [Dependency] private IChatManager _chatManager = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private VisibilitySystem _visibility = default!;
    [Dependency] private SharedEyeSystem _eye = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private NPCSystem _npc = default!;
    [Dependency] private NpcFactionSystem _faction = default!;
    [Dependency] private MetaDataSystem _metaData = default!;
    [Dependency] private SharedCombatModeSystem _combat = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private SharedSolutionContainerSystem _solution = default!;
    [Dependency] private SharedVisualBodySystem _visualBody = default!;
    [Dependency] private ITileDefinitionManager _tileDefManager = default!;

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

    private void UpdateHallucinations(float frameTime)
    {
        var query = EntityQueryEnumerator<HallucinationEntityComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (_timing.CurTime >= comp.DespawnTime)
            {
                CleanupHallucination(uid);
                continue;
            }

            if (comp.IsRusher)
            {
                if (!Exists(comp.Viewer))
                {
                    CleanupHallucination(uid);
                    continue;
                }

                var viewerMap = _transform.GetMapCoordinates(comp.Viewer);
                var rusherMap = _transform.GetMapCoordinates(uid);
                var toViewer = viewerMap.Position - rusherMap.Position;
                var dist = toViewer.Length();

                if (viewerMap.MapId != rusherMap.MapId || dist <= 0.85f)
                {
                    CleanupHallucination(uid);
                    continue;
                }

                var dir = toViewer / dist;
                var baseSprint = TryComp<MovementSpeedModifierComponent>(uid, out var moveMod)
                    ? moveMod.BaseSprintSpeed
                    : 4.5f;
                var multiplier = TryComp<SchizophreniaComponent>(comp.Viewer, out var viewerSchizo)
                    ? viewerSchizo.RusherSpeedMultiplier
                    : 2.7f;

                var step = MathF.Min(dist, baseSprint * multiplier * frameTime);
                _transform.SetWorldPosition(uid, rusherMap.Position + dir * step);
                _transform.SetWorldRotation(uid, dir.ToWorldAngle());

                if (_timing.CurTime >= comp.NextFootstepTime)
                {
                    comp.NextFootstepTime = _timing.CurTime + TimeSpan.FromSeconds(0.14);
                    PlayRusherStepSound(uid, comp.Viewer, rusherMap);
                }

                continue;
            }
            if (comp.IsCultistApproacher)
            {
                if (!Exists(comp.Viewer))
                {
                    CleanupHallucination(uid);
                    continue;
                }

                var viewerMap = _transform.GetMapCoordinates(comp.Viewer);
                var cultistMap = _transform.GetMapCoordinates(uid);
                if (viewerMap.MapId != cultistMap.MapId)
                {
                    CleanupHallucination(uid);
                    continue;
                }

                var toViewer = viewerMap.Position - cultistMap.Position;
                var dist = toViewer.Length();
                if (dist > 0.05f)
                {
                    var dir = toViewer / dist;
                    var speed = TryComp<SchizophreniaComponent>(comp.Viewer, out var viewerSchizo)
                        ? viewerSchizo.CultistApproachSpeed
                        : 0.32f;

                    var step = MathF.Min(dist, speed * frameTime);
                    _transform.SetWorldPosition(uid, cultistMap.Position + dir * step);
                    _transform.SetWorldRotation(uid, dir.ToWorldAngle());
                }

                continue;
            }

            if (!comp.IsSuicideClone || comp.HasShot || !Exists(comp.Viewer))
                continue;

            var schizo = TryComp<SchizophreniaComponent>(comp.Viewer, out var viewerComp)
                ? viewerComp
                : new SchizophreniaComponent();

            var viewerCoords = _transform.GetMapCoordinates(comp.Viewer);
            var cloneCoords = _transform.GetMapCoordinates(uid);
            var distToViewer = viewerCoords.MapId == cloneCoords.MapId
                ? (cloneCoords.Position - viewerCoords.Position).Length()
                : float.MaxValue;

            var isVisibleToViewer = _examine.InRangeUnOccluded(
                comp.Viewer,
                uid,
                schizo.FakeSuicideDetectRadius);

            var hasStopped = distToViewer <= schizo.FakeSuicideStopDistance && isVisibleToViewer;

            if (hasStopped)
            {
                if (HasComp<NPCSteeringComponent>(uid))
                    RemComp<NPCSteeringComponent>(uid);
                if (HasComp<ActiveNPCComponent>(uid))
                    RemComp<ActiveNPCComponent>(uid);
            }
            else if (!comp.SuicideTriggered)
            {
                EnsureComp<ActiveNPCComponent>(uid);
                var activeSteering = EnsureComp<NPCSteeringComponent>(uid);
                activeSteering.Range = schizo.FakeSuicideStopDistance;
                activeSteering.Coordinates = Transform(comp.Viewer).Coordinates;
            }

            // Фаза 1: двойник остановился возле игрока (или уже в упор к нему) и виден ему — произносит реплику и готовится к выстрелу
            if (!comp.SuicideTriggered)
            {
                if (!hasStopped)
                    continue;

                comp.SuicideTriggered = true;
                comp.SuicideShotTime = _timing.CurTime + TimeSpan.FromSeconds(schizo.FakeSuicideShotDelay);
                comp.DespawnTime = _timing.CurTime + TimeSpan.FromSeconds(
                    schizo.FakeSuicideShotDelay + schizo.FakeSuicidePostShotDuration + 2f);

                SyncPhantomEquipmentDespawn(uid, comp.DespawnTime);

                if (_random.Prob(schizo.FakeSuicideSpeakChance) &&
                    _examine.InRangeUnOccluded(comp.Viewer, uid, schizo.FakeSuicideSpeakRadius) &&
                    TryComp<ActorComponent>(comp.Viewer, out var viewerActor))
                {
                    var phraseId = _random.Next(1, schizo.FakeSuicidePhraseCount + 1);
                    var phrase = Loc.GetString($"schizophrenia-suicide-{phraseId}", ("name", MetaData(comp.Viewer).EntityName));
                    var wrapped = Loc.GetString("chat-manager-entity-say-wrap-message",
                        ("entityName", MetaData(uid).EntityName),
                        ("verb", Loc.GetString("chat-speech-verb-default")),
                        ("fontType", "Default"),
                        ("fontSize", 12),
                        ("message", FormattedMessage.EscapeText(phrase)));
                    _chatManager.ChatMessageToOne(ChatChannel.Local, phrase, wrapped, uid, false, viewerActor.PlayerSession.Channel);
                }

                continue;
            }

            // Фаза 2: выдерживаем паузу после реплики, затем производим выстрел
            if (comp.SuicideShotTime != TimeSpan.Zero && _timing.CurTime >= comp.SuicideShotTime)
            {
                if (HasComp<NPCSteeringComponent>(uid))
                    RemComp<NPCSteeringComponent>(uid);

                if (HasComp<ActiveNPCComponent>(uid))
                    RemComp<ActiveNPCComponent>(uid);

                comp.HasShot = true;
                ExecuteFakeSuicideShot(uid, comp);
            }
        }
    }
    private void SyncPhantomEquipmentDespawn(EntityUid phantom, TimeSpan despawnTime)
    {
        if (TryComp<HandsComponent>(phantom, out var heldHands))
        {
            foreach (var held in _hands.EnumerateHeld((phantom, heldHands)))
            {
                if (TryComp<HallucinationEntityComponent>(held, out var heldHallu))
                    heldHallu.DespawnTime = despawnTime;
            }
        }

        if (_inventory.TryGetSlots(phantom, out var invSlots))
        {
            foreach (var slot in invSlots)
            {
                if (_inventory.TryGetSlotEntity(phantom, slot.Name, out var slotEnt) &&
                    TryComp<HallucinationEntityComponent>(slotEnt.Value, out var slotHallu))
                {
                    slotHallu.DespawnTime = despawnTime;
                }
            }
        }
    }
    [SubscribeLocalEvent]
    private void OnHallucinationMeleeHit(Entity<HallucinationEntityComponent> ent, ref MeleeHitEvent args)
    {
        // Подавляем штатную обработку удара, чтобы звук удара не слышали другие игроки вокруг
        args.Handled = true;

        if (args.HitEntities.Count == 0 || !Exists(ent.Comp.Viewer))
            return;

        // Проигрываем звук удара строго только зрителю галлюцинации
        if (TryComp<MeleeWeaponComponent>(ent.Owner, out var melee) && melee.HitSound != null)
        {
            _audio.PlayEntity(melee.HitSound, Filter.Entities(ent.Comp.Viewer), args.HitEntities[0], false);
        }
    }

    [SubscribeLocalEvent]
    private void OnHallucinationUnequippedHand(Entity<HallucinationEntityComponent> ent, ref GotUnequippedHandEvent args)
    {
        // Не удаляем пистолет при штатном выбрасывании в момент суицида двойника
        if (TryComp<HallucinationEntityComponent>(args.User, out var ownerHallu) && ownerHallu.HasShot)
            return;

        QueueDel(ent.Owner);
    }

    [SubscribeLocalEvent]
    private void OnHallucinationInteract(Entity<HallucinationEntityComponent> ent, ref InteractHandEvent args)
    {
        if (HasComp<ItemComponent>(ent.Owner))
        {
            args.Handled = true;
            QueueDel(ent.Owner);
            return;
        }

        if (ent.Comp.DespawnOnInteract)
        {
            args.Handled = true;
            CleanupHallucination(ent.Owner);
        }
    }

    [SubscribeLocalEvent]
    private void OnHallucinationBeforeEquipHand(Entity<HallucinationEntityComponent> ent, ref BeforeGettingEquippedHandEvent args)
    {
        // Разрешаем брать фантомный предмет только самому фантому (например, двойнику-самоубийце), обычным игрокам — запрещаем
        if (HasComp<HallucinationEntityComponent>(args.User))
            return;

        args.Cancelled = true;
        QueueDel(ent.Owner);
    }

    [SubscribeLocalEvent]
    private void OnHallucinationAttemptShoot(Entity<HallucinationEntityComponent> ent, ref AttemptShootEvent args)
    {
        args.Cancelled = true;
    }

    [SubscribeLocalEvent]
    private void OnHallucinationAttacked(Entity<HallucinationEntityComponent> ent, ref AttackedEvent args)
    {
        if (ent.Comp.DespawnOnHit)
            CleanupHallucination(ent.Owner);
    }

    [SubscribeLocalEvent]
    private void OnHallucinationDisarmed(Entity<HallucinationEntityComponent> ent, ref DisarmedEvent args)
    {
        if (ent.Comp.DespawnOnHit)
            CleanupHallucination(ent.Owner);
    }

    [SubscribeLocalEvent]
    private void OnHallucinationThrowHit(Entity<HallucinationEntityComponent> ent, ref ThrowDoHitEvent args)
    {
        if (ent.Comp.DespawnOnHit)
            CleanupHallucination(ent.Owner);
    }

    [SubscribeLocalEvent]
    private void OnHallucinationProjectileHit(Entity<HallucinationEntityComponent> ent, ref ProjectileHitEvent args)
    {
        if (ent.Comp.DespawnOnHit)
            CleanupHallucination(ent.Owner);
    }

    [SubscribeLocalEvent]
    private void OnHallucinationExplosion(Entity<HallucinationEntityComponent> ent, ref GetExplosionResistanceEvent args)
    {
        if (ent.Comp.DespawnOnHit)
            CleanupHallucination(ent.Owner);
    }
    /// <summary>
    /// Пытается заспавнить агрессивного фантома рядом с целью.
    /// </summary>
    /// <returns>True, если фантом успешно заспавнен.</returns>
    public bool TrySpawnServerAttacker(EntityUid target, SchizophreniaComponent comp, bool isCritter)
    {
        if (!CanSpawnServerAttacker(target, comp, isCritter, out var spawnCoords))
            return false;

        return DoSpawnServerAttacker(target, comp, isCritter, spawnCoords);
    }
    /// <summary>
    /// Спавнит стремительного молчаливого фантома за пределами экрана, который бежит к игроку с ускоренными шагами и исчезает при контакте.
    /// </summary>
    public bool SpawnRusherPhantom(EntityUid target, SchizophreniaComponent comp)
    {
        if (!TryFindFreeSpawnCoords(target, comp.MinSuicideSpawnRadius, comp.MaxSuicideSpawnRadius, out var spawnCoords, requireReachablePath: true))
            return false;

        if (!TryGetOrAssignPersonalLayer(target, out _))
            return false;

        var phantom = SpawnRandomPlayerClone(target, spawnCoords, comp.RusherMaxDuration, despawnOnHit: false, despawnOnInteract: false);

        if (TryComp<HallucinationEntityComponent>(phantom, out var hallu))
        {
            hallu.IsRusher = true;
            hallu.NextFootstepTime = _timing.CurTime;
        }

        // Отключаем физические столкновения, чтобы бегун не упирался в стены и косяки
        _physics.SetCanCollide(phantom, false);
        if (TryComp<FixturesComponent>(phantom, out var fixtures))
        {
            foreach (var (id, fixture) in fixtures.Fixtures)
                _physics.SetHard(phantom, fixture, false, fixtures);
        }

        var viewerMap = _transform.GetMapCoordinates(target);
        var toViewer = viewerMap.Position - spawnCoords.Position;
        if (toViewer.LengthSquared() > 0.001f)
            _transform.SetWorldRotation(phantom, toViewer.ToWorldAngle());

        return true;
    }

    /// <summary>
    /// Проверяет наличие прототипов и свободной точки для спавна фантома.
    /// </summary>
    /// <returns>True, если спавн возможен.</returns>
    public bool CanSpawnServerAttacker(EntityUid target, SchizophreniaComponent comp, bool isCritter, out MapCoordinates spawnCoords)
    {
        spawnCoords = default;
        var list = isCritter ? comp.CritterPrototypes : comp.EnemyPrototypes;
        if (list.Count == 0)
            return false;

        if (!CanAssignPersonalLayer(target))
            return false;

        return TryFindFreeSpawnCoords(target, comp.MinAttackerSpawnRadius, comp.MaxAttackerSpawnRadius, out spawnCoords);
    }

    /// <summary>
    /// Спавнит фантомного врага, существо или агрессивного двойника случайного живого игрока с ИИ, видимого только владельцу и наносящего 0 урона.
    /// </summary>
    public bool DoSpawnServerAttacker(EntityUid target, SchizophreniaComponent comp, bool isCritter, MapCoordinates spawnCoords)
    {
        if (!TryGetOrAssignPersonalLayer(target, out _))
            return false;

        var duration = _random.NextFloat(comp.MinAttackerDuration, comp.MaxAttackerDuration);

        EntityUid mob;
        if (!isCritter && _random.Prob(comp.PlayerCloneAttackChance))
        {
            mob = SpawnRandomPlayerClone(target, spawnCoords, duration, despawnOnHit: true, despawnOnInteract: false);
        }
        else
        {
            var list = isCritter ? comp.CritterPrototypes : comp.EnemyPrototypes;
            var proto = _random.Pick(list);
            mob = Spawn(proto, spawnCoords);
            EntityManager.RunMapInit(mob, MetaData(mob));
            MarkStartingGearAsPhantom(mob, target, duration);

            PreparePhantomComponents(mob);
            SetupPhantomVisibility(mob, target, duration, despawnOnHit: true, despawnOnInteract: false);
        }

        EnsureComp<InputMoverComponent>(mob);
        EnsureComp<MobMoverComponent>(mob);

        if (!isCritter &&
            comp.EnemyWeapons.Count > 0 &&
            TryComp<HandsComponent>(mob, out var hands) &&
            hands.Count > 0)
        {
            var weaponProto = _random.Pick(comp.EnemyWeapons);
            var weapon = Spawn(weaponProto, spawnCoords);
            EntityManager.RunMapInit(weapon, MetaData(weapon));

            SetupPhantomVisibility(weapon, target, duration, despawnOnHit: false, despawnOnInteract: false);
            _physics.SetCanCollide(weapon, false);
            _hands.TryPickupAnyHand(mob, weapon, checkActionBlocker: false);
        }

        if (!HasComp<MeleeWeaponComponent>(mob))
            EnsureComp<MeleeWeaponComponent>(mob);

        _combat.SetInCombatMode(mob, true);

        var factionComp = EnsureComp<NpcFactionMemberComponent>(mob);
        _faction.ClearFactions((mob, factionComp));

        var exceptionComp = EnsureComp<FactionExceptionComponent>(mob);
        _faction.AggroEntity((mob, exceptionComp), target);

        var htn = EnsureComp<HTNComponent>(mob);
        htn.RootTask = new HTNCompoundTask { Task = HostileCritterTask };
        _npc.WakeNPC(mob, htn);
        return true;
    }
    /// <summary>
    /// Спавнит вокруг цели окровавленные трупы экипажа и разбросанные органы, видимые только игроку.
    /// </summary>
    /// <returns>True, если заспавнен хотя бы один труп или орган.</returns>
    public bool SpawnBloodyCorpses(EntityUid target, SchizophreniaComponent comp, float duration)
    {
        var spawnedAny = false;
        var nearbyPool = GetNearbyCrewTemplates(target, comp.HideLivingRadius);
        var corpseCount = Math.Max(nearbyPool.Count, _random.Next(comp.MinCorpseCount, comp.MaxCorpseCount + 1));

        for (var i = 0; i < corpseCount; i++)
        {
            EntityUid? template = null;
            MapCoordinates spawnCoords;

            if (nearbyPool.Count > 0)
            {
                var idx = _random.Next(nearbyPool.Count);
                template = nearbyPool[idx];
                nearbyPool.RemoveAt(idx);

                var nearbyCoords = _transform.GetMapCoordinates(template.Value);
                if (nearbyCoords.MapId == _transform.GetMapCoordinates(target).MapId)
                    spawnCoords = nearbyCoords;
                else if (!TryFindFreeSpawnCoords(target, 1.5f, comp.CorpseSpawnRadius, out spawnCoords, requireReachablePath: true))
                    continue;
            }
            else
            {
                if (!TryFindFreeSpawnCoords(target, 1.5f, comp.CorpseSpawnRadius, out spawnCoords, requireReachablePath: true))
                    continue;
            }

            if (!TryGetOrAssignPersonalLayer(target, out _))
                return false;

            var corpse = SpawnPlayerCloneFromTemplate(target, template, spawnCoords, duration, despawnOnHit: true, despawnOnInteract: true);
            _physics.SetCanCollide(corpse, false);

            var lethal = new DamageSpecifier();
            lethal.DamageDict.Add("Slash", FixedPoint2.New(250));
            _damageable.TryChangeDamage(corpse, lethal, ignoreResistances: true);
            _standing.Down(corpse, playSound: false, dropHeldItems: false);
            spawnedAny = true;
        }

        if (comp.HallucinationOrganPrototypes.Count > 0)
        {
            var organCount = _random.Next(comp.MinOrganCount, comp.MaxOrganCount + 1);
            for (var i = 0; i < organCount; i++)
            {
                if (!TryFindFreeSpawnCoords(target, 1.0f, comp.CorpseSpawnRadius, out var organCoords, requireReachablePath: true))
                    continue;

                if (!TryGetOrAssignPersonalLayer(target, out _))
                    return spawnedAny;

                var proto = _random.Pick(comp.HallucinationOrganPrototypes);
                var organ = Spawn(proto, organCoords);
                EntityManager.RunMapInit(organ, MetaData(organ));

                SetupPhantomVisibility(organ, target, duration, despawnOnHit: true, despawnOnInteract: true);
                _physics.SetCanCollide(organ, false);
                spawnedAny = true;
            }
        }

        return spawnedAny;
    }

    private List<EntityUid> GetNearbyCrewTemplates(EntityUid viewer, float radius)
    {
        var candidates = new List<EntityUid>();
        var origin = _transform.GetMapCoordinates(viewer);

        foreach (var ent in _lookup.GetEntitiesInRange<HumanoidProfileComponent>(origin, radius))
        {
            var uid = ent.Owner;
            if (uid == viewer || HasComp<HallucinationEntityComponent>(uid))
                continue;

            if (!TryComp<MobStateComponent>(uid, out var mobState) || !_mobState.IsAlive(uid, mobState))
                continue;

            candidates.Add(uid);
        }

        return candidates;
    }

    private List<EntityUid> GetAliveCrewTemplates(EntityUid viewer)
    {
        var candidates = new List<EntityUid>();
        var mobQuery = EntityQueryEnumerator<HumanoidProfileComponent, MobStateComponent, ActorComponent>();
        while (mobQuery.MoveNext(out var uid, out _, out var mobState, out _))
        {
            if (uid == viewer || HasComp<HallucinationEntityComponent>(uid))
                continue;

            if (!_mobState.IsAlive(uid, mobState))
                continue;

            candidates.Add(uid);
        }

        return candidates;
    }

    private EntityUid SpawnRandomPlayerClone(
        EntityUid viewer,
        MapCoordinates spawnCoords,
        float duration,
        bool despawnOnHit,
        bool despawnOnInteract)
    {
        var candidates = GetAliveCrewTemplates(viewer);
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

        var clone = Spawn(protoId, spawnCoords);
        EntityManager.RunMapInit(clone, MetaData(clone));
        MarkStartingGearAsPhantom(clone, viewer, duration);
        PreparePhantomComponents(clone);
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
        SetupPhantomVisibility(clone, viewer, duration, despawnOnHit, despawnOnInteract);

        return clone;
    }

    /// <summary>
    /// Спавнит визуального двойника случайного живого игрока в радиусе вокруг цели; когда игрок его находит, двойник идёт по прямой и застреливается.
    /// </summary>
    /// <returns>True, если двойник успешно заспавнен.</returns>
    public bool SpawnFakeSuicide(EntityUid target, SchizophreniaComponent comp)
    {
        var existingQuery = EntityQueryEnumerator<HallucinationEntityComponent>();
        while (existingQuery.MoveNext(out _, out var existing))
        {
            if (existing.Viewer == target && existing.IsSuicideClone)
                return false;
        }

        if (!TryFindFreeSpawnCoords(target, comp.MinSuicideSpawnRadius, comp.MaxSuicideSpawnRadius, out var spawnCoords, requireReachablePath: true))
            return false;

        if (!TryGetOrAssignPersonalLayer(target, out _))
            return false;

        var waitDuration = comp.FakeSuicideWaitTimeout;
        var clone = SpawnRandomPlayerClone(target, spawnCoords, waitDuration, despawnOnHit: true, despawnOnInteract: true);

        if (TryComp<HallucinationEntityComponent>(clone, out var cloneHallu))
            cloneHallu.IsSuicideClone = true;

        if (TryComp<FixturesComponent>(clone, out var fixtures))
        {
            foreach (var (id, fixture) in fixtures.Fixtures)
            {
                _physics.SetCollisionMask(clone, id, fixture, (int)CollisionGroup.SmallMobMask, manager: fixtures);
                _physics.SetCollisionLayer(clone, id, fixture, (int)CollisionGroup.SmallMobLayer, manager: fixtures);
            }
        }

        var gun = Spawn(comp.FakeSuicideGunPrototype, spawnCoords);
        EntityManager.RunMapInit(gun, MetaData(gun));
        SetupPhantomVisibility(gun, target, waitDuration, despawnOnHit: false, despawnOnInteract: false);
        _physics.SetCanCollide(gun, false);

        if (!TryComp<HandsComponent>(clone, out var hands) || hands.Count == 0)
            _hands.AddHand(clone, "right", HandLocation.Right);

        _hands.TryPickupAnyHand(clone, gun, checkActionBlocker: false);

        EnsureComp<InputMoverComponent>(clone);
        EnsureComp<MobMoverComponent>(clone);
        EnsureComp<ActiveNPCComponent>(clone);
        var steering = EnsureComp<NPCSteeringComponent>(clone);
        steering.Range = comp.FakeSuicideStopDistance;
        steering.Coordinates = Transform(target).Coordinates;
        return true;
    }

    private void ExecuteFakeSuicideShot(EntityUid clone, HallucinationEntityComponent comp)
    {
        if (!Exists(clone))
            return;

        var schizo = TryComp<SchizophreniaComponent>(comp.Viewer, out var viewerComp)
            ? viewerComp
            : new SchizophreniaComponent();

        var viewerFilter = Filter.Entities(comp.Viewer);
        _audio.PlayEntity(schizo.FakeGunshotSound, viewerFilter, clone, false, AudioParams.Default.WithVolume(2f));
        _audio.PlayGlobal(schizo.FakeSuicideShockedSound, viewerFilter, false, AudioParams.Default.WithVolume(4f));

        if (TryComp<ActorComponent>(comp.Viewer, out var viewerActor))
        {
            RaiseNetworkEvent(
                new SchizophreniaHallucinationEvent(
                    HallucinationType.FakeSuicide,
                    GetNetEntity(comp.Viewer),
                    schizo.FakeSuicideVignetteDuration),
                viewerActor.PlayerSession);
        }

        comp.DespawnTime = _timing.CurTime + TimeSpan.FromSeconds(schizo.FakeSuicidePostShotDuration);
        SyncPhantomEquipmentDespawn(clone, comp.DespawnTime);
        if (TryComp<SchizophreniaComponent>(comp.Viewer, out var activeSchizo))
            activeSchizo.ActiveHallucinationEndTime = comp.DespawnTime;

        if (TryComp<HandsComponent>(clone, out var hands))
        {
            foreach (var held in _hands.EnumerateHeld((clone, hands)))
            {
                _hands.TryDrop((clone, hands), held);
                if (TryComp<HallucinationEntityComponent>(held, out var gunHallu))
                    gunHallu.DespawnTime = comp.DespawnTime;
            }
        }

        var lethal = new DamageSpecifier();
        lethal.DamageDict.Add("Piercing", FixedPoint2.New(300));
        _damageable.TryChangeDamage(clone, lethal, ignoreResistances: true);
        _standing.Down(clone, playSound: false, dropHeldItems: false);
    }

    private bool TryFindFreeSpawnCoords(
        EntityUid origin,
        float minRadius,
        float maxRadius,
        out MapCoordinates result,
        bool requireReachablePath = false)
    {
        var originCoords = _transform.GetMapCoordinates(origin);
        result = originCoords;

        if (!_map.TryFindGridAt(originCoords, out var gridUid, out var grid))
            return false;

        if (requireReachablePath)
            return TryFindReachableTileCoords(origin, originCoords, gridUid, grid, minRadius, maxRadius, out result);

        for (var i = 0; i < 30; i++)
        {
            var angle = _random.NextAngle();
            var dist = _random.NextFloat(minRadius, maxRadius);
            var candidate = new MapCoordinates(originCoords.Position + angle.ToVec() * dist, originCoords.MapId);

            if (!_map.TryFindGridAt(candidate, out var candGridUid, out var candGrid) || candGridUid != gridUid)
                continue;

            var tileIndices = _map.WorldToTile(gridUid, grid, candidate.Position);
            if (!IsTileWalkableForPlayer(origin, gridUid, grid, tileIndices))
                continue;

            result = candidate;
            return true;
        }

        return false;
    }
    /// <summary>
    /// Спавнит вокруг спящего игрока фантомных культистов, один из которых медленно приближается к нему по прямой.
    /// </summary>
    /// <returns>True, если заспавнен хотя бы один культист.</returns>
    public bool SpawnCultistAbduction(EntityUid target, SchizophreniaComponent comp)
    {
        if (!CanAssignPersonalLayer(target))
            return false;

        var spawnPositions = new List<MapCoordinates>(comp.CultistCount);
        for (var i = 0; i < comp.CultistCount; i++)
        {
            if (TryFindFreeSpawnCoords(target, comp.MinCultistSpawnRadius, comp.MaxCultistSpawnRadius, out var coords, requireReachablePath: true))
                spawnPositions.Add(coords);
        }

        if (spawnPositions.Count == 0)
            return false;

        if (!TryGetOrAssignPersonalLayer(target, out _))
            return false;

        var duration = comp.CultistAbductionDuration;
        var viewerMap = _transform.GetMapCoordinates(target);
        var approacherIdx = _random.Next(spawnPositions.Count);

        for (var i = 0; i < spawnPositions.Count; i++)
        {
            var coords = spawnPositions[i];
            var cultist = SpawnRandomPlayerClone(target, coords, duration + 0.5f, despawnOnHit: false, despawnOnInteract: false);
            _physics.SetCanCollide(cultist, false);

            EquipCultistOutfit(cultist, target, comp, duration + 0.5f);

            var toViewer = viewerMap.Position - coords.Position;
            if (toViewer.LengthSquared() > 0.001f)
                _transform.SetWorldRotation(cultist, toViewer.ToWorldAngle());

            if (i == approacherIdx && TryComp<HallucinationEntityComponent>(cultist, out var hallu))
                hallu.IsCultistApproacher = true;
        }

        comp.CultistAbductionEndTime = _timing.CurTime + TimeSpan.FromSeconds(duration);
        _status.TryAddStatusEffectDuration(target, SleepingSystem.StatusEffectForcedSleeping, TimeSpan.FromSeconds(duration));

        if (TryComp<SleepingComponent>(target, out var sleeping))
        {
            sleeping.WakeThreshold = FixedPoint2.New(999);
            Dirty(target, sleeping);
        }

        _audio.PlayGlobal(comp.CultistAbductionSound, Filter.Entities(target), false, AudioParams.Default.WithVolume(2f));

        if (comp.CultistPopupPhraseCount > 0)
        {
            var phraseId = _random.Next(1, comp.CultistPopupPhraseCount + 1);
            _popup.PopupEntity(Loc.GetString($"schizophrenia-cultist-popup-{phraseId}"), target, target, PopupType.LargeCaution);
        }

        return true;
    }

    private void EquipCultistOutfit(EntityUid cultist, EntityUid viewer, SchizophreniaComponent comp, float duration)
    {
        var coords = _transform.GetMapCoordinates(cultist);
        var slotsToEquip = new (string Slot, EntProtoId Proto)[]
        {
            ("outerClothing", comp.CultistRobePrototype),
            ("head", comp.CultistHoodPrototype),
            ("shoes", comp.CultistShoesPrototype),
        };

        foreach (var (slot, proto) in slotsToEquip)
        {
            if (_inventory.TryGetSlotEntity(cultist, slot, out var existing))
            {
                _inventory.TryUnequip(cultist, slot, silent: true, force: true);
                QueueDel(existing.Value);
            }

            var item = Spawn(proto, coords);
            SetupPhantomVisibility(item, viewer, duration, despawnOnHit: false, despawnOnInteract: false);
            _physics.SetCanCollide(item, false);

            if (!_inventory.TryEquip(cultist, item, slot, silent: true, force: true))
                QueueDel(item);
        }
    }


    private bool TryFindReachableTileCoords(
        EntityUid origin,
        MapCoordinates originCoords,
        EntityUid gridUid,
        MapGridComponent grid,
        float minRadius,
        float maxRadius,
        out MapCoordinates result)
    {
        result = originCoords;

        var startTile = _map.WorldToTile(gridUid, grid, originCoords.Position);
        var maxTileRadius = (int)MathF.Ceiling(maxRadius);
        var minDistSq = minRadius * minRadius;
        var maxDistSq = maxRadius * maxRadius;

        var visited = new HashSet<Vector2i> { startTile };
        var queue = new Queue<Vector2i>();
        var validCandidates = new List<MapCoordinates>();

        queue.Enqueue(startTile);

        ReadOnlySpan<Vector2i> dirs =
        [
            new Vector2i(1, 0),
            new Vector2i(-1, 0),
            new Vector2i(0, 1),
            new Vector2i(0, -1),
        ];

        while (queue.Count > 0)
        {
            var current = queue.Dequeue();

            foreach (var dir in dirs)
            {
                var next = current + dir;
                if (Math.Abs(next.X - startTile.X) > maxTileRadius ||
                    Math.Abs(next.Y - startTile.Y) > maxTileRadius)
                    continue;

                if (!visited.Add(next))
                    continue;

                if (!IsTileWalkableForPlayer(origin, gridUid, grid, next))
                    continue;

                queue.Enqueue(next);

                var worldCoords = _map.GridTileToWorld(gridUid, grid, next);
                var distSq = (worldCoords.Position - originCoords.Position).LengthSquared();
                if (distSq >= minDistSq && distSq <= maxDistSq)
                    validCandidates.Add(worldCoords);
            }
        }

        if (validCandidates.Count == 0)
            return false;

        result = _random.Pick(validCandidates);
        return true;
    }

    private bool IsTileWalkableForPlayer(EntityUid origin, EntityUid gridUid, MapGridComponent grid, Vector2i tileIndices)
    {
        if (!_map.TryGetTileRef(gridUid, grid, tileIndices, out var tileRef) || tileRef.Tile.IsEmpty)
            return false;

        const int blockingMask = (int)(
            CollisionGroup.Impassable |
            CollisionGroup.MidImpassable |
            CollisionGroup.HighImpassable |
            CollisionGroup.LowImpassable |
            CollisionGroup.MobLayer |
            CollisionGroup.AirlockLayer);

        var tileCenter = _map.GridTileToWorld(gridUid, grid, tileIndices);
        foreach (var ent in _lookup.GetEntitiesInRange(tileCenter, 0.42f))
        {
            if (ent == gridUid || ent == origin)
                continue;

            if (!TryComp<FixturesComponent>(ent, out var fixtures))
                continue;

            foreach (var fixture in fixtures.Fixtures.Values)
            {
                if (fixture.Hard && (fixture.CollisionLayer & blockingMask) != 0)
                    return false;
            }
        }

        return true;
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

            var fakeItem = Spawn(itemProto, coords);
            SetupPhantomVisibility(fakeItem, viewer, duration, despawnOnHit: false, despawnOnInteract: false);
            _physics.SetCanCollide(fakeItem, false);

            if (!_inventory.TryEquip(destination, fakeItem, slot.Name, silent: true, force: true))
                QueueDel(fakeItem);
        }
    }

    private void PreparePhantomComponents(EntityUid uid)
    {
        RemComp<GhostRoleComponent>(uid);
        RemComp<GhostTakeoverAvailableComponent>(uid);
        RemComp<MindContainerComponent>(uid);
        RemComp<ButcherableComponent>(uid);
        RemComp<BloodstreamComponent>(uid);
        RemComp<SSDIndicatorComponent>(uid);
        RemComp<MeleeChemicalInjectorComponent>(uid);
        RemComp<SolutionRegenerationComponent>(uid);
        RemComp<DeathgaspComponent>(uid);
        RemComp<EmotingComponent>(uid);
        RemComp<VocalComponent>(uid);

        if (_solution.TryGetSolution(uid, "melee", out var meleeSol))
            _solution.RemoveAllSolution(meleeSol.Value);
    }
    private bool CanAssignPersonalLayer(EntityUid viewer)
    {
        if (_activeViewerLayers.ContainsKey(viewer))
            return true;

        if (TryComp<SchizophreniaComponent>(viewer, out var comp) &&
            comp.PersonalVisibilityLayer != 0 &&
            !_activeViewerLayers.ContainsValue(comp.PersonalVisibilityLayer))
        {
            return true;
        }

        foreach (var candidate in VisibilityLayerPool)
        {
            if (!_activeViewerLayers.ContainsValue(candidate))
                return true;
        }

        return false;
    }

    private bool TryGetOrAssignPersonalLayer(EntityUid viewer, out ushort layer)
    {
        if (_activeViewerLayers.TryGetValue(viewer, out layer))
            return true;

        if (TryComp<SchizophreniaComponent>(viewer, out var comp) &&
            comp.PersonalVisibilityLayer != 0 &&
            !_activeViewerLayers.ContainsValue(comp.PersonalVisibilityLayer))
        {
            layer = comp.PersonalVisibilityLayer;
            _activeViewerLayers[viewer] = layer;
            return true;
        }

        foreach (var candidate in VisibilityLayerPool)
        {
            if (!_activeViewerLayers.ContainsValue(candidate))
            {
                layer = candidate;
                if (TryComp<SchizophreniaComponent>(viewer, out var schizoComp))
                    schizoComp.PersonalVisibilityLayer = layer;

                _activeViewerLayers[viewer] = layer;
                return true;
            }
        }

        layer = 0;
        return false;
    }

    private void CleanupHallucination(EntityUid uid)
    {
        EntityUid? viewer = TryComp<HallucinationEntityComponent>(uid, out var hallu) ? hallu.Viewer : null;

        if (_inventory.TryGetSlots(uid, out var slots))
        {
            foreach (var slot in slots)
            {
                if (_inventory.TryGetSlotEntity(uid, slot.Name, out var item))
                    QueueDel(item.Value);
            }
        }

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
            // Игнорируем текущую сущность и все фантомы, уже поставленные в очередь на удаление
            if (uid == deletingUid || TerminatingOrDeleted(uid))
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
            schizoComp.PersonalVisibilityLayer = 0;

        if (TryComp<EyeComponent>(viewer, out var eye))
        {
            var mask = eye.VisibilityMask;
            foreach (var layer in VisibilityLayerPool)
                mask &= (ushort)~layer;

            _eye.SetVisibilityMask(viewer, mask, eye);
        }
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

        var comp = EnsureComp<HallucinationEntityComponent>(phantom);
        comp.Viewer = viewer;
        comp.DespawnTime = _timing.CurTime + TimeSpan.FromSeconds(duration);
        comp.DespawnOnHit = despawnOnHit;
        comp.DespawnOnInteract = despawnOnInteract;

        var vis = EnsureComp<VisibilityComponent>(phantom);
        _visibility.SetLayer((phantom, vis), layer);

        if (TryComp<EyeComponent>(viewer, out var eye))
            _eye.SetVisibilityMask(viewer, eye.VisibilityMask | layer, eye);
    }

    private void MarkStartingGearAsPhantom(EntityUid mob, EntityUid viewer, float duration)
    {
        if (_inventory.TryGetSlots(mob, out var slots))
        {
            foreach (var slot in slots)
            {
                if (_inventory.TryGetSlotEntity(mob, slot.Name, out var item))
                    MarkEntityTreeAsPhantom(item.Value, viewer, duration);
            }
        }

        if (TryComp<HandsComponent>(mob, out var hands))
        {
            foreach (var held in _hands.EnumerateHeld((mob, hands)))
                MarkEntityTreeAsPhantom(held, viewer, duration);
        }
    }

    private void MarkEntityTreeAsPhantom(EntityUid root, EntityUid viewer, float duration)
    {
        SetupPhantomVisibility(root, viewer, duration, despawnOnHit: false, despawnOnInteract: false);
        _physics.SetCanCollide(root, false);

        if (!TryComp<ContainerManagerComponent>(root, out var containerMgr))
            return;

        foreach (var container in containerMgr.Containers.Values)
        {
            foreach (var contained in container.ContainedEntities)
                MarkEntityTreeAsPhantom(contained, viewer, duration);
        }
    }
    private void PlayRusherStepSound(EntityUid phantom, EntityUid viewer, MapCoordinates coords)
    {
        if (!_map.TryFindGridAt(coords, out var gridUid, out var grid))
            return;

        var tileIndices = _map.WorldToTile(gridUid, grid, coords.Position);
        if (!_map.TryGetTileRef(gridUid, grid, tileIndices, out var tileRef) || tileRef.Tile.IsEmpty)
            return;

        if (_tileDefManager[tileRef.Tile.TypeId] is not ContentTileDefinition tileDef || tileDef.FootstepSounds == null)
            return;

        _audio.PlayEntity(
            tileDef.FootstepSounds,
            Filter.Entities(viewer),
            phantom,
            false,
            AudioParams.Default.WithVolume(6f).WithPitchScale(1.65f));
    }
}
