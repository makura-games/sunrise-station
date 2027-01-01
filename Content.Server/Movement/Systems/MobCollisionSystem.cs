using System.Numerics;
using Content.Shared.CCVar;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Robust.Shared.Physics.Components;
using Robust.Shared.Player;

namespace Content.Server.Movement.Systems;

public sealed partial class MobCollisionSystem : SharedMobCollisionSystem
{
    [Dependency] private EntityQuery<ActorComponent> _actorQuery = default!;

    private bool _mobPushing; // Sunrise added - кэшируем CVar

    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(CfgManager, CCVars.MovementMobPushing, val => _mobPushing = val, true); // Sunrise added
        SubscribeLocalEvent<MobCollisionComponent, MobCollisionMessage>(OnServerMobCollision);
    }

    private void OnServerMobCollision(Entity<MobCollisionComponent> ent, ref MobCollisionMessage args)
    {
        MoveMob((ent.Owner, ent.Comp, Transform(ent.Owner)), args.Direction, args.SpeedModifier);
    }

    public override void Update(float frameTime)
    {
        if (!_mobPushing) // Sunrise edit - кэшированный CVar
            return;

        // Sunrise edit start - отсекаем неподвижных мобов и мобов без контактов до вызова HandleCollisions
        var query = EntityQueryEnumerator<MobCollisionComponent, PhysicsComponent>();

        while (query.MoveNext(out var uid, out var comp, out var physics))
        {
            if (physics.ContactCount == 0 ||
                (physics.LinearVelocity == Vector2.Zero && !PushingStatic) ||
                _actorQuery.HasComp(uid))
                continue;

            HandleCollisions((uid, comp, physics), frameTime);
        }
        // Sunrise edit end

        base.Update(frameTime);
    }

    protected override void RaiseCollisionEvent(EntityUid uid, Vector2 direction, float speedMod)
    {
        RaiseLocalEvent(uid, new MobCollisionMessage()
        {
            Direction = direction,
            SpeedModifier = speedMod,
        });
    }
}
