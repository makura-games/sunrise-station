using Content.Server.Construction.Components;
using Content.Server.Destructible;
using Content.Server.Destructible.Thresholds;
using Content.Server.Destructible.Thresholds.Behaviors;
using Content.Shared._Sunrise.EntityEffects.Effects.Transform;
using Content.Shared.Damage.Components;
using Content.Shared.Destructible;
using Content.Shared.Destructible.Thresholds.Triggers;
using Content.Shared.Explosion.Components;
using Robust.Shared.Containers;
using Robust.Shared.Physics;

namespace Content.Server._Sunrise.Destructible;

/// <summary>Разрушает объекты с сохранением ресурсов и узлов конструкции без исполнения опасных порогов.</summary>
public sealed partial class DestructibleDismantleSystem : EntitySystem
{
    [Dependency] private DestructibleSystem _destructible = default!;
    [Dependency] private SharedContainerSystem _containers = default!;

    public bool CanDismantle(Entity<DestructibleComponent?> entity, SunriseDismantle settings, bool quiet = false)
    {
        if (!Resolve(entity, ref entity.Comp, false) || TerminatingOrDeleted(entity) ||
            EntityManager.IsQueuedForDeletion(entity) || HasComp<GodmodeComponent>(entity) ||
            !HasComp<DamageableComponent>(entity) || GetDismantleThreshold(entity.Comp) == null ||
            !_destructible.CanDestroy(entity))
            return false;

        if (settings.RequireStructuralBarrier &&
            (!Transform(entity).Anchored || !TryComp<Robust.Shared.Physics.Components.PhysicsComponent>(entity, out var body) ||
             !body.CanCollide || !SunriseDismantle.IsStructuralBarrier(body.CollisionLayer)))
            return false;

        if (!settings.RequireBlocking)
            return true;

        if (!TryComp<FixturesComponent>(entity, out var fixtures))
            return false;

        foreach (var fixture in fixtures.Fixtures.Values)
        {
            if (fixture.Hard && fixture.CollisionLayer != 0)
                return true;
        }

        return false;
    }

    /// <summary>Исполняет штатные действия дропа и смены узла; удаляет сущность, только если узел не изменился.</summary>
    public bool TryDismantle(Entity<DestructibleComponent?> entity, SunriseDismantle settings, EntityUid? user = null)
    {
        if (!CanDismantle(entity, settings) || !Resolve(entity, ref entity.Comp))
            return false;

        var threshold = GetDismantleThreshold(entity.Comp)!;
        var nodeChanged = false;
        if (settings.SuppressExplosions)
            RemComp<ExplosiveComponent>(entity);
        if (settings.Effect is { } effect)
            Spawn(effect, Transform(entity).Coordinates);
        if (settings.PreserveDrops && !threshold.Triggered)
        {
            threshold.Triggered = true;
            threshold.OldTriggered = true;

            foreach (var behavior in threshold.Behaviors)
            {
                if (TerminatingOrDeleted(entity) || EntityManager.IsQueuedForDeletion(entity))
                    break;

                if (!IsDropBehavior(behavior))
                    continue;

                TryComp<ConstructionComponent>(entity, out var construction);
                var oldNode = construction?.Node;
                behavior.Execute(entity, _destructible, user);

                if (behavior is ChangeConstructionNodeBehavior && construction?.Node != oldNode)
                    nodeChanged = true;
            }
        }

        if (!nodeChanged && !TerminatingOrDeleted(entity) && !EntityManager.IsQueuedForDeletion(entity))
        {
            if (settings.EmptyContainersBeforeDestruction && TryComp<ContainerManagerComponent>(entity, out var containers))
            {
                var destination = Transform(entity).Coordinates;
                var list = new List<BaseContainer>(containers.Containers.Values);
                foreach (var container in list)
                {
                    if (TerminatingOrDeleted(entity) || EntityManager.IsQueuedForDeletion(entity))
                        break;

                    _containers.EmptyContainer(container, force: true, destination: destination);
                }
            }

            if (!TerminatingOrDeleted(entity) && !EntityManager.IsQueuedForDeletion(entity))
                _destructible.DestroyEntity(entity);
        }

        return nodeChanged || TerminatingOrDeleted(entity) || EntityManager.IsQueuedForDeletion(entity);
    }

    private static DamageThreshold? GetDismantleThreshold(DestructibleComponent component)
    {
        DamageThreshold? selected = null;
        var selectedPriority = int.MaxValue;
        foreach (var threshold in component.Thresholds)
        {
            if (threshold.Trigger is not DamageTrigger)
                continue;

            var priority = int.MaxValue;
            foreach (var behavior in threshold.Behaviors)
            {
                if (behavior is ChangeConstructionNodeBehavior)
                    priority = 0;
                else if (behavior is DoActsBehavior acts && acts.HasAct(ThresholdActs.Destruction))
                    priority = Math.Min(priority, threshold.Behaviors.Count > 1 ? 0 : 2);
                else if (behavior is SpawnEntitiesBehavior or WeightedSpawnEntityBehavior ||
                         behavior is DoActsBehavior breakage && breakage.HasAct(ThresholdActs.Breakage))
                    priority = Math.Min(priority, 1);
            }

            if (priority < selectedPriority ||
                priority == selectedPriority && selected != null && threshold.CompareTo(selected) < 0)
            {
                selected = threshold;
                selectedPriority = priority;
            }
        }

        return selected;
    }

    private static bool IsDropBehavior(IThresholdBehavior behavior)
    {
        return behavior is SpawnEntitiesBehavior
            or WeightedSpawnEntityBehavior
            or ChangeConstructionNodeBehavior
            or PlaySoundBehavior
            or EmptyAllContainersBehaviour
            or EmptyContainersBehaviour
            or EjectVendorItems
            or DumpRestockInventory;
    }

}
