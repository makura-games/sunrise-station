using Content.Server.Anomaly;
using Content.Shared._Sunrise.TimeDilation;
using Content.Shared.Anomaly;
using Content.Shared.Anomaly.Components;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Spawners;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.Anomaly;

public sealed partial class TemporalAnomalySystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedTimeDilationSystem _timeDilation = default!;
    [Dependency] private EntityQuery<TemporalAnomalyComponent> _anomalyQuery = default!;
    [Dependency] private EntityQuery<AnomalyComponent> _baseAnomalyQuery = default!;
    [Dependency] private EntityQuery<AnomalySupercriticalComponent> _supercriticalQuery = default!;
    [Dependency] private EntityQuery<TimeDilationFieldComponent> _timeFieldQuery = default!;
    [Dependency] private EntityQuery<TemporalAnomalyFieldComponent> _temporalFieldQuery = default!;

    public override void Initialize()
    {
        UpdatesAfter.Add(typeof(AnomalySystem));
        SubscribeLocalEvent<TemporalAnomalyComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<TemporalAnomalyComponent, AnomalyPulseEvent>(OnPulse);
        SubscribeLocalEvent<TemporalAnomalyComponent, AnomalySupercriticalEvent>(OnSupercritical);
        SubscribeLocalEvent<TemporalAnomalyComponent, AnomalyShutdownEvent>(OnAnomalyShutdown);
        SubscribeLocalEvent<TemporalAnomalyComponent, ComponentShutdown>(OnTemporalShutdown);
        SubscribeLocalEvent<TemporalAnomalyComponent, AnomalySupercriticalStartedEvent>(OnSupercriticalStarted);
        SubscribeLocalEvent<AnomalySupercriticalComponent, ComponentShutdown>(OnSupercriticalShutdown);
        InitializeFieldPvs();
        InitializeRecall();
    }

    private void OnMapInit(Entity<TemporalAnomalyComponent> ent, ref MapInitEvent args)
    {
        var transform = Transform(ent);
        if (transform.MapID != MapId.Nullspace)
            EnsureField(ent, _transform.GetMoverCoordinates(ent, transform));
    }

    public override void Update(float frameTime)
    {
        var query = AllEntityQuery<TemporalAnomalyComponent, TransformComponent, MetaDataComponent>();
        while (query.MoveNext(out var uid, out var anomaly, out var transform, out var meta))
        {
            if (anomaly.Phase == TemporalAnomalyPhase.Ended || meta.EntityLifeStage != EntityLifeStage.MapInitialized)
                continue;

            if (transform.MapID == MapId.Nullspace)
            {
                if (TryGetField(anomaly, out var detachedField))
                    _timeDilation.MoveField(detachedField, EntityCoordinates.Invalid);
                continue;
            }

            var coordinates = _transform.GetMoverCoordinates(uid, transform);
            if (!TryGetField(anomaly, out var field))
            {
                if (anomaly.Phase == TemporalAnomalyPhase.Collapsing)
                    continue;

                anomaly.Phase = TemporalAnomalyPhase.Passive;
                anomaly.PhaseEnd = default;
                field = EnsureField((uid, anomaly), coordinates);
            }
            else if (Transform(field).Coordinates != coordinates)
            {
                _timeDilation.MoveField(field, coordinates);
            }

            if (!meta.EntityPaused)
                UpdatePhase((uid, anomaly), field);
        }

        UpdateRecall();
        UpdateFieldPvs();
    }

    private Entity<TimeDilationFieldComponent> EnsureField(Entity<TemporalAnomalyComponent> ent, EntityCoordinates coordinates)
    {
        if (TryGetField(ent.Comp, out var existing))
            return existing;

        var uid = SpawnAttachedTo(ent.Comp.PassiveField.Id, coordinates);
        var field = _timeFieldQuery.Comp(uid);
        field.ImmuneEntity = ent.Owner;
        SetSpeeds((uid, field), ent.Comp.PassiveMoveSpeed, ent.Comp.PassiveProjectileSpeed);
        _timeDilation.SetFieldRadius((uid, field), ent.Comp.PassiveRadius);
        ent.Comp.Field = uid;
        return (uid, field);
    }

    private bool TryGetField(TemporalAnomalyComponent anomaly, out Entity<TimeDilationFieldComponent> field)
    {
        if (anomaly.Field is { } uid && !TerminatingOrDeleted(uid) &&
            !EntityManager.IsQueuedForDeletion(uid) && _timeFieldQuery.TryComp(uid, out var component))
        {
            field = (uid, component);
            return true;
        }

        field = default;
        return false;
    }

    private void OnPulse(Entity<TemporalAnomalyComponent> ent, ref AnomalyPulseEvent args)
    {
        var anomaly = ent.Comp;
        if (anomaly.Phase is TemporalAnomalyPhase.Collapsing or TemporalAnomalyPhase.Ended ||
            _supercriticalQuery.HasComp(ent) || !TryGetField(anomaly, out var field))
            return;

        BeginRecall(field, anomaly.PassiveRadius);
        var power = Math.Clamp((0.7f * args.Severity + 0.3f * args.Stability) * args.PowerModifier, 0f, 1f);
        var seconds = Evaluate(anomaly.PulseSeconds, power);
        SetSpeeds(field, Evaluate(anomaly.PulseMoveSpeed, power), Evaluate(anomaly.PulseProjectileSpeed, power));
        _timeDilation.SetFieldRadius(field.AsNullable(), Evaluate(anomaly.PulseRadius, power), anomaly.PulseGrowDuration);
        anomaly.Phase = TemporalAnomalyPhase.Pulse;
        anomaly.PhaseEnd = _timing.CurTime + TimeSpan.FromSeconds(seconds);
    }

    private void UpdatePhase(Entity<TemporalAnomalyComponent> ent, Entity<TimeDilationFieldComponent> field)
    {
        var anomaly = ent.Comp;
        var remaining = anomaly.PhaseEnd - _timing.CurTime;
        switch (anomaly.Phase)
        {
            case TemporalAnomalyPhase.Pulse when remaining <= anomaly.PulseShrinkDuration:
                _timeDilation.SetFieldRadius(field.AsNullable(), anomaly.PassiveRadius, remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero);
                if (_temporalFieldQuery.TryComp(field, out var returning))
                    returning.RecallShrinking = true;
                anomaly.Phase = TemporalAnomalyPhase.Returning;
                break;
            case TemporalAnomalyPhase.Returning when remaining <= TimeSpan.Zero:
                if (_temporalFieldQuery.TryComp(field, out var completed))
                    FinishRecall(completed);
                SetSpeeds(field, anomaly.PassiveMoveSpeed, anomaly.PassiveProjectileSpeed);
                anomaly.Phase = TemporalAnomalyPhase.Passive;
                break;
            case TemporalAnomalyPhase.Collapsing when _supercriticalQuery.TryComp(ent, out var supercritical):
                // Сверхкритика может замедлиться от другого поля после начала схлопывания.
                var delay = supercritical.EndTime - anomaly.PhaseEnd;
                if (delay > TimeSpan.Zero)
                    _timeDilation.DelayFieldRadiusTransition(field, delay);
                anomaly.PhaseEnd = supercritical.EndTime;
                break;
        }
    }

    private void OnSupercriticalStarted(Entity<TemporalAnomalyComponent> ent, ref AnomalySupercriticalStartedEvent args)
    {
        var anomaly = _baseAnomalyQuery.Comp(ent);
        ent.Comp.CollapsePower = GetCollapsePower(anomaly.Stability, args.PowerModifier);
        ent.Comp.Phase = TemporalAnomalyPhase.Collapsing;
        ent.Comp.PhaseEnd = args.EndTime;
        if (TryGetField(ent.Comp, out var field))
        {
            if (_temporalFieldQuery.TryComp(field, out var collapsing))
            {
                collapsing.RecallShrinking = true;
                collapsing.RecallMinimumRadius = 0f;
            }
            _timeDilation.SetFieldRadius(field.AsNullable(), 0f, args.EndTime - _timing.CurTime);
        }
    }

    private void OnSupercriticalShutdown(Entity<AnomalySupercriticalComponent> ent, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(ent) || !_anomalyQuery.TryComp(ent, out var temporal) ||
            temporal.Phase != TemporalAnomalyPhase.Collapsing)
            return;

        temporal.Phase = TemporalAnomalyPhase.Passive;
        if (!TryGetField(temporal, out var field))
            return;

        if (_temporalFieldQuery.TryComp(field, out var cancelled))
            FinishRecall(cancelled);
        SetSpeeds(field, temporal.PassiveMoveSpeed, temporal.PassiveProjectileSpeed);
        _timeDilation.SetFieldRadius(field.AsNullable(), temporal.PassiveRadius, temporal.PulseGrowDuration);
    }

    private void OnSupercritical(Entity<TemporalAnomalyComponent> ent, ref AnomalySupercriticalEvent args)
    {
        var anomaly = ent.Comp;
        var transform = Transform(ent);
        if (anomaly.Phase == TemporalAnomalyPhase.Ended || transform.MapID == MapId.Nullspace)
            return;

        var power = anomaly.Phase == TemporalAnomalyPhase.Collapsing
            ? anomaly.CollapsePower
            : GetCollapsePower(_baseAnomalyQuery.Comp(ent).Stability, args.PowerModifier);
        var lifetime = Evaluate(anomaly.AftermathSeconds, power);
        var overrides = new ComponentRegistry
        {
            ["TimedDespawn"] = new(new TimedDespawnComponent { Lifetime = lifetime }),
        };
        var uid = SpawnAttachedTo(anomaly.AftermathField.Id, _transform.GetMoverCoordinates(ent, transform), overrides);
        var field = _timeFieldQuery.Comp(uid);
        field.ShrinkDuration = anomaly.AftermathShrinkDuration;
        SetSpeeds((uid, field), Evaluate(anomaly.AftermathMoveSpeed, power), Evaluate(anomaly.AftermathProjectileSpeed, power));
        _timeDilation.SetFieldRadius((uid, field), Evaluate(anomaly.AftermathRadius, power));
        StopPassiveField(anomaly);
    }

    private void OnAnomalyShutdown(Entity<TemporalAnomalyComponent> ent, ref AnomalyShutdownEvent args) => StopPassiveField(ent.Comp);

    private void OnTemporalShutdown(Entity<TemporalAnomalyComponent> ent, ref ComponentShutdown args) => StopPassiveField(ent.Comp);

    private void StopPassiveField(TemporalAnomalyComponent anomaly)
    {
        anomaly.Phase = TemporalAnomalyPhase.Ended;
        anomaly.PhaseEnd = default;
        if (anomaly.Field is { } field)
        {
            if (_temporalFieldQuery.TryComp(field, out var temporal))
                FinishRecall(temporal);
            QueueDel(field);
        }
        anomaly.Field = null;
    }

    private void SetSpeeds(Entity<TimeDilationFieldComponent> field, float movement, float projectile)
    {
        field.Comp.MovementSpeedMultiplier = movement;
        field.Comp.AttackRateMultiplier = movement;
        field.Comp.ProcessSpeedMultiplier = movement;
        field.Comp.ProjectileSpeedMultiplier = projectile;
        field.Comp.AudioSpeedMultiplier = movement;
        Dirty(field, field.Comp);
    }

    private static float Evaluate(System.Numerics.Vector2 range, float power) => MathHelper.Lerp(range.X, range.Y, power);

    private static float GetCollapsePower(float stability, float powerModifier) =>
        Math.Clamp(0.65f * stability + 0.35f * Math.Clamp((powerModifier - 0.5f) / 1.5f, 0f, 1f), 0f, 1f);
}
