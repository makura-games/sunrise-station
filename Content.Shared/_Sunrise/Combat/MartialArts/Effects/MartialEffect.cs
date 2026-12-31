using Content.Shared._Sunrise.Combat.MartialArts.Conditions;
using Content.Shared._Sunrise.Combat.MartialArts.Modifiers;
using Content.Shared._Sunrise.Combat.MartialArts.Prototypes;
using Content.Shared.Damage.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Combat.MartialArts.Effects;

[ImplicitDataDefinitionForInheritors]
public abstract partial class MartialEffect
{
    /// <summary>Участник, к которому применяется операция.</summary>
    [DataField] public MartialSubject Subject;
    /// <summary>Отказ обязательной операции отменяет план до расходования ресурсов.</summary>
    [DataField] public bool Required = true;
    /// <summary>Условия операции; у Branch выбирают ветвь, у остальных разрешают выполнение.</summary>
    [DataField] public MartialCondition[] Conditions = [];
}

public sealed partial class MartialRunSet : MartialEffect
{
    [DataField(required: true)] public ProtoId<MartialEffectSetPrototype> Set;
}

public sealed partial class MartialApplyModifier : MartialEffect
{
    /// <summary>Прототип временного модификатора.</summary>
    [DataField(required: true)] public ProtoId<MartialModifierPrototype> Modifier;
    /// <summary>Разделяет независимые источники внутри одного приёма.</summary>
    [DataField] public string? SourceId;
}

public abstract partial class MartialStaminaEffect : MartialEffect
{
    /// <summary>Положительное количество выносливости или доля её порога.</summary>
    [DataField(required: true)] public MartialValue Amount = default!;
    /// <summary>Умножать количество на порог критической выносливости.</summary>
    [DataField] public bool FractionOfThreshold;
}

public sealed partial class MartialStaminaDamage : MartialStaminaEffect;
public sealed partial class MartialRestoreStamina : MartialStaminaEffect;
public sealed partial class MartialSpendStamina : MartialStaminaEffect;

public sealed partial class MartialKnockdown : MartialEffect
{
    [DataField(required: true)] public float Duration;
    [DataField] public bool DropItems = true;
    /// <summary>Обновить время падения вместо прибавления.</summary>
    [DataField] public bool Refresh = true;
    /// <summary>Разрешить автоматический подъём после окончания падения.</summary>
    [DataField] public bool AutoStand = true;
}

public sealed partial class MartialReleaseGrab : MartialEffect;

public sealed partial class MartialDamage : MartialEffect
{
    [DataField(required: true)] public ProtoId<DamageTypePrototype> DamageType;
    [DataField(required: true)] public MartialValue Amount = default!;
}
