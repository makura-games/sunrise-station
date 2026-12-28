using System.Numerics;
using Content.Shared.Physics;
using Content.Shared.Projectiles;
using Content.Shared.Whitelist;
using Content.Shared.Trigger;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Random;

namespace Content.Server._Sunrise.Weapons.PointDefense;

/// <summary>Проверяет сближение снарядов с целями ПВО между тиками.</summary>
public sealed partial class SunriseProximityInterceptSystem : EntitySystem
{
    [Dependency] private SunrisePointDefenseSystem _defense = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    private readonly Dictionary<MapId, float> _targetMovement = new();
    private readonly HashSet<Entity<SunrisePDTargetComponent>> _nearbyTargets = new();
    private readonly HashSet<Entity<SunrisePDTargetComponent>> _areaTargets = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SunriseProximityInterceptComponent, ComponentStartup>(OnInterceptorStartup);
        SubscribeLocalEvent<SunrisePDTargetComponent, ComponentStartup>(OnTargetStartup);
        SubscribeLocalEvent<SunriseProximityInterceptComponent, TriggerEvent>(OnTrigger);
    }

    private void OnTrigger(Entity<SunriseProximityInterceptComponent> ent, ref TriggerEvent args)
    {
        TryInterceptArea(ent, args.Key);
    }

    private void OnInterceptorStartup(Entity<SunriseProximityInterceptComponent> ent, ref ComponentStartup args)
    {
        var position = _transform.GetMapCoordinates(ent);
        ent.Comp.PreviousMap = position.MapId;
        ent.Comp.PreviousPosition = position.Position;
    }

    private void OnTargetStartup(Entity<SunrisePDTargetComponent> ent, ref ComponentStartup args)
    {
        var position = _transform.GetMapCoordinates(ent);
        ent.Comp.PreviousMap = position.MapId;
        ent.Comp.PreviousPosition = position.Position;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        _targetMovement.Clear();
        var movementQuery = EntityQueryEnumerator<SunrisePDTargetComponent, TransformComponent>();
        while (movementQuery.MoveNext(out var target, out var targetComp, out _))
        {
            var position = _transform.GetMapCoordinates(target);
            if (targetComp.PreviousMap != position.MapId || targetComp.PreviousPosition is not { } previous)
                continue;
            var movement = Vector2.Distance(previous, position.Position);
            if (!_targetMovement.TryGetValue(position.MapId, out var maximum) || movement > maximum)
                _targetMovement[position.MapId] = movement;
        }

        var interceptors = EntityQueryEnumerator<SunriseProximityInterceptComponent, TransformComponent, ProjectileComponent>();
        while (interceptors.MoveNext(out var uid, out var interceptor, out var transform, out var projectile))
        {
            if (EntityManager.IsQueuedForDeletion(uid) || interceptor.Radius <= 0)
                continue;

            var coordinates = _transform.GetMapCoordinates(uid);
            if (coordinates.MapId == MapId.Nullspace)
                continue;
            var start = interceptor.PreviousMap == coordinates.MapId
                ? interceptor.PreviousPosition ?? coordinates.Position
                : coordinates.Position;
            interceptor.PreviousPosition = coordinates.Position;
            interceptor.PreviousMap = coordinates.MapId;
            if (!_targetMovement.TryGetValue(coordinates.MapId, out var targetMovement))
                continue;

            _nearbyTargets.Clear();
            var searchCenter = (start + coordinates.Position) / 2;
            var searchRadius = interceptor.Radius + Vector2.Distance(start, coordinates.Position) / 2
                               + targetMovement;
            _lookup.GetEntitiesInRange(coordinates.MapId, searchCenter, searchRadius, _nearbyTargets, LookupFlags.Uncontained | LookupFlags.Approximate);
            foreach (var (target, targetComp) in _nearbyTargets)
            {
                if (target == uid || interceptor.Attempted?.Contains(target) == true || EntityManager.IsQueuedForDeletion(target)
                    || Transform(target).MapID != coordinates.MapId || IsFriendly(projectile, target))
                    continue;

                var targetEnd = _transform.GetMapCoordinates(target).Position;
                var targetStart = targetComp.PreviousMap == coordinates.MapId
                    ? targetComp.PreviousPosition ?? targetEnd
                    : targetEnd;

                var distance = ClosestDistance(start - targetStart, coordinates.Position - targetEnd, out var fraction);
                if (distance > interceptor.Radius)
                    continue;

                var nearInterceptor = Vector2.Lerp(start, coordinates.Position, fraction);
                var nearTarget = Vector2.Lerp(targetStart, targetEnd, fraction);
                if (IsBlocked(coordinates.MapId, uid, target, nearInterceptor, nearTarget))
                    continue;

                if (interceptor.InterceptArea)
                {
                    _transform.SetWorldPosition(uid, nearInterceptor);
                    DoAreaIntercept(uid, interceptor, projectile, coordinates.MapId, nearInterceptor, fraction, _nearbyTargets);
                    _defense.DetonateInterceptor(uid);
                    break;
                }

                (interceptor.Attempted ??= new()).Add(target);
                var chance = Math.Clamp(interceptor.CenterChance + (interceptor.EdgeChance - interceptor.CenterChance)
                    * distance / interceptor.Radius, 0f, 1f);
                var hits = _random.Prob(chance);
                if (interceptor.DetonateOnProximity)
                {
                    _transform.SetWorldPosition(uid, nearInterceptor);
                    _defense.DetonateInterceptor(uid);
                }
                if (hits)
                {
                    _transform.SetWorldPosition(target, nearTarget);
                    _defense.TryIntercept(target, uid);
                }
                if (interceptor.DetonateOnProximity || hits)
                {
                    if (!EntityManager.IsQueuedForDeletion(uid))
                        QueueDel(uid);
                    break;
                }
            }
        }

        var updateTargets = EntityQueryEnumerator<SunrisePDTargetComponent, TransformComponent>();
        while (updateTargets.MoveNext(out var target, out var targetComp, out _))
        {
            var position = _transform.GetMapCoordinates(target);
            targetComp.PreviousPosition = position.Position;
            targetComp.PreviousMap = position.MapId;
        }
    }

    private bool TryInterceptArea(Entity<SunriseProximityInterceptComponent> ent, string? key)
    {
        if (!CanInterceptArea(ent, key) || !TryComp<ProjectileComponent>(ent, out var projectile))
            return false;

        var coordinates = _transform.GetMapCoordinates(ent);
        _areaTargets.Clear();
        _lookup.GetEntitiesInRange(coordinates.MapId, coordinates.Position, ent.Comp.Radius, _areaTargets,
            LookupFlags.Uncontained | LookupFlags.Approximate);
        DoAreaIntercept(ent, ent.Comp, projectile, coordinates.MapId, coordinates.Position, 1f, _areaTargets);
        return true;
    }

    private bool CanInterceptArea(Entity<SunriseProximityInterceptComponent> ent, string? key)
    {
        return ent.Comp.InterceptArea && !ent.Comp.AreaIntercepted && ent.Comp.Radius > 0
            && key is null or "trigger";
    }

    /// <summary>Даёт каждой подходящей цели в радиусе одну независимую попытку перехвата.</summary>
    private void DoAreaIntercept(EntityUid uid, SunriseProximityInterceptComponent interceptor,
        ProjectileComponent projectile, MapId map, Vector2 center, float fraction,
        HashSet<Entity<SunrisePDTargetComponent>> targets)
    {
        interceptor.AreaIntercepted = true;
        foreach (var (target, targetComp) in targets)
        {
            if (target == uid || EntityManager.IsQueuedForDeletion(target)
                || Transform(target).MapID != map || IsFriendly(projectile, target))
                continue;

            var end = _transform.GetMapCoordinates(target).Position;
            var start = targetComp.PreviousMap == map ? targetComp.PreviousPosition ?? end : end;
            var position = Vector2.Lerp(start, end, fraction);
            var distance = Vector2.Distance(center, position);
            if (distance > interceptor.Radius || IsBlocked(map, uid, target, center, position))
                continue;

            var chance = Math.Clamp(interceptor.CenterChance + (interceptor.EdgeChance - interceptor.CenterChance)
                * distance / interceptor.Radius, 0f, 1f);
            if (_whitelist.IsWhitelistPass(interceptor.PriorityTargets, target))
                chance = Math.Clamp(interceptor.PriorityChance, 0f, 1f);
            if (!_random.Prob(chance))
                continue;

            _transform.SetWorldPosition(target, position);
            _defense.TryIntercept(target, uid);
        }
    }

    private bool IsFriendly(ProjectileComponent interceptor, EntityUid target)
    {
        if (interceptor.Shooter is not { } shooter || !Exists(shooter)
            || Transform(shooter).GridUid is not { } grid
            || !TryComp<ProjectileComponent>(target, out var targetProjectile)
            || targetProjectile.Shooter is not { } targetShooter || !Exists(targetShooter))
            return false;
        return Transform(targetShooter).GridUid == grid;
    }

    private bool IsBlocked(MapId map, EntityUid interceptor, EntityUid target, Vector2 start, Vector2 end)
    {
        var direction = end - start;
        var length = direction.Length();
        if (length <= 0.001f)
            return false;
        var ray = new CollisionRay(start, direction / length, (int) (CollisionGroup.Opaque | CollisionGroup.Impassable));
        bool Ignore(EntityUid entity, EntityUid source) => entity == source || entity == target;
        foreach (var _ in _physics.IntersectRayWithPredicate(map, ray, interceptor, Ignore, length, returnOnFirstHit: true))
            return true;
        return false;
    }

    private static float ClosestDistance(Vector2 start, Vector2 end, out float fraction)
    {
        var delta = end - start;
        var length = delta.LengthSquared();
        fraction = length > 0 ? Math.Clamp(-Vector2.Dot(start, delta) / length, 0f, 1f) : 0f;
        return (start + delta * fraction).Length();
    }
}
