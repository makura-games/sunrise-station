using Content.Shared.Movement.Components;
using Content.Shared.NPC.Systems;

using Content.Shared.Whitelist;
using Robust.Shared.Map;

namespace Content.Shared._Sunrise.TimeDilation;

public sealed partial class SharedTimeDilationSystem
{
    [Dependency] private EntityLookupSystem _fieldLookup = default!;
    [Dependency] private SharedTransformSystem _fieldTransform = default!;
    [Dependency] private EntityWhitelistSystem _fieldWhitelist = default!;
    [Dependency] private NpcFactionSystem _fieldFaction = default!;

    private readonly HashSet<EntityUid> _fieldEntities = new();

    private void InitializeFields()
    {
        if (_net.IsServer)
            SubscribeLocalEvent<TimeDilationFieldComponent, ComponentShutdown>(OnFieldShutdown);
    }

    private void OnFieldShutdown(Entity<TimeDilationFieldComponent> ent, ref ComponentShutdown args)
    {
        RemComp<TimeDilationAudioFieldComponent>(ent.Owner);
        foreach (var target in ent.Comp.AffectedTargets.Keys)
            RemoveSource(target, ent.Owner);
    }

    private void UpdateFields()
    {
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<TimeDilationFieldComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var field, out var transform))
        {
            if (!IsFieldActive(uid, field, transform))
            {
                RemComp<TimeDilationAudioFieldComponent>(uid);
                continue;
            }

            UpdateAudioField(uid, field);

            var refreshMovement = now >= field.NextUpdate;
            var center = _fieldTransform.GetMapCoordinates(uid, transform);
            var targets = field.CurrentTargets;
            targets.Clear();
            var expiresAt = now + (field.RefreshDuration < field.UpdateInterval ? field.UpdateInterval : field.RefreshDuration);
            var movement = new TimeDilationModifiers(field.MovementSpeedMultiplier, field.AttackRateMultiplier, 1f);


            if (refreshMovement)
            {
                field.NextUpdate = now + field.UpdateInterval;
                if (movement != TimeDilationModifiers.Normal)
                {
                    foreach (var ent in _fieldLookup.GetEntitiesInRange<MovementSpeedModifierComponent>(center, field.Radius))
                    {
                        if (!IsFieldImmune(ent.Owner, field.MovementImmunity))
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

            if (field.ProjectileSpeedMultiplier != 1f)
                CollectProjectilesAndTimers((uid, field), center);

            foreach (var (target, modifiers) in targets)
            {
                if (refreshMovement || !field.AffectedTargets.TryGetValue(target, out var previous) || previous != modifiers)
                    Apply(target, uid, expiresAt, modifiers);
            }

            foreach (var target in field.AffectedTargets.Keys)
            {
                if (!targets.ContainsKey(target))
                    RemoveSource(target, uid);
            }

            (field.AffectedTargets, field.CurrentTargets) = (field.CurrentTargets, field.AffectedTargets);
        }
    }

    private void CollectProjectilesAndTimers(Entity<TimeDilationFieldComponent> field, MapCoordinates center)
    {
        _fieldEntities.Clear();
        // Поиск без фильтра компонента включает содержимое контейнера, даже если у владельца нет таймера.
        _fieldLookup.GetEntitiesInRange(center.MapId, center.Position, field.Comp.Radius, _fieldEntities, LookupFlags.All);
        var projectile = new TimeDilationModifiers(1f, 1f, field.Comp.ProjectileSpeedMultiplier);
        var timer = new TimeDilationModifiers(1f, 1f, 1f, field.Comp.ProjectileSpeedMultiplier);
        var targets = field.Comp.CurrentTargets;

        foreach (var target in _fieldEntities)
        {
            if (target == field.Owner)
                continue;

            var isProjectile = _projectileQuery.HasComp(target) ||
                (_thrownQuery.TryComp(target, out var thrown) && (!thrown.Landed || thrown.ThrownTime != null));
            if (!isProjectile && !_activeTimerQuery.HasComp(target) &&
                (!_despawnQuery.HasComp(target) || _fieldQuery.HasComp(target) || _audioQuery.HasComp(target)))
                continue;

            if (IsFieldImmune(target, field.Comp.ProjectileImmunity))
                continue;

            var contribution = isProjectile ? projectile : timer;
            targets[target] = targets.TryGetValue(target, out var modifiers)
                ? modifiers.Min(contribution)
                : contribution;
        }
    }

    private bool IsFieldActive(EntityUid uid, TimeDilationFieldComponent field, TransformComponent transform) =>
        transform.MapID != MapId.Nullspace && float.IsFinite(field.Radius) && field.Radius > 0f &&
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
