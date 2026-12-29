using Content.Shared._Sunrise.Combat.MartialArts.Conditions;
using Content.Shared._Sunrise.Combat.MartialArts.Effects;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom.Prototype.Array;

namespace Content.Shared._Sunrise.Combat.MartialArts.Prototypes;

[Prototype("sunriseMartialEffectSet")]
public sealed partial class MartialEffectSetPrototype : IPrototype, IInheritingPrototype
{
    [IdDataField] public string ID { get; private set; } = default!;
    [ParentDataField(typeof(AbstractPrototypeIdArraySerializer<MartialEffectSetPrototype>))]
    public string[]? Parents { get; private set; }
    [NeverPushInheritance, AbstractDataField] public bool Abstract { get; private set; }

    [DataField] public MartialCondition[] Conditions = [];
    [DataField(required: true)] public MartialEffect[] Effects = default!;
}
