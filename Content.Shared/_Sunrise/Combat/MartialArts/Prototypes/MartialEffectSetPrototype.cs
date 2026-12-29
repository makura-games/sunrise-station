using Content.Shared._Sunrise.Combat.MartialArts.Conditions;
using Content.Shared._Sunrise.Combat.MartialArts.Effects;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom.Prototype.Array;

namespace Content.Shared._Sunrise.Combat.MartialArts.Prototypes;

[Prototype("sunriseMartialEffectSet")]
public sealed partial class MartialEffectSetPrototype : IPrototype, IInheritingPrototype
{
    /// <summary>Уникальный идентификатор набора эффектов.</summary>
    [IdDataField] public string ID { get; private set; } = default!;
    /// <summary>Идентификаторы родительских наборов эффектов для наследования.</summary>
    [ParentDataField(typeof(AbstractPrototypeIdArraySerializer<MartialEffectSetPrototype>))]
    public string[]? Parents { get; private set; }
    /// <summary>Определяет, что прототип служит только шаблоном для наследования.</summary>
    [NeverPushInheritance, AbstractDataField] public bool Abstract { get; private set; }

    /// <summary>Условия применения набора; заданный список заменяет унаследованный.</summary>
    [DataField] public MartialCondition[] Conditions = [];
    /// <summary>Эффекты, применяемые набором; заданный список заменяет унаследованный.</summary>
    [DataField(required: true)] public MartialEffect[] Effects = default!;
}
