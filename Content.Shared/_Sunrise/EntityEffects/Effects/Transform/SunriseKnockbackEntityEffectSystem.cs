using System.Numerics;
using Content.Shared._Sunrise.Throwing;
using Content.Shared.EntityEffects;
using Content.Shared.Throwing;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Shared._Sunrise.EntityEffects.Effects.Transform;

/// <summary>Отбрасывает цель от инициатора через ThrowingSystem и может назначить эффекты удара о препятствие.</summary>
/// <inheritdoc cref="EntityEffectSystem{T,TEffect}"/>
public sealed partial class SunriseKnockbackEntityEffectSystem : EntityEffectSystem<TransformComponent, SunriseKnockback>
{
    [Dependency] private ThrowingSystem _throwing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private IGameTiming _timing = default!;

    [Dependency] private INetManager _net = default!;

    protected override void Effect(Entity<TransformComponent> entity, ref EntityEffectEvent<SunriseKnockback> args)
    {
        if (_net.IsClient)
            return;

        if (args.User is not { } user || !TryComp(user, out TransformComponent? source) || source.MapID != entity.Comp.MapID)
            return;

        var direction = _transform.GetWorldPosition(entity.Comp) - _transform.GetWorldPosition(user);
        if (direction.LengthSquared() < 0.001f)
            direction = Vector2.UnitY;

        if (args.Effect.ImpactEffects.Length > 0)
        {
            var impact = EnsureComp<ThrownImpactEffectsComponent>(entity);
            impact.Origin = user;
            impact.Effects = args.Effect.ImpactEffects;
            impact.ExpireTime = _timing.CurTime + args.Effect.ImpactLifetime;
        }

        if (!_throwing.TryThrow(entity, direction.Normalized() * args.Effect.Distance * args.Scale, args.Effect.Speed, user))
            RemComp<ThrownImpactEffectsComponent>(entity);
    }
}

/// <inheritdoc cref="EntityEffect"/>
public sealed partial class SunriseKnockback : EntityEffectBase<SunriseKnockback>
{
    [DataField]
    public float Distance = 3;

    [DataField]
    public float Speed = 8;

    [DataField]
    public EntityEffect[] ImpactEffects = [];

    [DataField]
    public TimeSpan ImpactLifetime = TimeSpan.FromSeconds(2.5);

}
