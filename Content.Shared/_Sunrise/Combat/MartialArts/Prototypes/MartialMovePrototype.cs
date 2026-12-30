using Content.Shared._Sunrise.Combat.MartialArts.Conditions;
using Content.Shared._Sunrise.Combat.MartialArts.Effects;
using Content.Shared._Sunrise.Combat.MartialArts.Modifiers;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom.Prototype.Array;

namespace Content.Shared._Sunrise.Combat.MartialArts.Prototypes;

[Prototype("sunriseMartialMove")]
public sealed partial class MartialMovePrototype : IPrototype, IInheritingPrototype
{
    /// <summary>Уникальный идентификатор приёма.</summary>
    [IdDataField] public string ID { get; private set; } = default!;
    /// <summary>Идентификаторы родительских приёмов для наследования.</summary>
    [ParentDataField(typeof(AbstractPrototypeIdArraySerializer<MartialMovePrototype>))]
    public string[]? Parents { get; private set; }
    /// <summary>Определяет, что прототип служит только шаблоном для наследования.</summary>
    [NeverPushInheritance, AbstractDataField] public bool Abstract { get; private set; }

    /// <summary>Последовательность действий, распознаваемая как приём; заданный список заменяет унаследованный.</summary>
    [DataField(required: true)] public MartialStep[] Sequence = default!;
    /// <summary>Приоритет выбора при совпадении последовательностей.</summary>
    [DataField] public int Priority;
    /// <summary>Сразу выбрать приём или дать время на продолжение серии.</summary>
    [DataField] public MartialMatchMode MatchMode;
    /// <summary>Время ожидания следующего шага в секундах для WaitForLonger.</summary>
    [DataField] public float WaitTime;
    /// <summary>Запрещает выполнение приёма при ограниченном знании боевого искусства.</summary>
    [DataField] public bool FullOnly;
    /// <summary>Максимальный промежуток между действиями последовательности, в секундах.</summary>
    [DataField] public float? MaxGap;
    /// <summary>Максимальная длительность всей последовательности, в секундах.</summary>
    [DataField] public float? MaxDuration;
    /// <summary>Время до повторного выполнения приёма, в секундах.</summary>
    [DataField] public float Cooldown;
    /// <summary>Общий ключ отката для нескольких приёмов одного персонажа.</summary>
    [DataField] public string? CooldownGroup;
    /// <summary>Длительность общего отката в секундах. По умолчанию совпадает с личным откатом.</summary>
    [DataField] public float? GroupCooldown;
    /// <summary>Правило расходования действий для этого приёма, если оно задано.</summary>
    [DataField] public MartialConsume? Consume;
    /// <summary>Определяет, должен ли приём применяться к той же цели или может выбрать другую.</summary>
    [DataField] public MartialTargetPolicy TargetPolicy;
    /// <summary>Дополнительные условия выполнения; заданный список заменяет унаследованный.</summary>
    [DataField] public MartialCondition[] Conditions = [];
    /// <summary>Сила приёма, вычисляемая один раз перед событием выполнения. По умолчанию равна единице.</summary>
    [DataField] public MartialValue? Power;
    /// <summary>Стоимость в выносливости исполнителя, рассчитанная и списываемая один раз перед эффектами.</summary>
    [DataField] public MartialValue? StaminaCost;
    /// <summary>Эффекты, применяемые при выполнении приёма; заданный список заменяет унаследованный.</summary>
    [DataField(required: true)] public MartialEffect[] Effects = default!;
}
