using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.EntityEffects;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.EntityEffects.Effects.Body;

/// <summary>Восстанавливает только недостающую кровь и может полностью остановить кровотечение.</summary>
/// <inheritdoc cref="EntityEffectSystem{T,TEffect}"/>
public sealed partial class SunriseRegulateBloodEntityEffectSystem : EntityEffectSystem<BloodstreamComponent, SunriseRegulateBlood>
{
    [Dependency] private BloodstreamSystem _blood = default!;

    protected override void Effect(Entity<BloodstreamComponent> entity, ref EntityEffectEvent<SunriseRegulateBlood> args)
    {
        if (args.Effect.StopBleeding)
            _blood.TryModifyBleedAmount(entity.AsNullable(), -entity.Comp.BleedAmount);
        if (args.Effect.RestoreAmount > 0 && _blood.GetBloodLevel(entity.AsNullable()) < 1f)
            _blood.TryRegulateBloodLevel(entity.AsNullable(), args.Effect.RestoreAmount * args.Scale);
    }
}

/// <inheritdoc cref="EntityEffect"/>
public sealed partial class SunriseRegulateBlood : EntityEffectBase<SunriseRegulateBlood>
{
    [DataField]
    public float RestoreAmount;

    [DataField]
    public bool StopBleeding;

}
