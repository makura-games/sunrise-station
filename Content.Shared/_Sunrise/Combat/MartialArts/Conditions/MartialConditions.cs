namespace Content.Shared._Sunrise.Combat.MartialArts.Conditions;

public enum MartialInput : byte { Harm, Disarm, Grab, GrabRepeat, Hug, SelfDisarm, WeaponHit, Miss }
public enum MartialSubject : byte { Target, User }
public enum MartialSample : byte { Current, Snapshot }
public enum MartialLearnCondition : byte { Standing, FreeHand, OutOfCombat }
public enum MartialConditionKind : byte { Standing, Down, Alive, Holding, DifferentEntities, Unarmed }

[DataDefinition]
public sealed partial class MartialStep
{
    [DataField(required: true)] public MartialInput Kind;
    [DataField] public SunriseGrabStage? MinStage;
    [DataField] public SunriseGrabStage? MaxStage;
    [DataField] public bool? StageChanged;
    [DataField] public float? MinGap;
    [DataField] public float? MaxGap;
    [DataField] public bool RequireDamage;
}

[DataDefinition]
public sealed partial class MartialCondition
{
    [DataField(required: true)] public MartialConditionKind Kind;
    [DataField] public MartialSubject Subject;
    [DataField] public MartialSample Sample;
    [DataField] public bool Invert;
}
