using Content.Shared._Sunrise.Combat.MartialArts.Conditions;
using Content.Shared._Sunrise.Combat.MartialArts.Effects;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom.Prototype.Array;

namespace Content.Shared._Sunrise.Combat.MartialArts.Prototypes;

[Prototype("sunriseMartialPassive")]
public sealed partial class MartialPassivePrototype : IPrototype, IInheritingPrototype
{
    [IdDataField] public string ID { get; private set; } = default!;
    [ParentDataField(typeof(AbstractPrototypeIdArraySerializer<MartialPassivePrototype>))]
    public string[]? Parents { get; private set; }
    [NeverPushInheritance, AbstractDataField] public bool Abstract { get; private set; }

    [DataField(required: true)] public MartialTrigger[] Trigger = default!;
    [DataField] public float Chance = 1f;
    [DataField] public float Cooldown;
    [DataField] public bool FullOnly;
    [DataField] public MartialPhase Phase;
    [DataField] public MartialCondition[] Conditions = [];
    [DataField(required: true)] public MartialEffect[] Effects = default!;
}
