using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.EntityConditions;
using Content.Shared.FixedPoint;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.EntityConditions;

// Группа новых условий активации эффектов химикатов по порогу урона.

/// <summary>
/// Условие. урон указанной группы находится в диапазоне [Min, Max].
/// </summary>
public sealed partial class DamageGroupEntityConditionSystem : EntityConditionSystem<DamageableComponent, DamageGroupCondition>
{
    [Dependency] private DamageableSystem _damageable = default!;

    protected override void Condition(Entity<DamageableComponent> entity, ref EntityConditionEvent<DamageGroupCondition> args)
    {
#pragma warning disable CS0618 // Пользуемся устаревшим методом за неимением альтернатив.
        var value = _damageable.GetDamagePerGroup(entity.AsNullable()).GetValueOrDefault(args.Condition.DamageGroup);
#pragma warning restore CS0618
        args.Result = value >= args.Condition.Min && value <= args.Condition.Max;
    }
}

public sealed partial class DamageGroupCondition : EntityConditionBase<DamageGroupCondition>
{
    [DataField]
    public FixedPoint2 Min = FixedPoint2.Zero;

    [DataField]
    public FixedPoint2 Max = FixedPoint2.MaxValue;

    [DataField(required: true)]
#pragma warning disable CS0618 // Пользуемся устаревшим прототипом за неимением альтернатив.
    public ProtoId<DamageGroupPrototype> DamageGroup;
#pragma warning restore CS0618

    public override string EntityConditionGuidebookText(IPrototypeManager prototype) =>
        Loc.GetString("entity-condition-guidebook-group-damage",
            ("min", Min.Float()),
            ("max", Max == FixedPoint2.MaxValue ? int.MaxValue : Max.Float()),
            ("type", prototype.Index(DamageGroup).LocalizedName));
}

/// <summary>
/// Условие. суммарный урон цели находится в диапазоне [Min, Max].
/// </summary>
public sealed partial class TotalDamageEntityConditionSystem : EntityConditionSystem<DamageableComponent, TotalDamageCondition>
{
    [Dependency] private DamageableSystem _damageable = default!;

    protected override void Condition(Entity<DamageableComponent> entity, ref EntityConditionEvent<TotalDamageCondition> args)
    {
#pragma warning disable CS0618 // Пользуемся устаревшим методом за неимением альтернатив.
        var value = _damageable.GetTotalDamage(entity.AsNullable());
#pragma warning restore CS0618
        args.Result = value >= args.Condition.Min && value <= args.Condition.Max;
    }
}

public sealed partial class TotalDamageCondition : EntityConditionBase<TotalDamageCondition>
{
    [DataField]
    public FixedPoint2 Min = FixedPoint2.Zero;

    [DataField]
    public FixedPoint2 Max = FixedPoint2.MaxValue;

    public override string EntityConditionGuidebookText(IPrototypeManager prototype) =>
        Loc.GetString("entity-condition-guidebook-total-damage",
            ("min", Min.Float()),
            ("max", Max == FixedPoint2.MaxValue ? int.MaxValue : Max.Float()));
}

/// <summary>
/// Условие. урон указанного типа находится в диапазоне [Min, Max].
/// </summary>
public sealed partial class DamageTypeEntityConditionSystem : EntityConditionSystem<DamageableComponent, DamageTypeCondition>
{
    [Dependency] private DamageableSystem _damageable = default!;

    protected override void Condition(Entity<DamageableComponent> entity, ref EntityConditionEvent<DamageTypeCondition> args)
    {
#pragma warning disable CS0618 // Пользуемся устаревшим методом за неимением альтернатив.
        var value = _damageable.GetAllDamage(entity.AsNullable()).DamageDict.GetValueOrDefault(args.Condition.DamageType);
#pragma warning restore CS0618
        args.Result = value >= args.Condition.Min && value <= args.Condition.Max;
    }
}

public sealed partial class DamageTypeCondition : EntityConditionBase<DamageTypeCondition>
{
    [DataField]
    public FixedPoint2 Min = FixedPoint2.Zero;

    [DataField]
    public FixedPoint2 Max = FixedPoint2.MaxValue;

    [DataField(required: true)]
    public ProtoId<DamageTypePrototype> DamageType;

    public override string EntityConditionGuidebookText(IPrototypeManager prototype) =>
        Loc.GetString("entity-condition-guidebook-type-damage",
            ("min", Min.Float()),
            ("max", Max == FixedPoint2.MaxValue ? int.MaxValue : Max.Float()),
            ("type", prototype.Index(DamageType).LocalizedName));
}
