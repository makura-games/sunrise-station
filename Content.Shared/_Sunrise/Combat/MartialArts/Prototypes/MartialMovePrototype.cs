using Content.Shared._Sunrise.Combat.MartialArts.Conditions;
using Content.Shared._Sunrise.Combat.MartialArts.Effects;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom.Prototype.Array;

namespace Content.Shared._Sunrise.Combat.MartialArts.Prototypes;

[Prototype("sunriseMartialMove")]
public sealed partial class MartialMovePrototype : IPrototype, IInheritingPrototype
{
    [IdDataField] public string ID { get; private set; } = default!;
    [ParentDataField(typeof(AbstractPrototypeIdArraySerializer<MartialMovePrototype>))]
    public string[]? Parents { get; private set; }
    [NeverPushInheritance, AbstractDataField] public bool Abstract { get; private set; }

    [DataField(required: true)] public MartialStep[] Sequence = default!;
    [DataField] public int Priority;
    [DataField] public bool FullOnly;
    [DataField] public float? MaxGap;
    [DataField] public float? MaxDuration;
    [DataField] public float Cooldown;
    [DataField] public MartialConsume? Consume;
    [DataField] public MartialTargetPolicy TargetPolicy;
    [DataField] public MartialCondition[] Conditions = [];
    [DataField(required: true)] public MartialEffect[] Effects = default!;
}
