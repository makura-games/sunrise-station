using System.Numerics;
using Content.Shared._Sunrise.Anomaly;
using Content.Shared._Sunrise.TimeDilation;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Damage.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Damage.Systems;
using Content.Shared.Fluids.Components;
using Content.Shared.Ghost.Components;
using Content.Shared.Effects;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.StatusEffectNew;
using Content.Shared.Temperature.Components;
using Content.Shared.Temperature.Systems;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Player;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Spawners;

namespace Content.Server._Sunrise.Anomaly;

public sealed partial class TemporalAnomalySystem
{
    private const int MaxRecallEffectsPerBatch = 96;
    private const float RecallEffectDedupeDistanceSq = 0.0225f;
    private const float RecallFilterClusterDistanceSq = 16f;

    [Dependency] private EntityLookupSystem _recallLookup = default!;
    [Dependency] private SharedAudioSystem _recallAudio = default!;
    [Dependency] private SharedColorFlashEffectSystem _recallFlash = default!;
    [Dependency] private SharedContainerSystem _recallContainers = default!;
    [Dependency] private PullingSystem _recallPulling = default!;
    [Dependency] private SharedBuckleSystem _recallBuckle = default!;
    [Dependency] private SharedPhysicsSystem _recallPhysics = default!;
    [Dependency] private DamageableSystem _recallDamage = default!;
    [Dependency] private BloodstreamSystem _recallBlood = default!;
    [Dependency] private SharedSolutionContainerSystem _recallSolutions = default!;
    [Dependency] private MobStateSystem _recallMobState = default!;
    [Dependency] private SatiationSystem _recallSatiation = default!;
    [Dependency] private SharedTemperatureSystem _recallTemperature = default!;
    [Dependency] private StatusEffectsSystem _recallStatuses = default!;
    [Dependency] private EntityQuery<DamageableComponent> _recallDamageQuery = default!;
    [Dependency] private EntityQuery<PhysicsComponent> _recallPhysicsQuery = default!;
    [Dependency] private EntityQuery<MetaDataComponent> _recallMetaQuery = default!;
    [Dependency] private EntityQuery<MapComponent> _recallMapQuery = default!;
    [Dependency] private EntityQuery<MapGridComponent> _recallGridQuery = default!;
    [Dependency] private EntityQuery<GhostComponent> _recallGhostQuery = default!;
    [Dependency] private EntityQuery<TimedDespawnComponent> _recallDespawnQuery = default!;
    [Dependency] private EntityQuery<MobStateComponent> _recallMobStateQuery = default!;
    [Dependency] private EntityQuery<TemperatureComponent> _recallTemperatureQuery = default!;
    [Dependency] private EntityQuery<BloodstreamComponent> _recallBloodQuery = default!;
    [Dependency] private EntityQuery<SatiationComponent> _recallSatiationQuery = default!;
    [Dependency] private EntityQuery<BuckleComponent> _recallBuckleQuery = default!;
    [Dependency] private EntityQuery<PullableComponent> _recallPullableQuery = default!;
    [Dependency] private EntityQuery<PullerComponent> _recallPullerQuery = default!;

    private readonly SoundSpecifier _recallSound = new SoundPathSpecifier("/Audio/Effects/teleport_arrival.ogg",
        AudioParams.Default.WithVolume(-8f));

    private readonly HashSet<EntityUid> _recallCandidates = new();
    private readonly List<EntityUid> _recalledTargets = new();
    private readonly List<EntityUid> _recalledPuddles = new();
    private readonly Dictionary<EntityUid, EntityUid> _recallRemap = new();
    private readonly HashSet<EntityUid> _recallRespawned = new();
    private readonly List<TemporalAnomalyRecallEffect> _recallEffects = new();
    private readonly List<MapCoordinates> _recallFilterAnchors = new();
    private int _activeRecallFields;
    private bool _restoringRecall;

    private void InitializeRecall()
    {
        UpdatesBefore.Add(typeof(SharedTimedDespawnSystem));
        SubscribeLocalEvent<TemporalAnomalyFieldComponent, MapInitEvent>(OnRecallMapInit);
        SubscribeLocalEvent<TemporalAnomalyFieldComponent, TimedDespawnEvent>(OnRecallDespawn);
        SubscribeLocalEvent<PuddleComponent, EntParentChangedMessage>(OnPuddleParentChanged);
    }

    private void OnRecallMapInit(Entity<TemporalAnomalyFieldComponent> ent, ref MapInitEvent args)
    {
        if (_recallDespawnQuery.HasComp(ent))
            BeginRecall(ent, 0f);
    }

    private void OnRecallDespawn(Entity<TemporalAnomalyFieldComponent> ent, ref TimedDespawnEvent args) =>
        FinishRecall(ent.Comp);

    private void CleanupRecallFieldShutdown(TemporalAnomalyFieldComponent field)
    {
        if (!field.RecallActive)
            return;

        field.RecallActive = false;
        _activeRecallFields = Math.Max(0, _activeRecallFields - 1);
        foreach (var target in field.RecallSnapshots.Keys)
            _capturedTargets.Remove(target);
        field.RecallSnapshots.Clear();
        field.RecallSeen.Clear();
        field.RecallSpawnedPuddles.Clear();
    }

    private void OnPuddleParentChanged(Entity<PuddleComponent> ent, ref EntParentChangedMessage args)
    {
        if (_activeRecallFields <= 0 || _restoringRecall || args.OldParent != null || TerminatingOrDeleted(ent))
            return;

        var puddleTransform = args.Transform;
        if (puddleTransform.MapID == MapId.Nullspace)
            return;

        Vector2? puddleWorldPos = null;
        var puddleCoords = _transform.GetMoverCoordinates(ent, puddleTransform);
        var fields = EntityQueryEnumerator<TemporalAnomalyFieldComponent, TimeDilationFieldComponent, TransformComponent>();
        while (fields.MoveNext(out var fieldUid, out var temporal, out var field, out var fieldTransform))
        {
            if (!temporal.RecallActive || TerminatingOrDeleted(fieldUid) ||
                EntityManager.IsQueuedForDeletion(fieldUid) || fieldTransform.MapID != puddleTransform.MapID ||
                temporal.RecallSnapshots.ContainsKey(ent.Owner))
                continue;

            var radius = _timeDilation.GetFieldRadius((fieldUid, field));
            if (radius <= 0f)
                continue;

            var radiusSq = radius * radius;
            bool inside;
            if (puddleTransform.ParentUid == fieldTransform.ParentUid && fieldTransform.ParentUid == puddleTransform.GridUid)
            {
                inside = Vector2.DistanceSquared(puddleTransform.LocalPosition, fieldTransform.LocalPosition) <= radiusSq;
            }
            else
            {
                puddleWorldPos ??= _transform.GetWorldPosition(puddleTransform);
                inside = Vector2.DistanceSquared(puddleWorldPos.Value, _transform.GetWorldPosition(fieldTransform)) <= radiusSq;
            }

            if (!inside)
                continue;

            temporal.RecallSeen.Add(ent.Owner);
            temporal.RecallSpawnedPuddles[ent.Owner] = puddleCoords;
        }
    }

    private void BeginRecall(EntityUid uid, float minimumRadius)
    {
        if (!_temporalFieldQuery.TryComp(uid, out var temporal) ||
            !_timeFieldQuery.TryComp(uid, out var field))
            return;

        // Повторная пульсация продлевает текущую волну, не перезаписывая первый снимок.
        if (!temporal.RecallActive)
        {
            temporal.RecallActive = true;
            _activeRecallFields++;
        }

        temporal.RecallShrinking = false;
        temporal.RecallMinimumRadius = minimumRadius;
        temporal.StaticCaptureRadius = 0f;
        temporal.LastStaticCaptureCenter = default;
        temporal.LastStaticCaptureCoords = default;
        CaptureRecallTargets((uid, temporal), (uid, field), _pvsTransformQuery.Comp(uid), out _, out _);
    }

    private void UpdateRecall()
    {
        var query =
            EntityQueryEnumerator<TemporalAnomalyFieldComponent, TimeDilationFieldComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var temporal, out var field, out var transform))
        {
            if (!temporal.RecallActive || transform.MapID == MapId.Nullspace || TerminatingOrDeleted(uid) ||
                EntityManager.IsQueuedForDeletion(uid))
                continue;

            CaptureRecallTargets((uid, temporal), (uid, field), transform, out var center, out var radius);
            var shrinking = temporal.RecallShrinking ||
                            (_recallDespawnQuery.TryComp(uid, out var despawn) &&
                             despawn.Lifetime <= field.ShrinkDuration.TotalSeconds);
            if (!shrinking || temporal.RecallSnapshots.Count == 0 && temporal.RecallSpawnedPuddles.Count == 0)
                continue;

            var radiusSquared = radius * radius;
            var checkRadius = radius > temporal.RecallMinimumRadius;
            _recalledTargets.Clear();
            foreach (var (target, snapshot) in temporal.RecallSnapshots)
            {
                if (checkRadius && !IsRecallPointOutsideWave(snapshot.Coordinates, transform, center, radiusSquared))
                    continue;

                _recalledTargets.Add(target);
            }

            if (temporal.RecallSpawnedPuddles.Count > 0)
            {
                _recalledPuddles.Clear();
                foreach (var (puddle, puddleCoords) in temporal.RecallSpawnedPuddles)
                {
                    if (TerminatingOrDeleted(puddle) || EntityManager.IsQueuedForDeletion(puddle))
                    {
                        _recalledPuddles.Add(puddle);
                        continue;
                    }

                    if (!checkRadius || IsRecallPointOutsideWave(puddleCoords, transform, center, radiusSquared))
                    {
                        QueueDel(puddle);
                        _recalledPuddles.Add(puddle);
                    }
                }

                foreach (var puddle in _recalledPuddles)
                    temporal.RecallSpawnedPuddles.Remove(puddle);
            }

            if (_recalledTargets.Count == 0)
                continue;

            RestoreRecallBatch(temporal, _recalledTargets);
            foreach (var target in _recalledTargets)
            {
                temporal.RecallSnapshots.Remove(target);
                _capturedTargets.Remove(target);
            }
        }
    }

    private bool IsRecallPointOutsideWave(
        EntityCoordinates pointCoords,
        TransformComponent fieldTransform,
        MapCoordinates fieldCenter,
        float radiusSquared)
    {
        // На одном гриде достаточно локальных координат, даже если сам грид переместился или повернулся.
        if (pointCoords.EntityId == fieldTransform.ParentUid)
            return Vector2.DistanceSquared(pointCoords.Position, fieldTransform.LocalPosition) >= radiusSquared;

        if (!pointCoords.IsValid(EntityManager))
            return true;

        var point = _transform.ToMapCoordinates(pointCoords);
        return point.MapId != fieldCenter.MapId ||
               Vector2.DistanceSquared(point.Position, fieldCenter.Position) >= radiusSquared;
    }

    private void CaptureRecallTargets(Entity<TemporalAnomalyFieldComponent> ent,
        Entity<TimeDilationFieldComponent> field,
        TransformComponent transform,
        out MapCoordinates center,
        out float radius)
    {
        center = _transform.GetMapCoordinates(ent, transform);
        radius = _timeDilation.GetFieldRadius(field);
        if (center.MapId == MapId.Nullspace || radius <= 0f)
            return;

        // Статичные структуры на гриде не двигаются сами по себе: сканируем статические деревья только
        // при расширении волны или смещении поля, а на каждом тике проверяем лишь подвижные сущности.
        var needStatic = radius > ent.Comp.StaticCaptureRadius ||
                         center.MapId != ent.Comp.LastStaticCaptureCenter.MapId ||
                         Vector2.DistanceSquared(center.Position, ent.Comp.LastStaticCaptureCenter.Position) > 0.0001f ||
                         !transform.Coordinates.Equals(ent.Comp.LastStaticCaptureCoords);

        var flags = needStatic
            ? LookupFlags.Uncontained | LookupFlags.Approximate
            : LookupFlags.Dynamic | LookupFlags.Sundries | LookupFlags.Sensors | LookupFlags.Approximate;

        _recallCandidates.Clear();
        _recallLookup.GetEntitiesInRange(center.MapId, center.Position, radius, _recallCandidates, flags);

        if (needStatic)
        {
            ent.Comp.StaticCaptureRadius = radius;
            ent.Comp.LastStaticCaptureCenter = center;
            ent.Comp.LastStaticCaptureCoords = transform.Coordinates;
        }

        var radiusSquared = radius * radius;
        var fieldParent = transform.ParentUid;
        var fieldLocalPos = transform.LocalPosition;

        foreach (var target in _recallCandidates)
        {
            if (target == field.Comp.ImmuneEntity || ent.Comp.RecallSeen.Contains(target) ||
                TerminatingOrDeleted(target) || EntityManager.IsQueuedForDeletion(target) ||
                (!_recallPhysicsQuery.HasComp(target) && !_recallDamageQuery.HasComp(target)) ||
                _recallMapQuery.HasComp(target) || _recallGridQuery.HasComp(target) || _recallGhostQuery.HasComp(target) ||
                !_recallMetaQuery.TryComp(target, out var meta) || (meta.Flags & MetaDataFlags.InContainer) != 0 ||
                !_pvsTransformQuery.TryComp(target, out var targetTransform) || targetTransform.MapID != center.MapId)
                continue;

            EntityCoordinates coordinates;
            if (targetTransform.ParentUid == fieldParent && fieldParent == targetTransform.GridUid)
            {
                if (Vector2.DistanceSquared(targetTransform.LocalPosition, fieldLocalPos) > radiusSquared)
                    continue;

                coordinates = targetTransform.Coordinates;
            }
            else
            {
                if (Vector2.DistanceSquared(_transform.GetWorldPosition(targetTransform), center.Position) >
                    radiusSquared ||
                    !_transform.TryGetMapOrGridCoordinates(target, out var resolved, targetTransform))
                    continue;

                coordinates = resolved.Value;
            }

            CaptureEntityTree(ent.Comp, target, coordinates, targetTransform, capturedInContainer: false, depth: 0);
        }
    }

    private void FinishRecall(TemporalAnomalyFieldComponent field)
    {
        if (!field.RecallActive)
            return;

        field.RecallActive = false;
        _activeRecallFields = Math.Max(0, _activeRecallFields - 1);
        field.StaticCaptureRadius = 0f;
        field.LastStaticCaptureCenter = default;
        field.LastStaticCaptureCoords = default;

        if (field.RecallSnapshots.Count > 0)
        {
            _recalledTargets.Clear();
            foreach (var target in field.RecallSnapshots.Keys)
                _recalledTargets.Add(target);
            RestoreRecallBatch(field, _recalledTargets);
        }

        if (field.RecallSpawnedPuddles.Count > 0)
        {
            foreach (var puddle in field.RecallSpawnedPuddles.Keys)
            {
                if (Exists(puddle) && !TerminatingOrDeleted(puddle) && !EntityManager.IsQueuedForDeletion(puddle))
                    QueueDel(puddle);
            }
            field.RecallSpawnedPuddles.Clear();
        }

        foreach (var target in field.RecallSnapshots.Keys)
            _capturedTargets.Remove(target);
        field.RecallSnapshots.Clear();
        field.RecallSeen.Clear();
    }

    private void RestoreRecallBatch(TemporalAnomalyFieldComponent field, List<EntityUid> targets)
    {
        _recallRemap.Clear();
        _recallRespawned.Clear();
        _recallEffects.Clear();
        var previousRestoring = _restoringRecall;
        _restoringRecall = true;
        try
        {
            foreach (var target in targets)
            {
                if (field.RecallSnapshots.TryGetValue(target, out var snapshot))
                    RestoreRecallTarget(target, snapshot);
            }

            RestoreRecallAttachments(field, targets, _recallRemap, _recallRespawned);
            FlushRecallEffects();
        }
        finally
        {
            _restoringRecall = previousRestoring;
            _recallRemap.Clear();
            _recallRespawned.Clear();
        }
    }

    private TemporalAnomalySnapshot CaptureRecallState(
        EntityUid target,
        EntityCoordinates coordinates,
        TransformComponent targetTransform,
        bool capturedInContainer)
    {
        var meta = _recallMetaQuery.Comp(target);
        var snapshot = new TemporalAnomalySnapshot
        {
            Coordinates = coordinates,
            LocalRotation = targetTransform.LocalRotation,
            Anchored = targetTransform.Anchored,
            BuckledTo = _recallBuckleQuery.TryComp(target, out var buckleComp) ? buckleComp.BuckledTo : null,
            CapturedInContainer = capturedInContainer,
        };
        if (_recallMobStateQuery.TryComp(target, out var mobState))
            snapshot.MobState = mobState.CurrentState;
        if (_recallDamageQuery.TryComp(target, out var damage))
        {
            snapshot.Damageable = true;
            snapshot.Damage = _recallDamage.CaptureDamageSnapshot((target, damage));
        }
        if (_recallTemperatureQuery.TryComp(target, out var temperature))
            snapshot.Temperature = temperature.Temperature;
        if (_recallBloodQuery.TryComp(target, out var blood))
        {
            snapshot.BloodLevel = _recallBlood.GetBloodLevel((target, blood));
            snapshot.Bleeding = blood.BleedAmount;
        }

        if (_recallSatiationQuery.TryComp(target, out var satiation))
        {
            snapshot.Hunger = _recallSatiation.GetValueOrNull((target, satiation), SatiationSystem.Hunger);
            snapshot.Thirst = _recallSatiation.GetValueOrNull((target, satiation), SatiationSystem.Thirst);
        }

        CaptureRecallStatuses(target, snapshot);
        CaptureExtendedState(target, meta, snapshot);
        return snapshot;
    }

    private void RestoreRecallTarget(EntityUid target, TemporalAnomalySnapshot snapshot)
    {
        var isDeleted = TerminatingOrDeleted(target) || EntityManager.IsQueuedForDeletion(target);
        var wasRespawned = false;
        if (isDeleted)
        {
            if (RespawnRecallTarget(snapshot) is not { } respawned)
                return;

            _recallRemap[target] = respawned;
            _recallRespawned.Add(respawned);
            target = respawned;
            wasRespawned = true;
        }

        if (!snapshot.Coordinates.IsValid(EntityManager) || TerminatingOrDeleted(snapshot.Coordinates.EntityId))
            return;

        var meta = _recallMetaQuery.Comp(target);
        var transform = _pvsTransformQuery.Comp(target);
        var moved = false;
        MapCoordinates departure = default;
        MapCoordinates arrival = default;

        if (!wasRespawned && !snapshot.CapturedInContainer)
        {
            var inContainer = (meta.Flags & MetaDataFlags.InContainer) != 0;
            var buckled = _recallBuckleQuery.TryComp(target, out var buckle) && buckle.BuckledTo != null;
            var needsMove = inContainer || buckled || !transform.Anchored || !snapshot.Anchored ||
                            transform.Coordinates != snapshot.Coordinates;

            if (needsMove)
                departure = _transform.GetMapCoordinates(target, transform);

            // Сначала освобождаем связи штатными API, чтобы контейнеры, руки и физические соединения получили события.
            if (inContainer)
                _recallContainers.TryRemoveFromContainer((target, transform, meta), force: true);
            if (buckled)
                _recallBuckle.Unbuckle((target, buckle!), null);
            if (_recallPullableQuery.TryComp(target, out var pullable) && pullable.BeingPulled)
                _recallPulling.TryStopPull(target, pullable);
            if (_recallPullerQuery.TryComp(target, out var puller) &&
                _recallPullableQuery.TryComp(puller.Pulling, out var pulled))
                _recallPulling.TryStopPull(puller.Pulling!.Value, pulled);

            if (!transform.Anchored || !snapshot.Anchored || transform.Coordinates != snapshot.Coordinates)
            {
                _transform.SetCoordinates(target, transform, snapshot.Coordinates);
                _transform.AttachToGridOrMap(target, transform);
                if (snapshot.Anchored)
                    _transform.AnchorEntity((target, transform));
            }

            if (!transform.LocalRotation.Equals(snapshot.LocalRotation))
                _transform.SetLocalRotation(target, snapshot.LocalRotation, transform);

            if (_recallPhysicsQuery.TryComp(target, out var physics) && physics.BodyType != BodyType.Static)
            {
                if (physics.LinearVelocity != Vector2.Zero)
                    _recallPhysics.SetLinearVelocity(target, Vector2.Zero, body: physics);
                if (physics.AngularVelocity != 0f)
                    _recallPhysics.SetAngularVelocity(target, 0f, body: physics);
            }

            if (needsMove)
            {
                arrival = _transform.GetMapCoordinates(target, transform);
                moved = departure.MapId != arrival.MapId ||
                        Vector2.DistanceSquared(departure.Position, arrival.Position) > 0.001f;
            }
        }
        else if (wasRespawned && !snapshot.CapturedInContainer)
        {
            arrival = _transform.GetMapCoordinates(target, transform);
            moved = true;
        }

        if (snapshot.Damageable && _recallDamageQuery.TryComp(target, out var damage))
            _recallDamage.RestoreDamageSnapshot((target, damage), snapshot.Damage);
        if (snapshot.Temperature is { } savedTemperature &&
            _recallTemperatureQuery.TryComp(target, out var temperature) &&
            temperature.HeatCapacity > 0f)
            _recallTemperature.ChangeHeat((target, temperature),
                (savedTemperature - temperature.Temperature) * temperature.HeatCapacity,
                true);
        if (snapshot.BloodLevel is { } bloodLevel && _recallBloodQuery.TryComp(target, out var blood))
        {
            _recallBlood.TryRegulateBloodLevel((target, blood),
                blood.BloodReferenceSolution.Volume * blood.MaxVolumeModifier,
                bloodLevel);
            if (blood.BloodSolution is { } bloodSolution)
                _recallSolutions.UpdateChemicals(bloodSolution);
            _recallBlood.TryModifyBleedAmount((target, blood), snapshot.Bleeding!.Value - blood.BleedAmount);
        }

        if (_recallSatiationQuery.TryComp(target, out var satiation))
        {
            if (snapshot.Hunger is { } hunger)
                _recallSatiation.SetValue((target, satiation), SatiationSystem.Hunger, hunger);
            if (snapshot.Thirst is { } thirst)
                _recallSatiation.SetValue((target, satiation), SatiationSystem.Thirst, thirst);
        }

        if (snapshot.MobState is { } savedMobState && _recallMobStateQuery.TryComp(target, out var mobState))
            _recallMobState.ChangeMobState(target, savedMobState, mobState);
        RestoreRecallStatuses(target, snapshot);
        RestoreExtendedState(target, snapshot, wasRespawned);

        if (moved && !wasRespawned)
            PlayRecallSound(departure);
        if ((moved || snapshot.MobState != null) && !snapshot.CapturedInContainer)
        {
            if (arrival == default)
                arrival = _transform.GetMapCoordinates(target, transform);
            PlayRecallSound(arrival);
            var visualDeparture = moved && !wasRespawned && departure.MapId != MapId.Nullspace
                ? departure
                : (MapCoordinates?) null;
            var effectRadius = snapshot.MobState != null ? 1.15f : wasRespawned ? 0.95f : 0.80f;
            QueueRecallEffect(arrival, visualDeparture, effectRadius, wasRespawned);
            // Клиентские эффекты не создают серверную сущность с замедляемым таймером удаления.
            _recallFlash.RaiseEffect(Color.FromHex("#B5ECFF"),
                [target],
                Filter.Pvs(target, entityManager: EntityManager));
        }
    }

    private void QueueRecallEffect(
        MapCoordinates arrival,
        MapCoordinates? departure,
        float radius,
        bool respawned)
    {
        if (arrival.MapId == MapId.Nullspace || _recallEffects.Count >= MaxRecallEffectsPerBatch)
            return;

        for (var i = _recallEffects.Count - 1; i >= 0; i--)
        {
            var existing = _recallEffects[i];
            if (existing.Arrival.MapId != arrival.MapId ||
                Vector2.DistanceSquared(existing.Arrival.Position, arrival.Position) > RecallEffectDedupeDistanceSq)
                continue;

            var sameDeparture = existing.Departure == null && departure == null ||
                                existing.Departure is { } exDep && departure is { } curDep &&
                                exDep.MapId == curDep.MapId &&
                                Vector2.DistanceSquared(exDep.Position, curDep.Position) <= RecallEffectDedupeDistanceSq;
            if (!sameDeparture)
                continue;

            _recallEffects[i] = existing with
            {
                Radius = Math.Max(existing.Radius, radius),
                Respawned = existing.Respawned || respawned,
            };
            return;
        }

        _recallEffects.Add(new TemporalAnomalyRecallEffect(arrival, departure, radius, respawned));
    }

    private void FlushRecallEffects()
    {
        if (_recallEffects.Count == 0)
            return;

        _recallFilterAnchors.Clear();
        var filter = Filter.Empty();

        for (var i = 0; i < _recallEffects.Count; i++)
        {
            var effect = _recallEffects[i];
            AddPvsAnchor(filter, effect.Arrival);
            if (effect.Departure is { } departure)
                AddPvsAnchor(filter, departure);
        }

        if (filter.Count > 0)
            RaiseNetworkEvent(new TemporalAnomalyRecallEffectsEvent(new List<TemporalAnomalyRecallEffect>(_recallEffects)), filter);

        _recallEffects.Clear();
        _recallFilterAnchors.Clear();
    }

    private void AddPvsAnchor(Filter filter, MapCoordinates coords)
    {
        if (coords.MapId == MapId.Nullspace)
            return;

        for (var i = 0; i < _recallFilterAnchors.Count; i++)
        {
            var existing = _recallFilterAnchors[i];
            if (existing.MapId == coords.MapId &&
                Vector2.DistanceSquared(existing.Position, coords.Position) <= RecallFilterClusterDistanceSq)
                return;
        }

        _recallFilterAnchors.Add(coords);
        filter.AddPlayersByPvs(coords, entManager: EntityManager, playerMan: _players, cfgMan: _cfg);
    }

    private void PlayRecallSound(MapCoordinates coordinates)
    {
        if (coordinates.MapId == MapId.Nullspace)
            return;

        var position = _transform.ToCoordinates(coordinates);
        _recallAudio.PlayPvs(_recallSound, position);
    }
}
