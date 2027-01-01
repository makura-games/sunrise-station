using System.Numerics;
using Content.Shared.Weapons.Hitscan.Components;
using Content.Shared.Weapons.Hitscan.Events;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Spawners;

namespace Content.Shared._Sunrise.TimeDilation;

public sealed partial class SharedTimeDilationSystem
{
    private static readonly EntProtoId HitscanPulse = "SunriseTimeDilatedHitscanPulse";

    private const float DefaultHitscanTravelSpeed = 25f;
    private const float BoundaryTolerance = 0.0001f;

    [Dependency] private EntityQuery<HitscanBasicRaycastComponent> _hitscanRaycastQuery = default!;
    [Dependency] private EntityQuery<HitscanBasicVisualsComponent> _hitscanVisualsQuery = default!;

    private readonly List<TimeDilationField> _hitscanFields = new();
    private readonly List<(EntityUid Uid, TimeDilatedHitscanComponent Pulse, TransformComponent Transform)> _hitscanPulses = new();

    private void InitializeHitscans()
    {
        if (!_net.IsServer)
            return;

        SubscribeLocalEvent<BeforeHitscanRaycastEvent>(OnBeforeHitscanRaycast);
        SubscribeLocalEvent<TimeDilatedHitscanComponent, ComponentShutdown>(OnHitscanPulseShutdown);
    }

    private void OnBeforeHitscanRaycast(ref BeforeHitscanRaycastEvent args)
    {
        if (args.Cancel || args.TruncateDistance != null || args.MaxDistance <= 0f ||
            args.ShotDirection.LengthSquared() <= BoundaryTolerance)
            return;

        var origin = _fieldTransform.ToMapCoordinates(args.FromCoordinates);
        if (origin.MapId == MapId.Nullspace)
            return;

        var direction = Vector2.Normalize(args.ShotDirection);
        var closest = MathF.Min(args.HitDistance, args.MaxDistance);
        var found = false;
        var timeScale = 1f;
        CollectHitscanFields(origin.MapId, args.Hitscan);
        foreach (var field in _hitscanFields)
        {
            if (!TryIntersectField(field, origin.Position, direction, out var entry, out _))
                continue;

            entry = MathF.Max(0f, entry);
            if (entry >= closest)
                continue;

            closest = entry;
            timeScale = field.ProjectileSpeed;
            found = true;
        }

        if (!found)
            return;

        var position = new MapCoordinates(origin.Position + direction * closest, origin.MapId);
        var uid = Spawn(HitscanPulse, position);
        var pulse = Comp<TimeDilatedHitscanComponent>(uid);
        var payload = args.Hitscan;
        if (!TryComp<TimeDilatedHitscanPayloadComponent>(payload, out var owner))
        {
            owner = AddComp<TimeDilatedHitscanPayloadComponent>(payload);
            RemComp<TimedDespawnComponent>(payload);
            _fieldTransform.DetachEntity(payload, Transform(payload));
        }

        // При отражении или входе в следующее поле выстрел переходит к новому импульсу.
        owner.Pulse = uid;
        pulse.Payload = payload;
        pulse.Gun = args.Gun;
        pulse.Shooter = args.Shooter;
        pulse.Target = args.Target;
        pulse.Direction = direction;
        pulse.RemainingDistance = args.MaxDistance - closest;
        pulse.TravelSpeed = DefaultHitscanTravelSpeed;
        pulse.TimeScale = timeScale;

        if (_hitscanVisualsQuery.TryComp(payload, out var visuals))
        {
            pulse.Sprite = visuals.Bullet?.Sprite ?? visuals.TravelFlash;
            pulse.Color = visuals.Bullet?.SpriteColor ?? Color.White;
            pulse.Scale = visuals.Bullet?.SpriteScale ?? Vector2.One;
            if (visuals.Bullet != null && float.IsFinite(visuals.Speed) && visuals.Speed > 0f)
                pulse.TravelSpeed = visuals.Speed;
        }

        Dirty(uid, pulse);

        _fieldTransform.SetWorldRotation(uid, direction.ToAngle());
        if (closest <= BoundaryTolerance)
            args.Cancel = true;
        else
            args.TruncateDistance = closest;
    }

    private void UpdateHitscans(float frameTime)
    {
        // Отражение и продолжение луча могут создать новый импульс во время обработки.
        _hitscanPulses.Clear();
        var query = EntityQueryEnumerator<TimeDilatedHitscanComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var pulse, out var transform))
            _hitscanPulses.Add((uid, pulse, transform));

        foreach (var (uid, pulse, transform) in _hitscanPulses)
        {
            if (pulse.LifeStage >= ComponentLifeStage.Stopping || TerminatingOrDeleted(uid) || EntityManager.IsQueuedForDeletion(uid))
                continue;

            if (!_hitscanRaycastQuery.HasComp(pulse.Payload) || transform.MapID == MapId.Nullspace)
            {
                QueueDel(uid);
                continue;
            }

            var origin = _fieldTransform.GetMapCoordinates(uid, transform);
            var (speed, boundary) = GetFieldStep(origin, pulse.Direction, pulse.Payload);
            var trace = new HitscanTraceEvent
            {
                FromCoordinates = transform.Coordinates,
                ShotDirection = pulse.Direction,
                Gun = GetLiveEntity(pulse.Gun) ?? uid,
                Shooter = GetLiveEntity(pulse.Shooter),
                Target = GetLiveEntity(pulse.Target),
            };

            if (speed == 1f)
            {
                ContinueHitscan(uid, pulse, ref trace);
                continue;
            }

            if (pulse.TimeScale != speed)
            {
                pulse.TimeScale = speed;
                Dirty(uid, pulse);
            }

            var distance = MathF.Min(boundary, MathF.Min(pulse.RemainingDistance, pulse.TravelSpeed * speed * frameTime));
            if (distance <= 0f)
                continue;

            trace.DistanceLimit = pulse.RemainingDistance;
            trace.SegmentDistance = distance;
            RaiseLocalEvent(pulse.Payload, ref trace);
            pulse.RemainingDistance -= distance;
            if (trace.SegmentHit || pulse.RemainingDistance <= 0f || TerminatingOrDeleted(uid))
            {
                QueueDel(uid);
                continue;
            }

            var end = new MapCoordinates(origin.Position + pulse.Direction * distance, origin.MapId);
            _fieldTransform.SetCoordinates(uid, _fieldTransform.ToCoordinates(transform.ParentUid, end));
            if (distance == boundary && GetFieldStep(end, pulse.Direction, pulse.Payload).Speed == 1f)
            {
                trace.FromCoordinates = transform.Coordinates;
                trace.SegmentDistance = null;
                ContinueHitscan(uid, pulse, ref trace);
            }
        }
    }

    private void ContinueHitscan(EntityUid uid, TimeDilatedHitscanComponent pulse, ref HitscanTraceEvent trace)
    {
        trace.DistanceLimit = pulse.RemainingDistance;
        RaiseLocalEvent(pulse.Payload, ref trace);
        QueueDel(uid);
    }

    private EntityUid? GetLiveEntity(EntityUid? uid) =>
        uid is { } entity && !TerminatingOrDeleted(entity) ? entity : null;

    private void OnHitscanPulseShutdown(Entity<TimeDilatedHitscanComponent> ent, ref ComponentShutdown args)
    {
        if (TryComp<TimeDilatedHitscanPayloadComponent>(ent.Comp.Payload, out var owner) &&
            owner.Pulse == ent.Owner)
            QueueDel(ent.Comp.Payload);
    }

    private void CollectHitscanFields(MapId map, EntityUid hitscan)
    {
        _hitscanFields.Clear();
        var query = EntityQueryEnumerator<TimeDilationFieldComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var field, out var transform))
        {
            if (transform.MapID != map || field.ProjectilesAndThrownOnly || field.ProjectileSpeedMultiplier == 1f)
                continue;

            var radius = GetFieldRadius((uid, field), _timing.CurTime);
            if (!IsFieldActive(uid, field, transform, radius) || IsFieldImmune(hitscan, field.ProjectileImmunity))
                continue;

            _hitscanFields.Add(new TimeDilationField(_fieldTransform.GetWorldPosition(transform), radius,
                field.ProjectileSpeedMultiplier));
        }
    }

    private (float Speed, float Boundary) GetFieldStep(MapCoordinates origin, Vector2 direction, EntityUid hitscan)
    {
        CollectHitscanFields(origin.MapId, hitscan);
        var speed = 1f;
        var boundary = float.PositiveInfinity;
        foreach (var field in _hitscanFields)
        {
            if (!TryIntersectField(field, origin.Position, direction, out var entry, out var exit))
                continue;

            if (entry > BoundaryTolerance)
            {
                boundary = MathF.Min(boundary, entry);
                continue;
            }

            speed = MathF.Min(speed, field.ProjectileSpeed);
            boundary = MathF.Min(boundary, exit);
        }

        return (speed, boundary);
    }

    private static bool TryIntersectField(TimeDilationField field, Vector2 origin, Vector2 direction,
        out float entry, out float exit)
    {
        entry = exit = 0f;
        if (!TimeDilationModifiers.IsValid(field.ProjectileSpeed))
            return false;

        var offset = origin - field.Center;
        var projection = Vector2.Dot(offset, direction);
        var discriminant = projection * projection - (offset.LengthSquared() - field.Radius * field.Radius);
        if (discriminant <= 0f)
            return false;

        var halfChord = MathF.Sqrt(discriminant);
        entry = -projection - halfChord;
        exit = -projection + halfChord;
        // На выходной границе продолженный луч может встретить следующее поле.
        return exit > BoundaryTolerance;
    }
}
