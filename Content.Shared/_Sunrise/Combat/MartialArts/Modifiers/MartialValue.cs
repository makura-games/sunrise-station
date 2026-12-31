using Content.Shared._Sunrise.Combat.MartialArts.Conditions;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Combat.MartialArts.Modifiers;

public enum MartialStat : byte { AttackRate, Damage, MovementSpeed, ExtraDamage, ExtraAttackRate, IncomingDamage }
public enum MartialOperation : byte { Add, Multiply, Set }
public enum MartialStacking : byte { Refresh, Independent, Stack, Replace, Strongest, Add, Multiply }
public enum MartialExpiry : byte { Shared, Independent }
public enum MartialScope : byte { User, Pair }
public enum MartialSource : byte
{
    UserSpeed, TargetSpeed, MassRatio, Stacks, Advantage, CritThreshold, DeathThreshold,
    Counter, RandomRange, RemainingStatus, BaseDamage, Power,
}

public enum MartialArithmetic : byte { Add, Subtract, Multiply, Divide }

[DataDefinition]
public sealed partial class MartialLimit
{
    /// <summary>Нижняя граница диапазона.</summary>
    [DataField(required: true)] public float Min;
    /// <summary>Верхняя граница диапазона.</summary>
    [DataField(required: true)] public float Max;
}

[DataDefinition]
public sealed partial class MartialValue
{
    /// <summary>Постоянное основание формулы. Исключает выбор источника.</summary>
    [DataField] public float? Constant;
    /// <summary>Источник основания формулы вместо константы.</summary>
    [DataField] public MartialSource? Source;
    /// <summary>Владелец счётчика, порога или статуса.</summary>
    [DataField] public MartialSubject Subject = MartialSubject.User;
    /// <summary>Имя счётчика на теле участника.</summary>
    [DataField] public string? Counter;
    /// <summary>Область счётчика. Pair учитывает второго участника действия.</summary>
    [DataField] public MartialScope? Scope;
    /// <summary>Границы случайного значения до преобразований.</summary>
    [DataField] public MartialLimit? Range;
    /// <summary>Прототип статуса для получения оставшегося времени в секундах.</summary>
    [DataField] public EntProtoId? Status;
    /// <summary>Арифметическая операция над источником и вторым операндом до возведения в степень.</summary>
    [DataField] public MartialArithmetic? Operation;
    /// <summary>Второй операнд операции, заданный числом или вложенной формулой.</summary>
    [DataField] public MartialValue? Operand;
    /// <summary>Степень основания перед умножением на scale.</summary>
    [DataField] public float Exponent = 1f;
    /// <summary>Множитель после возведения в степень.</summary>
    [DataField] public float Scale = 1f;
    /// <summary>Смещение после масштабирования, до ограничения результата.</summary>
    [DataField] public float Offset;
    /// <summary>Нижняя граница результата после всех операций.</summary>
    [DataField] public float? Min;
    /// <summary>Верхняя граница результата после всех операций.</summary>
    [DataField] public float? Max;
}
