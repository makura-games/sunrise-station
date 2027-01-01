using Content.Shared.EntityConditions;
using Content.Shared.EntityEffects;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom.Prototype.Array;

namespace Content.Shared._Sunrise.Combat.MartialArts.Prototypes;

[Prototype("sunriseMartialMove")]
public sealed partial class MartialMovePrototype : IPrototype, IInheritingPrototype
{
    /// <summary>Уникальный идентификатор приёма.</summary>
    [IdDataField]
    public string ID { get; private set; } = default!;
    /// <summary>Идентификаторы родительских приёмов для наследования.</summary>
    [ParentDataField(typeof(AbstractPrototypeIdArraySerializer<MartialMovePrototype>))]
    public string[]? Parents { get; private set; }
    /// <summary>Определяет, что прототип служит только шаблоном для наследования.</summary>
    [NeverPushInheritance, AbstractDataField]
    public bool Abstract { get; private set; }

    /// <summary>Последовательность действий, распознаваемая как приём; заданный список заменяет унаследованный.</summary>
    [DataField(required: true)]
    public MartialStep[] Sequence = default!;
    /// <summary>Приоритет выбора при совпадении последовательностей.</summary>
    [DataField]
    public int Priority;
    /// <summary>Запрещает выполнение приёма при ограниченном знании боевого искусства.</summary>
    [DataField]
    public bool FullOnly;
    /// <summary>Максимальный промежуток между действиями последовательности, в секундах.</summary>
    [DataField]
    public float? MaxGap;
    /// <summary>Максимальная длительность всей последовательности, в секундах.</summary>
    [DataField]
    public float? MaxDuration;
    /// <summary>Время до повторного выполнения приёма, в секундах.</summary>
    [DataField]
    public float Cooldown;
    /// <summary>Правило расходования действий для этого приёма, если оно задано.</summary>
    [DataField]
    public MartialConsume? Consume;
    /// <summary>Определяет, должен ли приём применяться к той же цели или может выбрать другую.</summary>
    [DataField]
    public MartialTargetPolicy TargetPolicy;
    /// <summary>Условия на цели последнего шага. Если цели нет, проверяется исполнитель.</summary>
    [DataField]
    public EntityCondition[] Conditions = [];
    /// <summary>Дополнительные условия, проверяемые на исполнителе.</summary>
    [DataField]
    public EntityCondition[] UserConditions = [];
    /// <summary>Разрешает приём по мёртвой цели.</summary>
    [DataField]
    public bool AllowDead;
    /// <summary>Поза исполнителя перед завершающим действием.</summary>
    [DataField] public bool? UserDown;
    /// <summary>Поза противника перед завершающим действием.</summary>
    [DataField] public bool? TargetDown;
    /// <summary>Минимальная скорость исполнителя в тайлах в секунду.</summary>
    [DataField] public float MinSpeed;
    /// <summary>Требуемая готовность внезапной атаки.</summary>
    [DataField] public bool? Surprise;
    /// <summary>Нужен собственный удушающий захват живой истощённой цели.</summary>
    [DataField] public bool RequireExhaustedHold;
    /// <summary>Эффекты для цели последнего шага или самого исполнителя, если цели нет.</summary>
    [DataField(required: true)]
    public EntityEffect[] Effects = default!;

    // Оставляем запас для сложения с текущим игровым временем.
    internal static bool ValidTime(float seconds) =>
        float.IsFinite(seconds) && seconds >= 0 && seconds <= TimeSpan.MaxValue.TotalSeconds / 2;

    /// <summary>Проверяет поля приёма до разрешения ссылок на другие прототипы.</summary>
    public IEnumerable<string> Validate()
    {
        if (Effects.Length == 0)
            yield return $"{ID}.Effects cannot be empty";

        if (Sequence.Length == 0)
            yield return $"{ID}.Sequence.Length = 0, expected at least one step";
        if (!Enum.IsDefined(TargetPolicy))
            yield return $"{ID}.TargetPolicy = {TargetPolicy}";
        if (Consume is { } consume && !Enum.IsDefined(consume))
            yield return $"{ID}.Consume = {consume}";
        if (!float.IsFinite(MinSpeed) || MinSpeed < 0)
            yield return $"{ID}.MinSpeed = {MinSpeed}";
        if (!ValidTime(Cooldown))
            yield return $"{ID}.Cooldown = {Cooldown}";
        if (MaxGap is { } maxGap && !ValidTime(maxGap))
            yield return $"{ID}.MaxGap = {MaxGap}";
        if (MaxDuration is { } maxDuration && !ValidTime(maxDuration))
            yield return $"{ID}.MaxDuration = {MaxDuration}";
        for (var i = 0; i < Sequence.Length; i++)
        {
            foreach (var error in Sequence[i].Validate(ID, i))
                yield return error;
        }
    }
}
