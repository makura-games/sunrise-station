using Content.Shared.Bed.Sleep;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.CombatMode;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Emoting;
using Content.Shared.Examine;
using Content.Shared.Explosion;
using Content.Shared.FixedPoint;
using Content.Shared.Hands;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Maps;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Physics;
using Content.Shared.Pointing;
using Content.Shared.Projectiles;
using Content.Shared.Speech.Components;
using Content.Shared.SSDIndicator;
using Content.Shared.Standing;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Events;
using Robust.Shared.Player;
using Robust.Shared.Random;

namespace Content.Shared._Sunrise.Schizophrenia;

/// <summary>
/// Общая логика управления фантомными сущностями и их поведением при галлюцинациях.
/// </summary>
public sealed partial class SharedSchizophreniaSystem
{

    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private ITileDefinitionManager _tileDefManager = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedSolutionContainerSystem _solution = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedEyeSystem _eye = default!;

    /// <summary>
    /// Обновляет состояние активных фантомных сущностей, их движение и время жизни.
    /// </summary>
        public void UpdateHallucinations(float frameTime)
    {
        if (_net.IsClient)
            return;
        var schizoQuery = GetEntityQuery<SchizophreniaComponent>();
        var moveQuery = GetEntityQuery<MovementSpeedModifierComponent>();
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
                var baseSprint = moveQuery.TryGetComponent(uid, out var moveMod) ? moveMod.BaseSprintSpeed : 4.5f;
                var multiplier = schizoQuery.TryGetComponent(comp.Viewer, out var viewerSchizo)
                    ? _proto.Index(viewerSchizo.Config).RusherSpeedMultiplier
                    : 2.7f;

                if (!TryMovePhantomToViewer(uid, comp, baseSprint * multiplier, 0.85f, frameTime))
                    continue;

                if (_timing.CurTime >= comp.NextFootstepTime)
                {
                    comp.NextFootstepTime = _timing.CurTime + TimeSpan.FromSeconds(0.14);
                    PlayRusherStepSound(uid, comp.Viewer, _transform.GetMapCoordinates(uid));
                }

                continue;
            }

            if (comp.IsCultistApproacher)
            {
                var speed = schizoQuery.TryGetComponent(comp.Viewer, out var viewerSchizo)
                    ? _proto.Index(viewerSchizo.Config).CultistApproachSpeed
                    : 0.32f;
                TryMovePhantomToViewer(uid, comp, speed, 0f, frameTime);
                continue;
            }

            if (comp.IsSuicideClone && !comp.HasShot && Exists(comp.Viewer))
            {
                var ev = new UpdateSuicideCloneEvent(comp);
                RaiseLocalEvent(uid, ref ev);
            }
        }
    }

    #region Обработчики событий

    [SubscribeLocalEvent]
    public void OnHallucinationMeleeHit(Entity<HallucinationEntityComponent> ent, ref MeleeHitEvent args)
    {
        args.Handled = true;
        if (args.HitEntities.Count == 0 || !Exists(ent.Comp.Viewer))
            return;

        if (TryComp<MeleeWeaponComponent>(ent.Owner, out var melee) && melee.HitSound != null)
            _audio.PlayEntity(melee.HitSound, ent.Comp.Viewer, args.HitEntities[0]);
    }

    [SubscribeLocalEvent]
    public void OnHallucinationUnequippedHand(Entity<HallucinationEntityComponent> ent, ref GotUnequippedHandEvent args)
    {
        if (TryComp<HallucinationEntityComponent>(args.User, out var ownerHallu) && ownerHallu.HasShot)
            return;

        PredictedQueueDel(ent.Owner);
    }

    [SubscribeLocalEvent]
    public void OnHallucinationInteract(Entity<HallucinationEntityComponent> ent, ref InteractHandEvent args)
    {
        if (HasComp<ItemComponent>(ent.Owner))
        {
            args.Handled = true;
            PredictedQueueDel(ent.Owner);
            return;
        }

        if (ent.Comp.DespawnOnInteract)
        {
            args.Handled = true;
            CleanupHallucination(ent.Owner);
        }
    }

    [SubscribeLocalEvent]
    public void OnHallucinationBeforeEquipHand(Entity<HallucinationEntityComponent> ent, ref BeforeGettingEquippedHandEvent args)
    {
        if (HasComp<HallucinationEntityComponent>(args.User))
            return;

        args.Cancelled = true;
        PredictedQueueDel(ent.Owner);
    }

    [SubscribeLocalEvent]
    public void OnHallucinationAttemptShoot(Entity<HallucinationEntityComponent> ent, ref AttemptShootEvent args)
    {
        args.Cancelled = true;
    }

    [SubscribeLocalEvent]
    public void OnHallucinationAttacked(Entity<HallucinationEntityComponent> ent, ref AttackedEvent args)
    {
        if (ent.Comp.DespawnOnHit)
            CleanupHallucination(ent.Owner);
    }

    [SubscribeLocalEvent]
    public void OnHallucinationDisarmed(Entity<HallucinationEntityComponent> ent, ref DisarmedEvent args)
    {
        if (ent.Comp.DespawnOnHit)
            CleanupHallucination(ent.Owner);
    }

    [SubscribeLocalEvent]
    public void OnHallucinationThrowHitBy(Entity<HallucinationEntityComponent> ent, ref ThrowHitByEvent args)
    {
        if (ent.Comp.DespawnOnHit)
            CleanupHallucination(ent.Owner);
    }

    [SubscribeLocalEvent]
    public void OnHallucinationDamageDealt(Entity<HallucinationEntityComponent> ent, ref DamageDealtEvent args)
    {
        if (!ent.Comp.DespawnOnHit || args.Origin != ent.Comp.Viewer)
            return;

        CleanupHallucination(ent.Owner);
    }

    [SubscribeLocalEvent]
    private void OnHallucinationPreventCollide(Entity<HallucinationEntityComponent> ent, ref PreventCollideEvent args)
    {
        if (ent.Comp.IsShadowStalker && (args.OtherFixture.CollisionLayer & (int)CollisionGroup.WallLayer) != 0)
            return;

        var other = args.OtherEntity;
        if (other == ent.Comp.Viewer)
            return;

        if (TryComp<ProjectileComponent>(other, out var proj) && proj.Shooter == ent.Comp.Viewer)
            return;

        if (TryComp<ThrownItemComponent>(other, out var thrown) && thrown.Thrower == ent.Comp.Viewer)
            return;

        args.Cancelled = true;
    }

    [SubscribeLocalEvent]
    public void OnHallucinationExplosion(Entity<HallucinationEntityComponent> ent, ref GetExplosionResistanceEvent args)
    {
        if (ent.Comp.DespawnOnHit)
            CleanupHallucination(ent.Owner);
    }

    #endregion

    public void CleanupHallucination(EntityUid uid)
    {
        EntityUid? viewer = TryComp<HallucinationEntityComponent>(uid, out var hallu) ? hallu.Viewer : null;

        ForEachPhantomGear(uid, item => PredictedQueueDel(item));
        PredictedQueueDel(uid);

        if (viewer != null && Exists(viewer.Value))
        {
            var ev = new PhantomCleanedUpEvent(uid);
            RaiseLocalEvent(viewer.Value, ref ev);
        }
    }
    /// <summary>
    /// Выполняет действие для всех предметов в слотах инвентаря и руках фантома.
    /// </summary>
    public void ForEachPhantomGear(EntityUid mob, Action<EntityUid> action)
    {
        if (_inventory.TryGetSlots(mob, out var slots))
        {
            foreach (var slot in slots)
            {
                if (_inventory.TryGetSlotEntity(mob, slot.Name, out var item))
                    action(item.Value);
            }
        }

        if (TryComp<HandsComponent>(mob, out var hands))
        {
            foreach (var held in _hands.EnumerateHeld((mob, hands)))
                action(held);
        }
    }

    /// <summary>
    /// Синхронизирует время деспавна экипировки фантома.
    /// </summary>
    public void SyncPhantomEquipmentDespawn(EntityUid phantom, TimeSpan despawnTime)
    {
        ForEachPhantomGear(phantom, item =>
        {
            if (TryComp<HallucinationEntityComponent>(item, out var hallu))
            {
                hallu.DespawnTime = despawnTime;
                Dirty(item, hallu);
            }
        });
    }


    /// <summary>
    /// Наносит фантому летальный урон и укладывает его на пол.
    /// </summary>
    public void KillPhantomBody(EntityUid uid, string damageType, int amount)
    {
        var lethal = new DamageSpecifier();
        lethal.DamageDict.Add(damageType, FixedPoint2.New(amount));
        _damageable.TryChangeDamage(uid, lethal, ignoreResistances: true);
        _standing.Down(uid, playSound: false, dropHeldItems: false);
    }

    /// <summary>
    /// Очищает общие геймплейные компоненты у сущности-фантома.
    /// </summary>
    public void PrepareCommonPhantomComponents(EntityUid uid)
    {
        RemComp<MindContainerComponent>(uid);
        RemComp<SSDIndicatorComponent>(uid);
        RemComp<SolutionRegenerationComponent>(uid);
        RemComp<EmotingComponent>(uid);
        RemComp<VocalComponent>(uid);

        if (_solution.TryGetSolution(uid, "melee", out var meleeSol))
            _solution.RemoveAllSolution(meleeSol.Value);
    }
    public bool TryPickNearbyMob(EntityUid player, float radius, bool requireHumanoid, out EntityUid chosen)
    {
        chosen = EntityUid.Invalid;
        var coords = _transform.GetMapCoordinates(player);
        var candidates = new List<EntityUid>();

        foreach (var mob in _lookup.GetEntitiesInRange<MobStateComponent>(coords, radius))
        {
            var uid = mob.Owner;
            if (uid == player)
                continue;

            if (requireHumanoid &&
                (_mobState.IsDead(uid, mob.Comp) ||
                 HasComp<HallucinationEntityComponent>(uid) ||
                 !HasComp<HumanoidProfileComponent>(uid)))
            {
                continue;
            }

            if (!_examine.InRangeUnOccluded(player, uid, radius))
                continue;

            candidates.Add(uid);
        }

        if (candidates.Count == 0)
            return false;

        chosen = _random.Pick(candidates);
        return true;
    }

    [SubscribeLocalEvent(before: [typeof(SleepingSystem)])]
    private void OnWakeActionAttempt(Entity<SchizophreniaComponent> ent, ref WakeActionEvent args)
    {
        if (_timing.CurTime < ent.Comp.CultistAbductionEndTime)
            args.Handled = true;
    }

    [SubscribeLocalEvent]
    private void OnDamageModify(Entity<DamageableComponent> ent, ref DamageModifyEvent args)
    {
        if (args.Origin == null)
            return;

        var origin = args.Origin.Value;
        if (!TryComp(origin, out TransformComponent? xform))
            return;

        if (HasComp<HallucinationEntityComponent>(origin) ||
            HasComp<HallucinationEntityComponent>(xform.ParentUid))
        {
            args.Damage = new();
        }
    }



    [SubscribeLocalEvent]
    private void OnHallucinationPointed(Entity<HallucinationEntityComponent> ent, ref PointingAttemptEvent args)
    {
        if (ent.Comp.DespawnOnHit)
            CleanupHallucination(ent.Owner);
    }

    [SubscribeLocalEvent]
    private void OnExamined(Entity<SchizophreniaComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        var cfg = _proto.Index(ent.Comp.Config);
        if (ent.Comp.SeverityStage != cfg.MaxSeverityStage)
            return;

        args.PushMarkup(Loc.GetString("schizophrenia-examine-critical", ("target", Identity.Entity(ent.Owner, EntityManager))));
    }


    public bool HasActiveHallucination(EntityUid viewer, SchizophreniaComponent comp, TimeSpan now)
    {
        if (now < comp.ActiveHallucinationEndTime)
            return true;

        var query = EntityQueryEnumerator<HallucinationEntityComponent>();
        while (query.MoveNext(out _, out var hallu))
        {
            if (hallu.Viewer == viewer)
                return true;
        }

        return false;
    }
    public bool HasOtherPlayersNearby(EntityUid player, float radius)
    {
        var coords = _transform.GetMapCoordinates(player);
        foreach (var mob in _lookup.GetEntitiesInRange<MobStateComponent>(coords, radius))
        {
            if (mob.Owner == player)
                continue;

            if (HasComp<ActorComponent>(mob.Owner) && !_mobState.IsDead(mob.Owner, mob.Comp))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Ищет скрытый за стеной шлюз или тайл пола вне прямой видимости игрока.
    /// </summary>
    /// <returns>True, если скрытая точка найдена.</returns>
    public bool TryFindOccludedWallSource(EntityUid player, out MapCoordinates result)
    {
        var origin = _transform.GetMapCoordinates(player);
        result = origin;

        var hiddenDoors = new List<MapCoordinates>();
        foreach (var door in _lookup.GetEntitiesInRange<Content.Shared.Doors.Components.DoorComponent>(origin, 11f))
        {
            var doorCoords = _transform.GetMapCoordinates(door.Owner);
            if (3.5f > (doorCoords.Position - origin.Position).Length())
                continue;

            if (!_examine.InRangeUnOccluded(player, door.Owner, 12f))
                hiddenDoors.Add(doorCoords);
        }

        if (hiddenDoors.Count > 0)
        {
            result = _random.Pick(hiddenDoors);
            return true;
        }

        if (!_map.TryFindGridAt(origin, out var gridUid, out var grid))
            return false;

        for (var i = 0; i < 30; i++)
        {
            var angle = _random.NextAngle();
            var dist = _random.NextFloat(4f, 9f);
            var candidate = new MapCoordinates(origin.Position + angle.ToVec() * dist, origin.MapId);

            var tileIndices = _map.WorldToTile(gridUid, grid, candidate.Position);
            if (!_map.TryGetTileRef(gridUid, grid, tileIndices, out var tileRef) || tileRef.Tile.IsEmpty)
                continue;

            if (!_examine.InRangeUnOccluded(player, _transform.ToCoordinates(candidate), 12f))
            {
                result = candidate;
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Ищет свободную проходимую точку вокруг сущности в заданном радиусе.
    /// </summary>
    public bool TryFindFreeSpawnCoords(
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

        var dirs = new Vector2i[]
        {
            new(1, 0),
            new(-1, 0),
            new(0, 1),
            new(0, -1),
        };


        while (queue.Count > 0)
        {
            var current = queue.Dequeue();

            foreach (var dir in dirs)
            {
                var next = current + dir;
                if (Math.Abs(next.X - startTile.X) > maxTileRadius ||
                    Math.Abs(next.Y - startTile.Y) > maxTileRadius ||
                    !visited.Add(next) ||
                    !IsTileWalkableForPlayer(origin, gridUid, grid, next))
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
            if (ent == gridUid || ent == origin || !TryComp<FixturesComponent>(ent, out var fixtures))
                continue;

            foreach (var fixture in fixtures.Fixtures.Values)
            {
                if (fixture.Hard && (fixture.CollisionLayer & blockingMask) != 0)
                    return false;
            }
        }

        return true;
    }

    public bool TryMovePhantomToViewer(EntityUid uid, HallucinationEntityComponent comp, float speed, float stopDistance, float frameTime)
    {
        if (!Exists(comp.Viewer))
        {
            CleanupHallucination(uid);
            return false;
        }

        var viewerMap = _transform.GetMapCoordinates(comp.Viewer);
        var phantomMap = _transform.GetMapCoordinates(uid);
        var toViewer = viewerMap.Position - phantomMap.Position;
        var dist = toViewer.Length();

        if (viewerMap.MapId != phantomMap.MapId || (stopDistance > 0f && dist <= stopDistance))
        {
            CleanupHallucination(uid);
            return false;
        }

        if (dist > 0.05f)
        {
            var dir = toViewer / dist;
            var step = MathF.Min(dist, speed * frameTime);
            _transform.SetWorldPosition(uid, phantomMap.Position + dir * step);
            _transform.SetWorldRotation(uid, dir.ToWorldAngle());
        }

        return true;
    }

    /// <summary>
    /// Поворачивает фантома лицом к целевой сущности.
    /// </summary>
    public void FacePhantomToTarget(EntityUid phantom, MapCoordinates spawnCoords, EntityUid target)
    {
        var toViewer = _transform.GetMapCoordinates(target).Position - spawnCoords.Position;
        if (toViewer.LengthSquared() > 0.001f)
            _transform.SetWorldRotation(phantom, toViewer.ToWorldAngle());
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

        _audio.PlayPvs(
            tileDef.FootstepSounds,
            phantom,
            AudioParams.Default.WithVolume(6f).WithPitchScale(1.65f));
    }


}

/// <summary>
/// Локальное событие для обновления логики фейкового суицида двойника.
/// </summary>
[ByRefEvent]
public readonly record struct UpdateSuicideCloneEvent(HallucinationEntityComponent Component);

/// <summary>
/// Локальное событие, поднимаемое при удалении фантомной сущности.
/// </summary>
[ByRefEvent]
public readonly record struct PhantomCleanedUpEvent(EntityUid DeletingUid);

/// <summary>
/// Локальное событие для касания силуэта.
/// </summary>
[ByRefEvent]
public readonly record struct ShadowStalkerCaughtEvent(EntityUid Viewer);
