using Content.Shared._Sunrise.Combat.MartialArts.Prototypes;

namespace Content.Shared._Sunrise.Combat.MartialArts.Conditions;

public enum MartialInput : byte { Harm, Disarm, Grab, GrabRepeat, Hug, SelfDisarm, WeaponHit, Miss }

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
