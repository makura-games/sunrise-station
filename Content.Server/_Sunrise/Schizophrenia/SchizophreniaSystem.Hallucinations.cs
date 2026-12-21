using Content.Server.Chat.Managers;
using Content.Server.Chat.Systems;
using Content.Server.Chemistry.Components;
using Content.Server.Ghost.Roles.Components;
using Content.Server.NPC.Components;
using Content.Server.NPC.HTN;
using Content.Server.NPC.Systems;
using Content.Server.Weapons.Ranged.Systems;
using Content.Server.Humanoid;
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
using Content.Shared.Interaction.Events;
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
using Content.Shared.Weapons.Ranged.Components;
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

namespace Content.Server._Sunrise.Schizophrenia;

public sealed partial class SchizophreniaSystem
{
    [Dependency] private ISerializationManager _serialization = default!;
    [Dependency] private IChatManager _chatManager = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private ChatSystem _chat = default!;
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
    [Dependency] private GunSystem _gun = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private SharedSolutionContainerSystem _solution = default!;
    [Dependency] private SharedVisualBodySystem _visualBody = default!;

    private static readonly ushort[] VisibilityLayerPool =
    [
        1 << 10,
        1 << 11,
        1 << 12,
        1 << 13,
        1 << 14,
        1 << 15
    ];

    private static readonly ProtoId<HTNCompoundPrototype> HostileCritterTask = "SimpleHostileCompound";
    private static readonly ProtoId<NpcFactionPrototype> HostileFaction = "SimpleHostile";

    private int _nextLayerIndex;

    private void UpdateHallucinations()
    {
        var query = EntityQueryEnumerator<HallucinationEntityComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (_timing.CurTime >= comp.DespawnTime)
            {
                CleanupHallucination(uid);
                continue;
            }

            if (!comp.IsSuicideClone || comp.HasShot || !Exists(comp.Viewer))
                continue;

            var schizo = TryComp<SchizophreniaComponent>(comp.Viewer, out var viewerComp)
                ? viewerComp
                : new SchizophreniaComponent();

            var isVisibleToViewer = _examine.InRangeUnOccluded(
                comp.Viewer,
                uid,
                schizo.FakeSuicideDetectRadius);

            // Фаза 1: двойник ждёт, пока игрок увидит его без преград
            if (!comp.SuicideTriggered)
            {
                if (!isVisibleToViewer)
                    continue;

                comp.SuicideTriggered = true;
                comp.SuicideShotTime = _timing.CurTime + TimeSpan.FromSeconds(schizo.FakeSuicideShotDelay);
                comp.DespawnTime = _timing.CurTime + TimeSpan.FromSeconds(
                    schizo.FakeSuicideShotDelay + schizo.FakeSuicidePostShotDuration + schizo.FakeSuicideWaitTimeout);

                if (TryComp<HandsComponent>(uid, out var heldHands))
                {
                    foreach (var held in _hands.EnumerateHeld((uid, heldHands)))
                    {
                        if (TryComp<HallucinationEntityComponent>(held, out var heldHallu))
                            heldHallu.DespawnTime = comp.DespawnTime;
                    }
                }

                var viewerPos = _transform.GetMapCoordinates(comp.Viewer).Position;
                var clonePos = _transform.GetMapCoordinates(uid).Position;
                var toViewer = viewerPos - clonePos;
                var dir = toViewer.LengthSquared() > 0.01f ? toViewer.Normalized() : _random.NextAngle().ToVec();
                var straightTarget = new MapCoordinates(clonePos + dir * schizo.FakeSuicideWalkDistance, _transform.GetMapId(uid));

                EnsureComp<InputMoverComponent>(uid);
                EnsureComp<MobMoverComponent>(uid);
                EnsureComp<ActiveNPCComponent>(uid);
                var steering = EnsureComp<NPCSteeringComponent>(uid);
                steering.Range = 0.2f;
                steering.Coordinates = _transform.ToCoordinates(straightTarget);
                continue;
            }

            // Фаза 2: 2 секунды после обнаружения прошли — останавливаемся, ждём прямого взгляда и стреляемся
            if (comp.SuicideShotTime != TimeSpan.Zero && _timing.CurTime >= comp.SuicideShotTime)
            {
                if (HasComp<NPCSteeringComponent>(uid))
                    RemComp<NPCSteeringComponent>(uid);

                if (HasComp<ActiveNPCComponent>(uid))
                    RemComp<ActiveNPCComponent>(uid);

                if (!isVisibleToViewer)
                    continue;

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

                comp.HasShot = true;
                ExecuteFakeSuicideShot(uid, comp);
            }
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
    private void OnHallucinationInteractionAttempt(Entity<HallucinationEntityComponent> ent, ref InteractionAttemptEvent args)
    {
        if (args.Target == ent.Comp.Viewer)
            return;

        if (args.Target != null && HasComp<HallucinationEntityComponent>(args.Target.Value))
            return;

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

    [SubscribeLocalEvent]
    private void OnHallucinationInteract(Entity<HallucinationEntityComponent> ent, ref InteractHandEvent args)
    {
        if (ent.Comp.DespawnOnInteract)
            CleanupHallucination(ent.Owner);
    }

    /// <summary>
    /// Пытается заспавнить агрессивного фантома рядом с целью.
    /// </summary>
    /// <returns>True, если фантом успешно заспавнен.</returns>
    public bool TrySpawnServerAttacker(Entity<SchizophreniaComponent> target, bool isCritter)
    {
        if (!CanSpawnServerAttacker(target, isCritter, out var spawnCoords))
            return false;

        DoSpawnServerAttacker(target, isCritter, spawnCoords);
        return true;
    }

    /// <summary>
    /// Проверяет наличие прототипов и свободной точки для спавна фантома.
    /// </summary>
    /// <returns>True, если спавн возможен.</returns>
    public bool CanSpawnServerAttacker(Entity<SchizophreniaComponent> target, bool isCritter, out MapCoordinates spawnCoords)
    {
        spawnCoords = default;
        var list = isCritter ? target.Comp.CritterPrototypes : target.Comp.EnemyPrototypes;
        if (list.Count == 0)
            return false;

        return TryFindFreeSpawnCoords(target.Owner, target.Comp.MinAttackerSpawnRadius, target.Comp.MaxAttackerSpawnRadius, out spawnCoords);
    }

    /// <summary>
    /// Спавнит фантомного врага, существо или агрессивного двойника случайного живого игрока с ИИ, видимого только владельцу и наносящего 0 урона.
    /// </summary>
    public void DoSpawnServerAttacker(Entity<SchizophreniaComponent> target, bool isCritter, MapCoordinates spawnCoords)
    {
        var duration = _random.NextFloat(target.Comp.MinAttackerDuration, target.Comp.MaxAttackerDuration);

        EntityUid mob;
        if (!isCritter && _random.Prob(target.Comp.PlayerCloneAttackChance))
        {
            mob = SpawnRandomPlayerClone(target.Owner, spawnCoords, duration, despawnOnHit: true, despawnOnInteract: false);
        }
        else
        {
            var list = isCritter ? target.Comp.CritterPrototypes : target.Comp.EnemyPrototypes;
            var proto = _random.Pick(list);
            mob = Spawn(proto, spawnCoords);
            EntityManager.RunMapInit(mob, MetaData(mob));

            PreparePhantomComponents(mob);
            SetupPhantomVisibility(mob, target.Owner, duration, despawnOnHit: true, despawnOnInteract: false);
        }

        EnsureComp<InputMoverComponent>(mob);
        EnsureComp<MobMoverComponent>(mob);

        if (!TryComp<HandsComponent>(mob, out var hands) || hands.Count == 0)
            _hands.AddHand(mob, "right", HandLocation.Right);

        if (!isCritter && target.Comp.EnemyWeapons.Count > 0)
        {
            var weaponProto = _random.Pick(target.Comp.EnemyWeapons);
            var weapon = Spawn(weaponProto, spawnCoords);
            EntityManager.RunMapInit(weapon, MetaData(weapon));

            SetupPhantomVisibility(weapon, target.Owner, duration, despawnOnHit: false, despawnOnInteract: false);
            _physics.SetCanCollide(weapon, false);
            _hands.TryPickupAnyHand(mob, weapon, checkActionBlocker: false);
        }

        if (!HasComp<MeleeWeaponComponent>(mob))
            EnsureComp<MeleeWeaponComponent>(mob);

        if (TryComp<HallucinationEntityComponent>(mob, out var halluComp))
            halluComp.IsAttacker = true;

        _combat.SetInCombatMode(mob, true);

        var factionComp = EnsureComp<NpcFactionMemberComponent>(mob);
        _faction.ClearFactions((mob, factionComp));
        _faction.AddFaction((mob, factionComp), HostileFaction);

        var exceptionComp = EnsureComp<FactionExceptionComponent>(mob);
        _faction.AggroEntity((mob, exceptionComp), target.Owner);

        var htn = EnsureComp<HTNComponent>(mob);
        htn.RootTask = new HTNCompoundTask { Task = HostileCritterTask };
        _npc.WakeNPC(mob, htn);
    }

    /// <summary>
    /// Спавнит визуального двойника случайного живого игрока в радиусе вокруг цели; когда игрок его находит, двойник идёт по прямой и застреливается.
    /// </summary>
    public void SpawnFakeSuicide(Entity<SchizophreniaComponent> target)
    {
        if (!TryFindFreeSpawnCoords(target.Owner, target.Comp.MinSuicideSpawnRadius, target.Comp.MaxSuicideSpawnRadius, out var spawnCoords))
            return;

        var waitDuration = target.Comp.FakeSuicideWaitTimeout;
        var clone = SpawnRandomPlayerClone(target.Owner, spawnCoords, waitDuration, despawnOnHit: true, despawnOnInteract: true);

        if (TryComp<HallucinationEntityComponent>(clone, out var cloneHallu))
            cloneHallu.IsSuicideClone = true;

        var gun = Spawn(target.Comp.FakeSuicideGunPrototype, spawnCoords);
        EntityManager.RunMapInit(gun, MetaData(gun));
        SetupPhantomVisibility(gun, target.Owner, waitDuration, despawnOnHit: false, despawnOnInteract: false);

        if (!TryComp<HandsComponent>(clone, out var hands) || hands.Count == 0)
            _hands.AddHand(clone, "right", HandLocation.Right);

        _hands.TryPickupAnyHand(clone, gun, checkActionBlocker: false);
    }

    private EntityUid SpawnRandomPlayerClone(
        EntityUid viewer,
        MapCoordinates spawnCoords,
        float duration,
        bool despawnOnHit,
        bool despawnOnInteract)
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

        var template = candidates.Count > 0 ? _random.Pick(candidates) : viewer;
        var protoId = MetaData(template).EntityPrototype?.ID ?? "MobHuman";

        var clone = Spawn(protoId, spawnCoords);
        EntityManager.RunMapInit(clone, MetaData(clone));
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

        CopyEquippedClothing(template, clone, viewer, duration);
        SetupPhantomVisibility(clone, viewer, duration, despawnOnHit, despawnOnInteract);

        return clone;
    }

    private void ExecuteFakeSuicideShot(EntityUid clone, HallucinationEntityComponent comp)
    {
        if (!Exists(clone))
            return;

        var schizo = TryComp<SchizophreniaComponent>(comp.Viewer, out var viewerComp)
            ? viewerComp
            : new SchizophreniaComponent();

        _audio.PlayEntity(schizo.FakeGunshotSound, Filter.Entities(comp.Viewer), clone, false);

        comp.DespawnTime = _timing.CurTime + TimeSpan.FromSeconds(schizo.FakeSuicidePostShotDuration);

        if (TryComp<HandsComponent>(clone, out var hands))
        {
            foreach (var held in _hands.EnumerateHeld((clone, hands)))
            {
                if (TryComp<GunComponent>(held, out var gunComp))
                    _gun.AttemptShoot(clone, (held, gunComp), Transform(clone).Coordinates, clone);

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

    private bool TryFindFreeSpawnCoords(EntityUid origin, float minRadius, float maxRadius, out MapCoordinates result)
    {
        var originCoords = _transform.GetMapCoordinates(origin);
        result = originCoords;

        for (var i = 0; i < 20; i++)
        {
            var angle = _random.NextAngle();
            var dist = _random.NextFloat(minRadius, maxRadius);
            var candidate = new MapCoordinates(originCoords.Position + angle.ToVec() * dist, originCoords.MapId);

            if (!_map.TryFindGridAt(candidate, out var gridUid, out _))
                continue;

            var blocked = false;
            foreach (var ent in _lookup.GetEntitiesInRange(candidate, 0.4f))
            {
                if (ent == gridUid || ent == origin)
                    continue;

                if (!TryComp<FixturesComponent>(ent, out var fixtures))
                    continue;

                foreach (var fixture in fixtures.Fixtures.Values)
                {
                    if (fixture.Hard && (fixture.CollisionLayer & (int)CollisionGroup.Impassable) != 0)
                    {
                        blocked = true;
                        break;
                    }
                }

                if (blocked)
                    break;
            }

            if (!blocked)
            {
                result = candidate;
                return true;
            }
        }

        return false;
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
        RemComp<BloodstreamComponent>(uid);
        RemComp<SSDIndicatorComponent>(uid);
        RemComp<MeleeChemicalInjectorComponent>(uid);
        RemComp<SolutionRegenerationComponent>(uid);

        if (_solution.TryGetSolution(uid, "melee", out var meleeSol))
            _solution.RemoveAllSolution(meleeSol.Value);
    }

    private ushort GetOrAssignPersonalLayer(EntityUid viewer)
    {
        if (TryComp<SchizophreniaComponent>(viewer, out var comp))
        {
            if (comp.PersonalVisibilityLayer == 0)
            {
                comp.PersonalVisibilityLayer = VisibilityLayerPool[_nextLayerIndex % VisibilityLayerPool.Length];
                _nextLayerIndex++;
            }

            return comp.PersonalVisibilityLayer;
        }

        var layer = VisibilityLayerPool[_nextLayerIndex % VisibilityLayerPool.Length];
        _nextLayerIndex++;
        return layer;
    }

    private void SetupPhantomVisibility(
        EntityUid phantom,
        EntityUid viewer,
        float duration,
        bool despawnOnHit,
        bool despawnOnInteract)
    {
        var layer = GetOrAssignPersonalLayer(viewer);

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

        if (Exists(viewer) && TryComp<EyeComponent>(viewer, out var eye))
        {
            var mask = eye.VisibilityMask;
            foreach (var layer in VisibilityLayerPool)
                mask &= (ushort)~layer;

            _eye.SetVisibilityMask(viewer, mask, eye);
        }
    }

    private void ReleaseViewerVisibilityIfEmpty(EntityUid viewer, EntityUid deletingUid)
    {
        var query = EntityQueryEnumerator<HallucinationEntityComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (uid != deletingUid && comp.Viewer == viewer)
                return;
        }

        if (TryComp<EyeComponent>(viewer, out var eye))
        {
            var mask = eye.VisibilityMask;
            foreach (var layer in VisibilityLayerPool)
                mask &= (ushort)~layer;

            _eye.SetVisibilityMask(viewer, mask, eye);
        }
    }
}
