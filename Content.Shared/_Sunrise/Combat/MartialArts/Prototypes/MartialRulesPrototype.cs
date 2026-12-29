using Content.Shared._Sunrise.Combat.MartialArts.Modifiers;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom.Prototype.Array;

namespace Content.Shared._Sunrise.Combat.MartialArts.Prototypes;

[Prototype("sunriseMartialRules")]
public sealed partial class MartialRulesPrototype : IPrototype, IInheritingPrototype
{
    [IdDataField] public string ID { get; private set; } = default!;
    [ParentDataField(typeof(AbstractPrototypeIdArraySerializer<MartialRulesPrototype>))]
    public string[]? Parents { get; private set; }
    [NeverPushInheritance, AbstractDataField] public bool Abstract { get; private set; }

    [DataField(required: true)] public float ComboWindow;
    [DataField(required: true)] public int HistorySize;
    [DataField(required: true)] public string ExclusiveGroup = default!;
    [DataField] public MartialReset[] ResetOn = [];
    [DataField] public MartialConsume Consume;
    [DataField] public Dictionary<MartialStat, MartialLimit> Limits = [];
}
