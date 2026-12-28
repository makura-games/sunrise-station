using Content.Server.NPC.HTN;
using Content.Server.Explosion.EntitySystems;
using Content.Server.Spawners.EntitySystems;
using Content.Shared.Weapons.Ranged.Systems;
using Content.Shared.Trigger.Systems;

namespace Content.Server._Sunrise.Weapons.PointDefense;

/// <summary>Обрабатывает перехват целей противометеоритными турелями.</summary>
public sealed partial class SunrisePointDefenseSystem : EntitySystem
{
    [Dependency] private ProjectileGrenadeSystem _projectileGrenade = default!;
    [Dependency] private SpawnOnDespawnSystem _spawnOnDespawn = default!;
    [Dependency] private TriggerSystem _trigger = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SunrisePointDefenseComponent, GunShotEvent>(OnGunShot);
    }

    private void OnGunShot(Entity<SunrisePointDefenseComponent> ent, ref GunShotEvent args)
    {
        if (!ent.Comp.InterceptOnShot || !TryComp<HTNComponent>(ent, out var htn)
            || !htn.Blackboard.TryGetValue<EntityUid>(ent.Comp.TargetKey, out var target, EntityManager))
            return;

        TryIntercept(target, ent);
    }

    public bool TryIntercept(EntityUid target, EntityUid user)
    {
        if (!CanIntercept(target))
            return false;

        DoIntercept(target, user);
        return true;
    }

    private bool CanIntercept(EntityUid target)
    {
        return !TerminatingOrDeleted(target)
               && !EntityManager.IsQueuedForDeletion(target)
               && HasComp<SunrisePDTargetComponent>(target);
    }

    private void DoIntercept(EntityUid target, EntityUid user)
    {
        DetonateInterceptor(target, user);
    }

    /// <summary>Активирует взрыв и осколочную начинку снаряда не более одного раза.</summary>
    public void DetonateInterceptor(EntityUid target, EntityUid? user = null)
    {
        if (TerminatingOrDeleted(target) || EntityManager.IsQueuedForDeletion(target))
            return;

        var source = user ?? target;
        if (!_projectileGrenade.TryTriggerOnIntercept(target, source)
            && !_spawnOnDespawn.TrySpawnShrapnelOnIntercept(target))
            _trigger.Trigger(target, source, "trigger", predicted: false);

        if (!TerminatingOrDeleted(target) && !EntityManager.IsQueuedForDeletion(target))
            QueueDel(target);
    }
}
