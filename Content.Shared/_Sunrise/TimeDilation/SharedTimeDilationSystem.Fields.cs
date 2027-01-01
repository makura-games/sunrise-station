using System.Numerics;
using Content.Shared._Sunrise.Throwing;
using Content.Shared.Ghost.Components;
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
        field.NextUpdate = TimeSpan.Zero;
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

            var refresh = now >= field.NextUpdate;
            if (!refresh && field.ProjectileSpeedMultiplier == 1f)
                continue;

            var center = _fieldTransform.GetMapCoordinates(uid, transform);
            var targets = field.CurrentTargets;
            targets.Clear();
            var movement = field.ProjectilesAndThrownOnly
                ? TimeDilationModifiers.Normal
                : new TimeDilationModifiers(field.MovementSpeedMultiplier, field.AttackRateMultiplier, 1f);

            if (refresh)
                field.NextUpdate = now + field.UpdateInterval;
            else
            {
                // Между полными проверками обновляем только полёт. Остановленный снаряд
                // временно статичен и будет проверен при следующем полном обходе.
                foreach (var (target, previous) in field.AffectedTargets)
                {
                    if (TerminatingOrDeleted(target))
                        continue;

                    var retained = previous.ProjectileSpeed == 0f
                        ? previous
                        : previous with { ProjectileSpeed = 1f };
                    if (retained != TimeDilationModifiers.Normal)
                        targets[target] = retained;
                }
            }

            CollectFieldTargets((uid, field), center, radius, refresh);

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

    private void CollectFieldTargets(Entity<TimeDilationFieldComponent> field, MapCoordinates center, float radius, bool refresh)
    {
        _fieldEntities.Clear();
        // Быстрые снаряды проверяем каждый тик. Закреплённые устройства, таймеры
        // и содержимое инвентарей ищем только в пределах поля по его интервалу.
        var flags = LookupFlags.Dynamic | LookupFlags.Sundries | LookupFlags.Sensors;
        if (refresh)
            flags |= LookupFlags.Static | LookupFlags.Contained;
        _fieldLookup.GetEntitiesInRange(center.MapId, center.Position, radius, _fieldEntities, flags);

        var movement = new TimeDilationModifiers(field.Comp.MovementSpeedMultiplier, field.Comp.AttackRateMultiplier, 1f);
        var projectile = new TimeDilationModifiers(1f, 1f, field.Comp.ProjectileSpeedMultiplier);
        var timer = new TimeDilationModifiers(1f, 1f, 1f, field.Comp.ProjectileSpeedMultiplier);
        var process = new TimeDilationModifiers(1f, 1f, 1f, field.Comp.ProcessSpeedMultiplier);
        var targets = field.Comp.CurrentTargets;

        foreach (var target in _fieldEntities)
        {
            var isProjectile = projectile != TimeDilationModifiers.Normal &&
                (_projectileQuery.HasComp(target) || _slidingThrowQuery.HasComp(target) ||
                 _thrownQuery.TryComp(target, out var thrown) && (!thrown.Landed || thrown.ThrownTime != null));
            if ((!refresh && !isProjectile) || target == field.Owner || _ghostQuery.HasComp(target))
                continue;

            var contribution = TimeDilationModifiers.Normal;
            if (refresh && movement != TimeDilationModifiers.Normal && _processMovementQuery.HasComp(target) &&
                !IsFieldImmune(target, field.Comp.MovementImmunity))
                contribution = movement;

            if (refresh && !field.Comp.ProjectilesAndThrownOnly && process != TimeDilationModifiers.Normal && CanDilateProcess(target, field.Comp.MovementImmunity))
            {
                contribution = contribution.Min(process);
            }

            if (projectile != TimeDilationModifiers.Normal)
            {
                var hasTimer = refresh && !field.Comp.ProjectilesAndThrownOnly && (_activeTimerQuery.HasComp(target) ||
                    _despawnQuery.HasComp(target) && !_fieldQuery.HasComp(target) && !_audioQuery.HasComp(target));

                if ((isProjectile || hasTimer) &&
                    !IsFieldImmune(target, field.Comp.MovementImmunity) &&
                    !IsFieldImmune(target, field.Comp.ProjectileImmunity))
                    contribution = contribution.Min(isProjectile ? projectile : timer);
            }

            if (contribution == TimeDilationModifiers.Normal ||
                field.Comp.UseComponentLookup && !IsInsideField(target, center, radius * radius))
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
