using System.Numerics;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.ActionBlocker;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Events;
using Content.Shared.Movement.Systems;
using Content.Shared.NPC.Prototypes;
using Content.Shared.NPC.Systems;
using Content.Shared.Projectiles;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Hitscan.Events;
using Content.Shared.Weapons.Hitscan.Components;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Events;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Spawners;
using Robust.Shared.Timing;

namespace Content.Shared._Sunrise.ClockworkCult.Systems;

/// <summary>
/// Manages temporal stasis domes spawned by crushed shards: freezes non-cultist movement,
/// physical projectiles, thrown items, and hitscan rays for the lifetime of the dome.
/// </summary>
public sealed partial class ClockworkTimeStopDomeSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private MovementSpeedModifierSystem _movementSpeed = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private NpcFactionSystem _faction = default!;

    [Dependency] private EntityQuery<ClockworkCultistComponent> _cultistQuery = default!;
    [Dependency] private EntityQuery<CogscarabComponent> _scarabQuery = default!;
    [Dependency] private EntityQuery<ClockworkTimeSlowedComponent> _slowedQuery = default!;
    [Dependency] private EntityQuery<ClockworkTimeStopDomeComponent> _domeQuery = default!;
    [Dependency] private EntityQuery<ClockworkTimeFrozenProjectileComponent> _frozenQuery = default!;
    [Dependency] private EntityQuery<PhysicsComponent> _physicsQuery = default!;
    [Dependency] private EntityQuery<ProjectileComponent> _projectileQuery = default!;
    [Dependency] private EntityQuery<ThrownItemComponent> _thrownQuery = default!;
    [Dependency] private EntityQuery<TimedDespawnComponent> _despawnQuery = default!;
    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;
    [Dependency] private EntityQuery<MetaDataComponent> _metaQuery = default!;

    private static readonly ProtoId<NpcFactionPrototype> ClockworkFaction = "ClockworkCult";
    private static readonly EntProtoId FrozenHitscanVisualPrototype = "EffectSparks";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ClockworkTimeSlowedComponent, ComponentStartup>(OnSlowedStartup);
        SubscribeLocalEvent<ClockworkTimeSlowedComponent, ComponentShutdown>(OnSlowedShutdown);
        SubscribeLocalEvent<ClockworkTimeSlowedComponent, RefreshMovementSpeedModifiersEvent>(OnRefreshMovementSpeed);
        SubscribeLocalEvent<ClockworkTimeSlowedComponent, UpdateCanMoveEvent>(OnSlowedUpdateCanMove);
        SubscribeLocalEvent<MeleeWeaponComponent, GetMeleeAttackRateEvent>(OnGetMeleeAttackRate);

        SubscribeLocalEvent<ClockworkTimeStopDomeComponent, ComponentShutdown>(OnDomeShutdown);

        SubscribeLocalEvent<ClockworkTimeFrozenProjectileComponent, ComponentShutdown>(OnFrozenProjectileShutdown);

        SubscribeLocalEvent<BeforeHitscanRaycastEvent>(OnBeforeHitscanRaycast);
    }

    private void OnSlowedStartup(Entity<ClockworkTimeSlowedComponent> ent, ref ComponentStartup args)
    {
        _movementSpeed.RefreshMovementSpeedModifiers(ent.Owner);
        _blocker.UpdateCanMove(ent.Owner);

        if (_net.IsServer && ent.Comp.SpeedModifier <= 0f && _physicsQuery.TryGetComponent(ent.Owner, out var physics))
            _physics.SetLinearVelocity(ent.Owner, Vector2.Zero, body: physics);
    }

    private void OnSlowedShutdown(Entity<ClockworkTimeSlowedComponent> ent, ref ComponentShutdown args)
    {
        _movementSpeed.RefreshMovementSpeedModifiers(ent.Owner);
        _blocker.UpdateCanMove(ent.Owner);
    }

    private void OnRefreshMovementSpeed(EntityUid uid, ClockworkTimeSlowedComponent comp, RefreshMovementSpeedModifiersEvent args)
    {
        if (comp.LifeStage >= ComponentLifeStage.Stopping || _timing.CurTime >= comp.ExpiresAt)
            return;

        args.ModifySpeed(comp.SpeedModifier, comp.SpeedModifier);
    }

    private void OnSlowedUpdateCanMove(EntityUid uid, ClockworkTimeSlowedComponent comp, UpdateCanMoveEvent args)
    {
        if (comp.LifeStage < ComponentLifeStage.Stopping && _timing.CurTime < comp.ExpiresAt && comp.SpeedModifier <= 0f)
            args.Cancel();
    }

    private void OnGetMeleeAttackRate(Entity<MeleeWeaponComponent> ent, ref GetMeleeAttackRateEvent args)
    {
        if (!_slowedQuery.TryGetComponent(args.User, out var slowed))
            return;

        if (slowed.LifeStage >= ComponentLifeStage.Stopping || _timing.CurTime >= slowed.ExpiresAt)
            return;

        args.Multipliers *= slowed.AttackRateModifier;
    }

    private void OnFrozenProjectileShutdown(Entity<ClockworkTimeFrozenProjectileComponent> ent, ref ComponentShutdown args)
    {
        if (!_net.IsServer || TerminatingOrDeleted(ent.Owner))
            return;

        if (!_physicsQuery.TryGetComponent(ent.Owner, out var physics))
            return;

        if (ent.Comp.SpeedMultiplier > 0f)
        {
            _physics.SetLinearVelocity(ent.Owner, physics.LinearVelocity / ent.Comp.SpeedMultiplier, body: physics);
            _physics.SetAngularVelocity(ent.Owner, physics.AngularVelocity / ent.Comp.SpeedMultiplier, body: physics);
        }
        else
        {
            _physics.SetBodyType(ent.Owner, ent.Comp.OriginalBodyType, body: physics);
            _physics.SetLinearVelocity(ent.Owner, ent.Comp.SavedLinearVelocity, body: physics);
            _physics.SetAngularVelocity(ent.Owner, ent.Comp.SavedAngularVelocity, body: physics);
        }

        _physics.WakeBody(ent.Owner, body: physics);
    }

    private void OnBeforeHitscanRaycast(ref BeforeHitscanRaycastEvent args)
    {
        if (!_net.IsServer)
            return;

        if (args.MaxDistance <= 0f || args.ShotDirection.LengthSquared() < 1e-6f)
            return;

        var dir = Vector2.Normalize(args.ShotDirection);
        var originMap = _transform.ToMapCoordinates(args.FromCoordinates);

        EntityUid? bestDomeUid = null;
        ClockworkTimeStopDomeComponent? bestDome = null;
        TransformComponent? bestDomeXform = null;
        var bestT = float.MaxValue;

        var domeQuery = EntityQueryEnumerator<ClockworkTimeStopDomeComponent, TransformComponent>();
        while (domeQuery.MoveNext(out var domeUid, out var dome, out var xform))
        {
            if (dome.LifeStage >= ComponentLifeStage.Stopping || TerminatingOrDeleted(domeUid) || EntityManager.IsQueuedForDeletion(domeUid))
                continue;

            var domeMap = _transform.GetMapCoordinates(domeUid, xform);
            if (domeMap.MapId != originMap.MapId)
                continue;

            if (!TryGetRaySphereEntryDistance(originMap.Position, dir, domeMap.Position, dome.Radius, args.HitDistance, out var tEntry))
                continue;

            if (tEntry < bestT)
            {
                bestT = tEntry;
                bestDomeUid = domeUid;
                bestDome = dome;
                bestDomeXform = xform;
            }
        }

        if (bestDomeUid == null || bestDome == null || bestDomeXform == null)
            return;

        var hitscanProtoId = _metaQuery.TryGetComponent(args.Hitscan, out var meta)
            ? meta.EntityPrototype?.ID
            : null;

        var entryPos = originMap.Position + dir * bestT;
        var anchorUid = bestDomeXform.ParentUid.IsValid() ? bestDomeXform.ParentUid : args.FromCoordinates.EntityId;
        var entryCoords = _transform.ToCoordinates(anchorUid, new MapCoordinates(entryPos, originMap.MapId));

        if (!string.IsNullOrEmpty(hitscanProtoId))
        {
            bestDome.FrozenHitscans.Add(new FrozenHitscanShot(
                hitscanProtoId,
                entryCoords,
                dir,
                args.Gun,
                args.Shooter,
                args.Target,
                MathF.Max(0f, args.MaxDistance - bestT)));

            var visual = Spawn(FrozenHitscanVisualPrototype, entryCoords);
            bestDome.FrozenVisuals.Add(visual);
        }

        if (bestT <= 0.05f)
            args.Cancel = true;
        else
            args.TruncateDistance = bestT;
    }

    private void OnDomeShutdown(Entity<ClockworkTimeStopDomeComponent> ent, ref ComponentShutdown args)
    {
        if (!_net.IsServer)
            return;

        foreach (var visual in ent.Comp.FrozenVisuals)
        {
            if (Exists(visual) && !TerminatingOrDeleted(visual))
                QueueDel(visual);
        }

        ent.Comp.FrozenVisuals.Clear();

        var frozenQuery = EntityQueryEnumerator<ClockworkTimeFrozenProjectileComponent>();
        while (frozenQuery.MoveNext(out var projUid, out var frozen))
        {
            if (frozen.DomeUid == ent.Owner)
                RemComp<ClockworkTimeFrozenProjectileComponent>(projUid);
        }

        if (ent.Comp.FrozenHitscans.Count == 0)
            return;

        var shots = new List<FrozenHitscanShot>(ent.Comp.FrozenHitscans);
        ent.Comp.FrozenHitscans.Clear();

        foreach (var shot in shots)
        {
            ReleaseHitscanShot(shot);
        }
    }

    private void ReleaseHitscanShot(FrozenHitscanShot shot)
    {
        if (shot.RemainingDistance <= 0f)
            return;

        if (!Exists(shot.FromCoordinates.EntityId) || TerminatingOrDeleted(shot.FromCoordinates.EntityId))
            return;

        var hitscanEnt = Spawn(shot.HitscanProtoId, MapCoordinates.Nullspace);
        if (TryComp<HitscanBasicRaycastComponent>(hitscanEnt, out var raycast))
            raycast.MaxDistance = shot.RemainingDistance;
        var gun = Exists(shot.Gun) && !TerminatingOrDeleted(shot.Gun)
            ? shot.Gun
            : shot.FromCoordinates.EntityId;
        var shooter = shot.Shooter is { } s && Exists(s) && !TerminatingOrDeleted(s) ? s : (EntityUid?) null;
        var target = shot.Target is { } t && Exists(t) && !TerminatingOrDeleted(t) ? t : (EntityUid?) null;

        var traceEv = new HitscanTraceEvent
        {
            FromCoordinates = shot.FromCoordinates,
            ShotDirection = shot.ShotDirection,
            Gun = gun,
            Shooter = shooter,
            Target = target,
        };

        RaiseLocalEvent(hitscanEnt, ref traceEv);
        Del(hitscanEnt);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var curTime = _timing.CurTime;

        var slowedQuery = EntityQueryEnumerator<ClockworkTimeSlowedComponent>();
        while (slowedQuery.MoveNext(out var uid, out var slowed))
        {
            if (curTime < slowed.ExpiresAt)
            {
                if (!_net.IsServer && slowed.ClientExpired)
                {
                    slowed.ClientExpired = false;
                    _movementSpeed.RefreshMovementSpeedModifiers(uid);
                    _blocker.UpdateCanMove(uid);
                }
                continue;
            }

            if (_net.IsServer)
            {
                RemCompDeferred<ClockworkTimeSlowedComponent>(uid);
            }
            else if (!slowed.ClientExpired)
            {
                slowed.ClientExpired = true;
                _movementSpeed.RefreshMovementSpeedModifiers(uid);
                _blocker.UpdateCanMove(uid);
            }
        }

        if (!_net.IsServer)
            return;

        var frozenQuery = EntityQueryEnumerator<ClockworkTimeFrozenProjectileComponent>();
        while (frozenQuery.MoveNext(out var projUid, out var frozen))
        {
            if (!Exists(frozen.DomeUid)
                || TerminatingOrDeleted(frozen.DomeUid)
                || !_domeQuery.TryGetComponent(frozen.DomeUid, out var activeDome)
                || activeDome.LifeStage >= ComponentLifeStage.Stopping
                || !_xformQuery.TryGetComponent(frozen.DomeUid, out var domeXform)
                || !_xformQuery.TryGetComponent(projUid, out var projXform))
            {
                RemCompDeferred<ClockworkTimeFrozenProjectileComponent>(projUid);
                continue;
            }

            if (Paused(projUid))
                continue;

            var domeMap = _transform.GetMapCoordinates(frozen.DomeUid, domeXform);
            var projMap = _transform.GetMapCoordinates(projUid, projXform);
            if (domeMap.MapId != projMap.MapId
                || (projMap.Position - domeMap.Position).LengthSquared() > activeDome.Radius * activeDome.Radius)
            {
                RemCompDeferred<ClockworkTimeFrozenProjectileComponent>(projUid);
                continue;
            }

            if (frozen.SpeedMultiplier > 0f && _physicsQuery.TryGetComponent(projUid, out var phys) && !phys.Awake)
                _physics.WakeBody(projUid, body: phys);

            var timeScaleCompensate = Math.Clamp(1f - frozen.SpeedMultiplier, 0f, 1f);
            var compensatedSeconds = frameTime * timeScaleCompensate;
            var delta = TimeSpan.FromSeconds(compensatedSeconds);

            if (_despawnQuery.TryGetComponent(projUid, out var despawn))
                despawn.Lifetime += compensatedSeconds;

            if (_projectileQuery.TryGetComponent(projUid, out var projComp) && projComp.WhenToStopIgnoringShooter > curTime)
            {
                projComp.WhenToStopIgnoringShooter += delta;
                Dirty(projUid, projComp);
            }

            if (_thrownQuery.TryGetComponent(projUid, out var thrown))
            {
                var dirtyThrown = false;

                if (thrown.LandTime != null)
                {
                    thrown.LandTime = thrown.LandTime.Value + delta;
                    dirtyThrown = true;
                }

                if (thrown.ThrownTime != null)
                {
                    thrown.ThrownTime = thrown.ThrownTime.Value + delta;
                    dirtyThrown = true;
                }

                if (dirtyThrown)
                    Dirty(projUid, thrown);
            }
        }

        var domeQuery = EntityQueryEnumerator<ClockworkTimeStopDomeComponent, TransformComponent>();
        while (domeQuery.MoveNext(out var domeUid, out var dome, out var xform))
        {
            if (dome.LifeStage >= ComponentLifeStage.Stopping)
                continue;

            var mapCoords = _transform.GetMapCoordinates(domeUid, xform);

            FreezeProjectilesInRange(domeUid, dome, mapCoords);

            if (curTime < dome.NextUpdate)
                continue;

            dome.NextUpdate = curTime + dome.UpdateInterval;

            foreach (var ent in _lookup.GetEntitiesInRange<MovementSpeedModifierComponent>(mapCoords, dome.Radius))
            {
                if (IsClockworkImmune(ent.Owner))
                    continue;

                var hadComp = _slowedQuery.TryGetComponent(ent.Owner, out var existing);
                var slowedComp = EnsureComp<ClockworkTimeSlowedComponent>(ent.Owner);
                var modifierChanged = !hadComp
                    || !MathHelper.CloseTo(existing!.SpeedModifier, dome.SpeedMultiplier)
                    || !MathHelper.CloseTo(existing.AttackRateModifier, dome.AttackRateMultiplier);

                slowedComp.SpeedModifier = dome.SpeedMultiplier;
                slowedComp.AttackRateModifier = dome.AttackRateMultiplier;
                slowedComp.ExpiresAt = curTime + dome.SlowRefreshDuration;
                Dirty(ent.Owner, slowedComp);

                if (modifierChanged)
                {
                    _movementSpeed.RefreshMovementSpeedModifiers(ent.Owner);
                    _blocker.UpdateCanMove(ent.Owner);
                }
            }
        }
    }

    private void FreezeProjectilesInRange(EntityUid domeUid, ClockworkTimeStopDomeComponent dome, MapCoordinates mapCoords)
    {
        foreach (var ent in _lookup.GetEntitiesInRange<ProjectileComponent>(mapCoords, dome.Radius))
        {
            if (_frozenQuery.HasComponent(ent.Owner) || !_physicsQuery.TryGetComponent(ent.Owner, out var phys))
                continue;

            FreezeEntity(ent.Owner, phys, domeUid, dome.ProjectileSpeedMultiplier);
        }

        foreach (var ent in _lookup.GetEntitiesInRange<ThrownItemComponent>(mapCoords, dome.Radius))
        {
            if (ent.Comp.Landed && ent.Comp.ThrownTime == null)
                continue;

            if (_frozenQuery.HasComponent(ent.Owner) || !_physicsQuery.TryGetComponent(ent.Owner, out var phys))
                continue;

            FreezeEntity(ent.Owner, phys, domeUid, dome.ProjectileSpeedMultiplier);
        }
    }

    public void FreezeEntity(EntityUid uid, PhysicsComponent phys, EntityUid domeUid, float speedMultiplier = 0.08f)
    {
        if (_frozenQuery.HasComponent(uid) || phys.BodyType == BodyType.Static)
            return;

        var frozen = EnsureComp<ClockworkTimeFrozenProjectileComponent>(uid);
        frozen.SavedLinearVelocity = phys.LinearVelocity;
        frozen.SavedAngularVelocity = phys.AngularVelocity;
        frozen.OriginalBodyType = phys.BodyType;
        frozen.SpeedMultiplier = speedMultiplier;
        frozen.DomeUid = domeUid;

        if (speedMultiplier > 0f)
        {
            _physics.SetLinearVelocity(uid, phys.LinearVelocity * speedMultiplier, body: phys);
            _physics.SetAngularVelocity(uid, phys.AngularVelocity * speedMultiplier, body: phys);
            _physics.WakeBody(uid, body: phys);
        }
        else
        {
            _physics.SetLinearVelocity(uid, Vector2.Zero, body: phys);
            _physics.SetAngularVelocity(uid, 0f, body: phys);
            _physics.SetBodyType(uid, BodyType.Static, body: phys);
        }
    }

    private bool IsClockworkImmune(EntityUid uid)
    {
        return _cultistQuery.HasComponent(uid)
            || _scarabQuery.HasComponent(uid)
            || _faction.IsMember(uid, ClockworkFaction);
    }

    private static bool TryGetRaySphereEntryDistance(
        Vector2 origin,
        Vector2 unitDir,
        Vector2 center,
        float radius,
        float maxDistance,
        out float entryDistance)
    {
        entryDistance = 0f;

        var oc = origin - center;
        var rSq = radius * radius;
        if (oc.LengthSquared() <= rSq)
            return true;

        var b = Vector2.Dot(oc, unitDir);
        var c = oc.LengthSquared() - rSq;
        var disc = b * b - c;
        if (disc < 0f)
            return false;

        var t = -b - MathF.Sqrt(disc);
        if (t < 0f || t > maxDistance)
            return false;

        entryDistance = t;
        return true;
    }
}
