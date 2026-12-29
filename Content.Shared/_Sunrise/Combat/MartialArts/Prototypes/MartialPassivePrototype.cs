using Content.Shared._Sunrise.Combat.MartialArts.Conditions;
using Content.Shared._Sunrise.Combat.MartialArts.Effects;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom.Prototype.Array;

namespace Content.Shared._Sunrise.Combat.MartialArts.Prototypes;

[Prototype("sunriseMartialPassive")]
public sealed partial class MartialPassivePrototype : IPrototype, IInheritingPrototype
{
    /// <summary>Уникальный идентификатор пассивной способности.</summary>
    [IdDataField] public string ID { get; private set; } = default!;
    /// <summary>Идентификаторы родительских способностей для наследования.</summary>
    [ParentDataField(typeof(AbstractPrototypeIdArraySerializer<MartialPassivePrototype>))]
    public string[]? Parents { get; private set; }
    /// <summary>Определяет, что прототип служит только шаблоном для наследования.</summary>
    [NeverPushInheritance, AbstractDataField] public bool Abstract { get; private set; }

    /// <summary>События, запускающие способность; заданный список заменяет унаследованный.</summary>
    [DataField(required: true)] public MartialTrigger[] Trigger = default!;
    /// <summary>Вероятность срабатывания от 0 до 1.</summary>
    [DataField] public float Chance = 1f;
    /// <summary>Время до следующего срабатывания, в секундах.</summary>
    [DataField] public float Cooldown;
    /// <summary>Запрещает способность при ограниченном знании боевого искусства.</summary>
    [DataField] public bool FullOnly;
    /// <summary>Определяет, применяется ли способность до или после основного действия.</summary>
    [DataField] public MartialPhase Phase;
    /// <summary>Условия срабатывания; заданный список заменяет унаследованный.</summary>
    [DataField] public MartialCondition[] Conditions = [];
    /// <summary>Эффекты способности; заданный список заменяет унаследованный.</summary>
    [DataField(required: true)] public MartialEffect[] Effects = default!;
}
