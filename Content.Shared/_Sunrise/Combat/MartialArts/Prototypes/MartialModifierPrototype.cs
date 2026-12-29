using Content.Shared._Sunrise.Combat.MartialArts.Modifiers;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom.Prototype.Array;

namespace Content.Shared._Sunrise.Combat.MartialArts.Prototypes;

[Prototype("sunriseMartialModifier")]
public sealed partial class MartialModifierPrototype : IPrototype, IInheritingPrototype
{
    /// <summary>Уникальный идентификатор модификатора.</summary>
    [IdDataField] public string ID { get; private set; } = default!;
    /// <summary>Идентификаторы родительских модификаторов для наследования.</summary>
    [ParentDataField(typeof(AbstractPrototypeIdArraySerializer<MartialModifierPrototype>))]
    public string[]? Parents { get; private set; }
    /// <summary>Определяет, что прототип служит только шаблоном для наследования.</summary>
    [NeverPushInheritance, AbstractDataField] public bool Abstract { get; private set; }

    /// <summary>Стат, на который действует модификатор.</summary>
    [DataField(required: true)] public MartialStat Stat;
    /// <summary>Операция, применяемая к значению стата.</summary>
    [DataField(required: true)] public MartialOperation Operation;
    /// <summary>Постоянное значение или формула модификатора.</summary>
    [DataField(required: true)] public MartialValue Value = default!;
    /// <summary>Длительность модификатора, в секундах.</summary>
    [DataField(required: true)] public float Duration;
    /// <summary>Способ объединения повторных наложений.</summary>
    [DataField] public MartialStacking Stacking;
    /// <summary>Максимальное число одновременно действующих наложений.</summary>
    [DataField] public int MaxStacks = 1;
    /// <summary>Определяет, общий ли срок истечения у наложений или отдельный для каждого.</summary>
    [DataField] public MartialExpiry Expiry;
    /// <summary>Определяет, действует модификатор на пользователя или на пару участников.</summary>
    [DataField] public MartialScope Scope;
}
