using Content.Shared._Sunrise.Combat.MartialArts.Modifiers;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom.Prototype.Array;

namespace Content.Shared._Sunrise.Combat.MartialArts.Prototypes;

[Prototype("sunriseMartialRules")]
public sealed partial class MartialRulesPrototype : IPrototype, IInheritingPrototype
{
    /// <summary>Уникальный идентификатор набора правил.</summary>
    [IdDataField] public string ID { get; private set; } = default!;
    /// <summary>Идентификаторы родительских наборов правил для наследования.</summary>
    [ParentDataField(typeof(AbstractPrototypeIdArraySerializer<MartialRulesPrototype>))]
    public string[]? Parents { get; private set; }
    /// <summary>Определяет, что прототип служит только шаблоном для наследования.</summary>
    [NeverPushInheritance, AbstractDataField] public bool Abstract { get; private set; }

    /// <summary>Скорость относительно карты, выше которой начинается движение в м/с.</summary>
    [DataField] public float StationaryThreshold = 0.01f;
    /// <summary>Максимальное время между действиями комбинации, в секундах.</summary>
    [DataField(required: true)] public float ComboWindow;
    /// <summary>Максимальное количество действий, сохраняемых в истории комбинации.</summary>
    [DataField(required: true)] public int HistorySize;
    /// <summary>Группа, в которой боевые искусства считаются взаимоисключающими.</summary>
    [DataField(required: true)] public string ExclusiveGroup = default!;
    /// <summary>События, при которых очищается история комбинации; заданный список заменяет унаследованный.</summary>
    [DataField] public MartialReset[] ResetOn = [];
    /// <summary>Правило расходования действий комбинации.</summary>
    [DataField] public MartialConsume Consume;
    /// <summary>Минимальные и максимальные пределы для статов боевого искусства.</summary>
    [DataField] public Dictionary<MartialStat, MartialLimit> Limits = [];
}
