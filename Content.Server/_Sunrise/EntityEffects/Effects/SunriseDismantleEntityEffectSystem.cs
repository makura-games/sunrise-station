using Content.Server._Sunrise.Destructible;
using Content.Shared._Sunrise.EntityEffects.Effects.Transform;
using Content.Shared.EntityEffects;
using Content.Server.Destructible;

namespace Content.Server._Sunrise.EntityEffects.Effects;

public sealed partial class SunriseDismantleEntityEffectSystem : EntityEffectSystem<DestructibleComponent, SunriseDismantle>
{
    [Dependency] private DestructibleDismantleSystem _dismantle = default!;

    protected override void Effect(Entity<DestructibleComponent> entity, ref EntityEffectEvent<SunriseDismantle> args)
        => _dismantle.TryDismantle((entity.Owner, entity.Comp), args.Effect, args.User);
}
