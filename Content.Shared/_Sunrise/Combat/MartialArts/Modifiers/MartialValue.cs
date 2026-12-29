namespace Content.Shared._Sunrise.Combat.MartialArts.Modifiers;

public enum MartialStat : byte { AttackRate, Damage, MovementSpeed, ExtraDamage, ExtraAttackRate }
public enum MartialOperation : byte { Add, Multiply, Set }
public enum MartialStacking : byte { Replace, Strongest, Refresh, Add, Multiply }
public enum MartialExpiry : byte { Shared, Independent }
public enum MartialScope : byte { User, Pair }
public enum MartialSource : byte { UserSpeed, MassRatio, Stacks }

[DataDefinition]
public sealed partial class MartialLimit
{
    [DataField(required: true)] public float Min;
    [DataField(required: true)] public float Max;
}

[DataDefinition]
public sealed partial class MartialValue
{
    [DataField] public float? Constant;
    [DataField] public MartialSource? Source;
    [DataField] public float Exponent = 1f;
    [DataField] public float? Min;
    [DataField] public float? Max;
}
