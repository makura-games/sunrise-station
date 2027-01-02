using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.EntityEffects;
using Content.Shared.FixedPoint;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.EntityEffects.Effects.Damage;

/// <summary>Распределяет заданный объём лечения по типам урона в порядке списка.</summary>
/// <inheritdoc cref="EntityEffectSystem{T,TEffect}"/>
public sealed partial class SunrisePriorityHealingEntityEffectSystem : EntityEffectSystem<DamageableComponent, SunrisePriorityHealing>
{
    [Dependency] private DamageableSystem _damage = default!;

    protected override void Effect(Entity<DamageableComponent> entity,
        ref EntityEffectEvent<SunrisePriorityHealing> args)
    {
        var effect = args.Effect;
        var remaining = effect.Amount * args.Scale;
        if (remaining <= FixedPoint2.Zero)
            return;

        var current = _damage.GetPositiveDamage(entity);
        var healing = new DamageSpecifier();
        IEnumerable<ProtoId<DamageTypePrototype>> types = effect.PreserveDamageOrder || effect.Types == null
            ? (IEnumerable<ProtoId<DamageTypePrototype>>)current.DamageDict.Keys
            : effect.Types;
        foreach (var type in types)
        {
            if (effect.Types != null && !effect.Types.Contains(type))
                continue;
            var available = current.DamageDict.GetValueOrDefault(type) + healing.DamageDict.GetValueOrDefault(type);
            var amount = FixedPoint2.Min(remaining, available);
            if (amount <= FixedPoint2.Zero)
                continue;
            healing.DamageDict[type] = healing.DamageDict.GetValueOrDefault(type) - amount;
            remaining -= amount;
            if (remaining <= FixedPoint2.Zero)
                break;
        }

        if (!healing.Empty)
            _damage.TryChangeDamage(entity.AsNullable(),
                healing,
                ignoreResistances: true,
                interruptsDoAfters: false,
                ignoreVariance: true,
                origin: args.User,
                ignoreGlobalModifiers: effect.IgnoreGlobalModifiers);
    }
}

/// <inheritdoc cref="EntityEffect"/>
public sealed partial class SunrisePriorityHealing : EntityEffectBase<SunrisePriorityHealing>
{
    [DataField(required: true)]
    public FixedPoint2 Amount;

    /// <summary>null допускает все имеющиеся типы урона.</summary>
    [DataField]
    public List<ProtoId<DamageTypePrototype>>? Types;

    /// <summary>Сохраняет порядок типов в текущем уроне; Types в этом режиме служит фильтром.</summary>
    [DataField]
    public bool PreserveDamageOrder;

    [DataField]
    public bool IgnoreGlobalModifiers;

}
