using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.EntityEffects;
using Content.Shared.FixedPoint;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.EntityEffects.Effects.Body;

/// <summary>Выпускает заданный объём крови через BloodstreamSystem с созданием следов кровопотери.</summary>
/// <inheritdoc cref="EntityEffectSystem{T,TEffect}"/>
public sealed partial class SunriseBleedOutEntityEffectSystem : EntityEffectSystem<BloodstreamComponent, SunriseBleedOut>
{
    [Dependency] private BloodstreamSystem _blood = default!;

    protected override void Effect(Entity<BloodstreamComponent> entity, ref EntityEffectEvent<SunriseBleedOut> args)
    {
        _blood.TryBleedOut(entity.AsNullable(), args.Effect.Amount * args.Scale);
    }
}

/// <inheritdoc cref="EntityEffect"/>
public sealed partial class SunriseBleedOut : EntityEffectBase<SunriseBleedOut>
{
    [DataField(required: true)]
    public FixedPoint2 Amount;

}
