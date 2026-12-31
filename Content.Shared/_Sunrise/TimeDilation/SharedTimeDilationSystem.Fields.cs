using System.Numerics;
using Content.Shared._Sunrise.Throwing;
using Content.Shared.Ghost.Components;
using Content.Shared.Movement.Components;
using Content.Shared.NPC.Systems;

using Content.Shared.Whitelist;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Physics;

namespace Content.Shared._Sunrise.TimeDilation;

public sealed partial class SharedTimeDilationSystem
{
    [Dependency] private EntityLookupSystem _fieldLookup = default!;
    [Dependency] private SharedTransformSystem _fieldTransform = default!;
    [Dependency] private EntityWhitelistSystem _fieldWhitelist = default!;
    [Dependency] private NpcFactionSystem _fieldFaction = default!;
    [Dependency] private MetaDataSystem _fieldMetadata = default!;
    [Dependency] private EntityQuery<SlidingThrownItemComponent> _slidingThrowQuery = default!;
    [Dependency] private EntityQuery<GhostComponent> _ghostQuery = default!;

    private readonly HashSet<EntityUid> _fieldEntities = new();

    private void InitializeFields()
    {
        if (!_net.IsServer)
            return;

        SubscribeLocalEvent<TimeDilationFieldComponent, ComponentStartup>(OnFieldStartup);
        SubscribeLocalEvent<TimeDilationFieldComponent, ComponentShutdown>(OnFieldShutdown);
        SubscribeLocalEvent<SlidingThrownItemComponent, PhysicsSleepEvent>(OnSlidingItemSleep);
        SubscribeLocalEvent<SlidingThrownItemComponent, EntGotInsertedIntoContainerMessage>(OnSlidingItemStored);
    }

    private void OnSlidingItemSleep(Entity<SlidingThrownItemComponent> ent, ref PhysicsSleepEvent args)
    {
        if (!_dilatedPhysicsQuery.TryComp(ent, out var dilation) || dilation.Multiplier != 0f)
            RemComp(ent.Owner, ent.Comp);
    }

    private void OnSlidingItemStored(Entity<SlidingThrownItemComponent> ent, ref EntGotInsertedIntoContainerMessage args) =>
        RemComp(ent.Owner, ent.Comp);

    private void OnFieldStartup(Entity<TimeDilationFieldComponent> ent, ref ComponentStartup args)
    {
        var field = ent.Comp;
        field.StartTime = GetFieldTime(ent);
        field.EndTime = GetLiveFieldEndTime(ent, field.StartTime);
        Dirty(ent, field);
    }

    private void OnFieldShutdown(Entity<TimeDilationFieldComponent> ent, ref ComponentShutdown args) =>
        ClearFieldTargets(ent.Owner, ent.Comp);

    /// <summary>Переносит поле и сразу снимает его вклад с целей предыдущей карты.</summary>
    public void MoveField(Entity<TimeDilationFieldComponent> ent, EntityCoordinates coordinates)
    {
        if (!_net.IsServer)
            return;

        var transform = Transform(ent);
        var oldMap = transform.MapID;
        _fieldTransform.SetCoordinates(ent, coordinates);
        if (transform.MapID != oldMap)
            ClearFieldTargets(ent.Owner, ent.Comp);
    }

    private void ClearFieldTargets(EntityUid uid, TimeDilationFieldComponent field)
    {
        foreach (var target in field.AffectedTargets.Keys)
            RemoveSource(target, uid);

        field.AffectedTargets.Clear();
        field.LastMovementRadius = 0f;
    }

    private void UpdateFields()
    {
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<TimeDilationFieldComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var field, out var transform))
        {
            SyncFieldEndTime((uid, field), now);
            var radius = GetFieldRadius((uid, field), now);
            if (!IsFieldActive(uid, field, transform, radius))
            {
                ClearFieldTargets(uid, field);
                continue;
            }

            var refreshMovement = now >= field.NextUpdate || radius != field.LastMovementRadius;
            var center = _fieldTransform.GetMapCoordinates(uid, transform);
            var targets = field.CurrentTargets;
            targets.Clear();
            var movement = field.ProjectilesAndThrownOnly
                ? TimeDilationModifiers.Normal
                : new TimeDilationModifiers(field.MovementSpeedMultiplier, field.AttackRateMultiplier, 1f);


            if (refreshMovement)
            {
                field.NextUpdate = now + field.UpdateInterval;
                field.LastMovementRadius = radius;
                if (movement != TimeDilationModifiers.Normal)
                {
                    foreach (var ent in _fieldLookup.GetEntitiesInRange<MovementSpeedModifierComponent>(center, radius))
                    {
                        if ((!field.UseComponentLookup || IsInsideField(ent, center, radius * radius)) &&
                            !_ghostQuery.HasComp(ent.Owner) &&
                            !IsFieldImmune(ent.Owner, field.MovementImmunity))
                            targets[ent.Owner] = movement;
                    }
                }
            }
            else
            {
                foreach (var (target, modifiers) in field.AffectedTargets)
                {
                    if (modifiers.Movement != 1f || modifiers.MeleeAttackRate != 1f)
                        targets[target] = movement;
                }
            }

            if (field.ProjectileSpeedMultiplier != 1f || field.ProcessSpeedMultiplier != 1f)
                CollectProjectilesTimersAndProcesses((uid, field), center, radius);

            if (field.ImmuneEntity is { } immune)
                targets.Remove(immune);

            foreach (var (target, modifiers) in targets)
            {
                if (!field.AffectedTargets.TryGetValue(target, out var previous) || previous != modifiers)
                    Apply(target, uid, null, modifiers);
            }

            foreach (var target in field.AffectedTargets.Keys)
            {
                if (!targets.ContainsKey(target))
                    RemoveSource(target, uid);
            }

            (field.AffectedTargets, field.CurrentTargets) = (field.CurrentTargets, field.AffectedTargets);
        }
    }

    private void SyncFieldEndTime(Entity<TimeDilationFieldComponent> ent, TimeSpan now)
    {
        var endTime = GetLiveFieldEndTime(ent, now);
        var previous = ent.Comp.EndTime;
        // Вычитание шага из float даёт погрешность, которую не нужно отправлять клиенту каждый тик.
        if (endTime == previous ||
            (endTime is { } end && previous is { } oldEnd && (end - oldEnd).Duration() <= TimeSpan.FromMilliseconds(0.1)))
            return;

        ent.Comp.EndTime = endTime;
        Dirty(ent, ent.Comp);
    }

    private void CollectProjectilesTimersAndProcesses(Entity<TimeDilationFieldComponent> field, MapCoordinates center, float radius)
    {
        _fieldEntities.Clear();
        var useComponents = field.Comp.UseComponentLookup && radius >= 10f;
        if (useComponents)
            CollectFieldCandidates(center.MapId, field.Comp.ProjectileSpeedMultiplier != 1f, field.Comp.ProcessSpeedMultiplier != 1f);
        else
            _fieldLookup.GetEntitiesInRange(center.MapId, center.Position, radius, _fieldEntities, LookupFlags.All);

        var projectile = new TimeDilationModifiers(1f, 1f, field.Comp.ProjectileSpeedMultiplier);
        var timer = new TimeDilationModifiers(1f, 1f, 1f, field.Comp.ProjectileSpeedMultiplier);
        var process = new TimeDilationModifiers(1f, 1f, 1f, field.Comp.ProcessSpeedMultiplier);
        var targets = field.Comp.CurrentTargets;

        foreach (var target in _fieldEntities)
        {
            if (target == field.Owner ||
                _ghostQuery.HasComp(target) ||
                (field.Comp.UseComponentLookup && !IsInsideField(target, center, radius * radius)))
                continue;

            var contribution = TimeDilationModifiers.Normal;
            if (!field.Comp.ProjectilesAndThrownOnly &&
                process != TimeDilationModifiers.Normal &&
                CanDilateProcess(target, field.Comp.MovementImmunity))
            {
                contribution = process;
            }

            if (projectile != TimeDilationModifiers.Normal)
            {
                var isProjectile = _projectileQuery.HasComp(target) || _slidingThrowQuery.HasComp(target) ||
                    (_thrownQuery.TryComp(target, out var thrown) && (!thrown.Landed || thrown.ThrownTime != null));
                var hasTimer = !field.Comp.ProjectilesAndThrownOnly &&
                    (_activeTimerQuery.HasComp(target) ||
                     (_despawnQuery.HasComp(target) && !_fieldQuery.HasComp(target) && !_audioQuery.HasComp(target)));

                if ((isProjectile || hasTimer) &&
                    !IsFieldImmune(target, field.Comp.MovementImmunity) &&
                    !IsFieldImmune(target, field.Comp.ProjectileImmunity))
                    contribution = contribution.Min(isProjectile ? projectile : timer);
            }

            if (contribution == TimeDilationModifiers.Normal)
                continue;

            targets[target] = targets.TryGetValue(target, out var modifiers)
                ? modifiers.Min(contribution)
                : contribution;
        }
    }

    private bool IsInsideField(EntityUid uid, MapCoordinates center, float radiusSquared) =>
        Vector2.DistanceSquared(_fieldTransform.GetWorldPosition(uid), center.Position) <= radiusSquared;

    private bool IsFieldActive(EntityUid uid, TimeDilationFieldComponent field, TransformComponent transform, float radius) =>
        transform.MapID != MapId.Nullspace && float.IsFinite(radius) && radius > 0f &&
        field.LifeStage < ComponentLifeStage.Stopping && !TerminatingOrDeleted(uid) && !EntityManager.IsQueuedForDeletion(uid);

    private bool IsFieldImmune(EntityUid uid, TimeDilationFieldImmunity? immunity)
    {
        if (immunity == null)
            return false;

        if (immunity.Whitelist is { } whitelist && _fieldWhitelist.IsValid(whitelist, uid))
            return true;

        foreach (var faction in immunity.Factions)
        {
            if (_fieldFaction.IsMember(uid, faction))
                return true;
        }

        return false;
    }
}
