using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.EntityConditions;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.EntityConditions;

/// <summary>Сравнивает суммарный положительный урон с абсолютным порогом и долей порога смерти.</summary>
public sealed partial class SunriseDamageCondition : EntityConditionBase<SunriseDamageCondition>
{
    [DataField]
    public FixedPoint2 Minimum;

    [DataField]
    public float? MinimumDeadFraction;

    public override string EntityConditionGuidebookText(IPrototypeManager prototype) => string.Empty;
}

public sealed partial class SunriseDamageConditionSystem : EntityConditionSystem<DamageableComponent, SunriseDamageCondition>
{
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private MobThresholdSystem _thresholds = default!;

    protected override void Condition(Entity<DamageableComponent> entity, ref EntityConditionEvent<SunriseDamageCondition> args)
    {
        var amount = _damage.GetPositiveDamage(entity).GetTotal();
        args.Result = amount >= args.Condition.Minimum &&
            (args.Condition.MinimumDeadFraction is not { } fraction ||
             !_thresholds.TryGetDeadThreshold(entity.Owner, out var threshold) || amount >= threshold * fraction);
    }
}
