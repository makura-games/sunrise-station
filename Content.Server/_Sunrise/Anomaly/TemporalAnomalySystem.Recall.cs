using System.Numerics;
using Content.Shared._Sunrise.TimeDilation;
using Content.Shared.Buckle;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Damage.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Damage.Systems;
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
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Spawners;

namespace Content.Server._Sunrise.Anomaly;

public sealed partial class TemporalAnomalySystem
{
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

    private readonly SoundSpecifier _recallSound = new SoundPathSpecifier("/Audio/Effects/teleport_arrival.ogg",
        AudioParams.Default.WithVolume(-8f));

    private readonly HashSet<EntityUid> _recallCandidates = new();
    private readonly List<EntityUid> _recalledTargets = new();

    private void InitializeRecall()
    {
        UpdatesBefore.Add(typeof(SharedTimedDespawnSystem));
        SubscribeLocalEvent<TemporalAnomalyFieldComponent, MapInitEvent>(OnRecallMapInit);
        SubscribeLocalEvent<TemporalAnomalyFieldComponent, TimedDespawnEvent>(OnRecallDespawn);
    }

    private void OnRecallMapInit(Entity<TemporalAnomalyFieldComponent> ent, ref MapInitEvent args)
    {
        if (HasComp<TimedDespawnComponent>(ent))
            BeginRecall(ent, 0f);
    }

    private void OnRecallDespawn(Entity<TemporalAnomalyFieldComponent> ent, ref TimedDespawnEvent args) =>
        FinishRecall(ent.Comp);

    private void BeginRecall(EntityUid uid, float minimumRadius)
    {
        if (!TryComp<TemporalAnomalyFieldComponent>(uid, out var temporal) ||
            !_timeFieldQuery.TryComp(uid, out var field))
            return;

        // Повторная пульсация продлевает текущую волну, не перезаписывая первый снимок.
        temporal.RecallActive = true;
        temporal.RecallShrinking = false;
        temporal.RecallMinimumRadius = minimumRadius;
        CaptureRecallTargets((uid, temporal), (uid, field), Transform(uid));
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

            CaptureRecallTargets((uid, temporal), (uid, field), transform);
            var shrinking = temporal.RecallShrinking ||
                            (TryComp<TimedDespawnComponent>(uid, out var despawn) &&
                             despawn.Lifetime <= field.ShrinkDuration.TotalSeconds);
            if (!shrinking)
                continue;

            var center = _transform.GetMapCoordinates(uid, transform);
            var radius = _timeDilation.GetFieldRadius((uid, field));
            _recalledTargets.Clear();
            foreach (var (target, snapshot) in temporal.RecallSnapshots)
            {
                // На одном гриде достаточно локальных координат, даже если сам грид переместился или повернулся.
                // Сравниваем с первым местом попадания, даже если цель вышла из волны или попала в контейнер.
                if (radius > temporal.RecallMinimumRadius)
                {
                    if (snapshot.Coordinates.EntityId == transform.ParentUid)
                    {
                        if (Vector2.DistanceSquared(snapshot.Coordinates.Position, transform.LocalPosition) < radius * radius)
                            continue;
                    }
                    else
                    {
                        if (!snapshot.Coordinates.IsValid(EntityManager))
                        {
                            _recalledTargets.Add(target);
                            continue;
                        }

                        var point = _transform.ToMapCoordinates(snapshot.Coordinates);
                        if (point.MapId == center.MapId &&
                            Vector2.DistanceSquared(point.Position, center.Position) < radius * radius)
                            continue;
                    }
                }

                RestoreRecallTarget(target, snapshot);
                _recalledTargets.Add(target);
            }

            foreach (var target in _recalledTargets)
                temporal.RecallSnapshots.Remove(target);
        }
    }

    private void CaptureRecallTargets(Entity<TemporalAnomalyFieldComponent> ent,
        Entity<TimeDilationFieldComponent> field,
        TransformComponent transform)
    {
        var center = _transform.GetMapCoordinates(ent, transform);
        var radius = _timeDilation.GetFieldRadius(field);
        if (center.MapId == MapId.Nullspace || radius <= 0f)
            return;

        _recallCandidates.Clear();
        if (field.Comp.UseComponentLookup && radius >= 10f)
        {
            // Для станционного радиуса обход компонентов дешевле повторного обхода всех деревьев гридов.
            CollectRecallCandidates<PhysicsComponent>(ent.Comp, center.MapId);
            CollectRecallCandidates<DamageableComponent>(ent.Comp, center.MapId);
        }
        else
            _recallLookup.GetEntitiesInRange(center.MapId, center.Position, radius, _recallCandidates, LookupFlags.All);
        foreach (var target in _recallCandidates)
        {
            if (ent.Comp.RecallSeen.Contains(target) || target == field.Comp.ImmuneEntity ||
                (!_recallPhysicsQuery.HasComp(target) && !_recallDamageQuery.HasComp(target)) ||
                HasComp<MapComponent>(target) || HasComp<MapGridComponent>(target) || HasComp<GhostComponent>(target) ||
                TerminatingOrDeleted(target) || EntityManager.IsQueuedForDeletion(target) ||
                (MetaData(target).Flags & MetaDataFlags.InContainer) != 0)
                continue;

            var targetTransform = Transform(target);
            if (targetTransform.MapID != center.MapId ||
                Vector2.DistanceSquared(_transform.GetWorldPosition(targetTransform), center.Position) >
                radius * radius ||
                !_transform.TryGetMapOrGridCoordinates(target, out var coordinates, targetTransform))
                continue;

            ent.Comp.RecallSnapshots.Add(target, CaptureRecallState(target, coordinates.Value));
            ent.Comp.RecallSeen.Add(target);
        }
    }

    private void CollectRecallCandidates<T>(TemporalAnomalyFieldComponent field, MapId map) where T : Component
    {
        var query = AllEntityQuery<T, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var transform))
        {
            if (transform.MapID == map && !field.RecallSeen.Contains(uid))
                _recallCandidates.Add(uid);
        }
    }

    private void FinishRecall(TemporalAnomalyFieldComponent field)
    {
        if (!field.RecallActive)
            return;

        field.RecallActive = false;
        foreach (var (target, snapshot) in field.RecallSnapshots)
            RestoreRecallTarget(target, snapshot);
        field.RecallSnapshots.Clear();
        field.RecallSeen.Clear();
    }

    private TemporalAnomalySnapshot CaptureRecallState(EntityUid target, EntityCoordinates coordinates)
    {
        var snapshot = new TemporalAnomalySnapshot { Coordinates = coordinates, Anchored = Transform(target).Anchored };
        if (TryComp<MobStateComponent>(target, out var mobState))
            snapshot.MobState = mobState.CurrentState;
        if (_recallDamageQuery.TryComp(target, out var damage))
        {
            snapshot.Damageable = true;
            snapshot.Damage = _recallDamage.CaptureDamageSnapshot((target, damage));
        }
        if (TryComp<TemperatureComponent>(target, out var temperature))
            snapshot.Temperature = temperature.Temperature;
        if (TryComp<BloodstreamComponent>(target, out var blood))
        {
            snapshot.BloodLevel = _recallBlood.GetBloodLevel((target, blood));
            snapshot.Bleeding = blood.BleedAmount;
        }

        if (TryComp<SatiationComponent>(target, out var satiation))
        {
            snapshot.Hunger = _recallSatiation.GetValueOrNull((target, satiation), SatiationSystem.Hunger);
            snapshot.Thirst = _recallSatiation.GetValueOrNull((target, satiation), SatiationSystem.Thirst);
        }

        CaptureRecallStatuses(target, snapshot);
        return snapshot;
    }

    private void RestoreRecallTarget(EntityUid target, TemporalAnomalySnapshot snapshot)
    {
        if (TerminatingOrDeleted(target) || EntityManager.IsQueuedForDeletion(target) ||
            !snapshot.Coordinates.IsValid(EntityManager) || TerminatingOrDeleted(snapshot.Coordinates.EntityId))
            return;

        var departure = _transform.GetMapCoordinates(target);

        // Сначала освобождаем связи штатными API, чтобы контейнеры, руки и физические соединения получили события.
        _recallContainers.TryRemoveFromContainer(target, force: true);
        _recallBuckle.Unbuckle(target, null);
        if (TryComp<PullableComponent>(target, out var pullable))
            _recallPulling.TryStopPull(target, pullable);
        if (TryComp<PullerComponent>(target, out var puller) &&
            TryComp<PullableComponent>(puller.Pulling, out var pulled))
            _recallPulling.TryStopPull(puller.Pulling!.Value, pulled);

        var transform = Transform(target);
        if (!transform.Anchored || !snapshot.Anchored || transform.Coordinates != snapshot.Coordinates)
        {
            _transform.SetCoordinates(target, transform, snapshot.Coordinates);
            _transform.AttachToGridOrMap(target, transform);
            if (snapshot.Anchored)
                _transform.AnchorEntity((target, transform));
        }

        if (_recallPhysicsQuery.TryComp(target, out var physics))
        {
            _recallPhysics.SetLinearVelocity(target, Vector2.Zero, body: physics);
            _recallPhysics.SetAngularVelocity(target, 0f, body: physics);
        }

        if (snapshot.Damageable && _recallDamageQuery.TryComp(target, out var damage))
            _recallDamage.RestoreDamageSnapshot((target, damage), snapshot.Damage);
        if (snapshot.Temperature is { } savedTemperature &&
            TryComp<TemperatureComponent>(target, out var temperature) &&
            temperature.HeatCapacity > 0f)
            _recallTemperature.ChangeHeat((target, temperature),
                (savedTemperature - temperature.Temperature) * temperature.HeatCapacity,
                true);
        if (snapshot.BloodLevel is { } bloodLevel && TryComp<BloodstreamComponent>(target, out var blood))
        {
            _recallBlood.TryRegulateBloodLevel((target, blood),
                blood.BloodReferenceSolution.Volume * blood.MaxVolumeModifier,
                bloodLevel);
            if (blood.BloodSolution is { } bloodSolution)
                _recallSolutions.UpdateChemicals(bloodSolution);
            _recallBlood.TryModifyBleedAmount((target, blood), snapshot.Bleeding!.Value - blood.BleedAmount);
        }

        if (TryComp<SatiationComponent>(target, out var satiation))
        {
            if (snapshot.Hunger is { } hunger)
                _recallSatiation.SetValue((target, satiation), SatiationSystem.Hunger, hunger);
            if (snapshot.Thirst is { } thirst)
                _recallSatiation.SetValue((target, satiation), SatiationSystem.Thirst, thirst);
        }

        if (snapshot.MobState is { } savedMobState && TryComp<MobStateComponent>(target, out var mobState))
            _recallMobState.ChangeMobState(target, savedMobState, mobState);
        RestoreRecallStatuses(target, snapshot);

        var arrival = _transform.GetMapCoordinates(target, transform);
        var moved = departure.MapId != arrival.MapId ||
                    Vector2.DistanceSquared(departure.Position, arrival.Position) > 0.001f;
        if (moved)
            PlayRecallSound(departure);
        if (moved || snapshot.MobState != null)
        {
            PlayRecallSound(arrival);
            // Клиентская вспышка не создаёт декоративную сущность с замедляемым таймером удаления.
            _recallFlash.RaiseEffect(Color.FromHex("#8AD9FF"),
                [target],
                Filter.Pvs(target, entityManager: EntityManager));
        }
    }

    private void PlayRecallSound(MapCoordinates coordinates)
    {
        if (coordinates.MapId == MapId.Nullspace)
            return;

        var position = _transform.ToCoordinates(coordinates);
        _recallAudio.PlayPvs(_recallSound, position);
    }
}
