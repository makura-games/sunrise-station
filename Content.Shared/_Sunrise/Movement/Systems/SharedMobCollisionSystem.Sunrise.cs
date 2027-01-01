using Content.Shared._Sunrise.Movement.Components;
using Content.Shared.Movement.Components;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Movement.Systems;

public abstract partial class SharedMobCollisionSystem
{
    protected bool PushingStatic;

    private void OnMobCollisionStartup(Entity<MobCollisionComponent> ent, ref ComponentStartup args)
    {
        if (ent.Comp.Colliding)
            EnsureComp<ActiveMobCollisionComponent>(ent);
    }

    private void OnMobCollisionAfterAutoHandleState(Entity<MobCollisionComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        UpdateActiveMobCollision(ent.Owner, ent.Comp.Colliding);
    }

    private void UpdateActiveMobCollision(EntityUid uid, bool active)
    {
        if (TerminatingOrDeleted(uid))
            return;

        if (active)
            EnsureComp<ActiveMobCollisionComponent>(uid);
        else
            RemCompDeferred<ActiveMobCollisionComponent>(uid);
    }
}
