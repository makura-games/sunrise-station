using Content.Shared._Sunrise.Combat.MartialArts.Prototypes;
using Content.Shared._Sunrise.Combat.MartialArts.Modifiers;
using Content.Shared.Tag;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Combat.MartialArts.Conditions;

public enum MartialInput : byte { Harm, Disarm, Grab, GrabRepeat, Hug, SelfDisarm, WeaponHit, Miss }
public enum MartialSubject : byte { Target, User, Weapon }
public enum MartialSample : byte { Current, Snapshot }
public enum MartialLearnCondition : byte { Standing, FreeHand, OutOfCombat }
public enum MartialConditionKind : byte
{
    Standing, Down, Alive, Holding, DifferentEntities, Unarmed, Dead, Critical,
    Stamina, FreeHands, Weapon, Equipped, GrabStage, Speed, Direction, Distance,
    Status, Tag, Territory, Counter, All, Any, Not, DealtDamage,
}

[DataDefinition]
public sealed partial class MartialStep
{
    /// <summary>Боевое действие, соответствующее шагу.</summary>
    [DataField(required: true)] public MartialInput Kind;
    /// <summary>Минимальная стадия захвата после действия.</summary>
    [DataField] public SunriseGrabStage? MinStage;
    /// <summary>Максимальная стадия захвата после действия.</summary>
    [DataField] public SunriseGrabStage? MaxStage;
    /// <summary>Требуемое изменение стадии. Без значения подходят и повторные захваты.</summary>
    [DataField] public bool? StageChanged;
    /// <summary>Минимальная пауза после предыдущего шага в секундах.</summary>
    [DataField] public float? MinGap;
    /// <summary>Максимальная пауза после предыдущего шага в секундах.</summary>
    [DataField] public float? MaxGap;
    /// <summary>Учитывать только удар, который нанёс урон.</summary>
    [DataField] public bool RequireDamage;

    /// <summary>Проверяет границы и допустимые для этого вида ввода фильтры.</summary>
    public IEnumerable<string> Validate(string id, int index)
    {
        var path = $"{id}.Step[{index}]";
        if (!Enum.IsDefined(Kind))
            yield return $"{path}.Kind = {Kind}";
        if (MinGap is { } min && !MartialMovePrototype.ValidTime(min))
            yield return $"{path}.MinGap = {min}";
        if (MaxGap is { } max && !MartialMovePrototype.ValidTime(max))
            yield return $"{path}.MaxGap = {max}";
        if (MinGap > MaxGap)
            yield return $"{path}.MinGap = {MinGap} exceeds MaxGap = {MaxGap}";
        if (MinStage > MaxStage)
            yield return $"{path}.MinStage = {MinStage} exceeds MaxStage = {MaxStage}";

        var grab = Kind is MartialInput.Grab or MartialInput.GrabRepeat;
        if (MinStage is { } lower && (!grab || !Enum.IsDefined(lower)))
            yield return $"{path}.MinStage = {lower} for {Kind}";
        if (MaxStage is { } upper && (!grab || !Enum.IsDefined(upper)))
            yield return $"{path}.MaxStage = {upper} for {Kind}";
        if (!grab && StageChanged != null)
            yield return $"{path}.StageChanged = {StageChanged} for {Kind}";
        if (RequireDamage && Kind is not (MartialInput.Harm or MartialInput.WeaponHit))
            yield return $"{path}.RequireDamage = true for {Kind}";
    }
}

[DataDefinition]
public sealed partial class MartialCondition
{
    /// <summary>Вид проверки или логической группы.</summary>
    [DataField(required: true)] public MartialConditionKind Kind;
    /// <summary>Проверяемый участник. Для группы задаётся на дочерних условиях.</summary>
    [DataField] public MartialSubject? Subject;
    /// <summary>Момент проверки. По умолчанию используется текущее состояние.</summary>
    [DataField] public MartialSample? Sample;
    /// <summary>Инвертирует результат, когда проверке доступны все нужные участники и данные.</summary>
    [DataField] public bool Invert;
    /// <summary>Включительная нижняя граница числа, расстояния в тайлах, скорости в тайлах/с, угла в градусах или времени в секундах.</summary>
    [DataField] public float? Min;
    /// <summary>Включительная верхняя граница численной проверки.</summary>
    [DataField] public float? Max;
    /// <summary>Минимальная стадия захвата второго участника.</summary>
    [DataField] public SunriseGrabStage? MinStage;
    /// <summary>Максимальная стадия захвата второго участника.</summary>
    [DataField] public SunriseGrabStage? MaxStage;
    /// <summary>Слот надетого предмета.</summary>
    [DataField] public string? Slot;
    /// <summary>Метка участника, оружия, экипировки или маркера территории.</summary>
    [DataField] public ProtoId<TagPrototype>? Tag;
    /// <summary>Радиус поиска маркера территории в тайлах.</summary>
    [DataField] public float? Radius;
    /// <summary>Прототип сущности статуса.</summary>
    [DataField] public EntProtoId? Status;
    /// <summary>Имя счётчика участника.</summary>
    [DataField] public string? Counter;
    /// <summary>Для Pair значение принадлежит владельцу и конкретному второму участнику.</summary>
    [DataField] public MartialScope? Scope;
    /// <summary>Вложенные проверки для All, Any или единственная проверка для Not.</summary>
    [DataField] public MartialCondition[] Conditions = [];

    /// <summary>По умолчанию проверяется цель, а парный счётчик читается со стороны атакующего.</summary>
    public MartialSubject EffectiveSubject => Subject ?? (Scope == MartialScope.Pair ? MartialSubject.User : MartialSubject.Target);
}
