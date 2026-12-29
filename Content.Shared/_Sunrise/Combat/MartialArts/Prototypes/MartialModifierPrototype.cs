using Content.Shared._Sunrise.Combat.MartialArts.Modifiers;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom.Prototype.Array;

namespace Content.Shared._Sunrise.Combat.MartialArts.Prototypes;

[Prototype("sunriseMartialModifier")]
public sealed partial class MartialModifierPrototype : IPrototype, IInheritingPrototype
{
    [IdDataField] public string ID { get; private set; } = default!;
    [ParentDataField(typeof(AbstractPrototypeIdArraySerializer<MartialModifierPrototype>))]
    public string[]? Parents { get; private set; }
    [NeverPushInheritance, AbstractDataField] public bool Abstract { get; private set; }

    [DataField(required: true)] public MartialStat Stat;
    [DataField(required: true)] public MartialOperation Operation;
    [DataField(required: true)] public MartialValue Value = default!;
    [DataField(required: true)] public float Duration;
    [DataField] public MartialStacking Stacking;
    [DataField] public int MaxStacks = 1;
    [DataField] public MartialExpiry Expiry;
    [DataField] public MartialScope Scope;
}
