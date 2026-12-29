using Content.Shared._Sunrise.Combat.MartialArts.Conditions;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom.Prototype.Array;

namespace Content.Shared._Sunrise.Combat.MartialArts.Prototypes;

[Prototype("sunriseMartialArt")]
public sealed partial class MartialArtPrototype : IPrototype, IInheritingPrototype
{
    [IdDataField] public string ID { get; private set; } = default!;
    [ParentDataField(typeof(AbstractPrototypeIdArraySerializer<MartialArtPrototype>))]
    public string[]? Parents { get; private set; }
    [NeverPushInheritance, AbstractDataField] public bool Abstract { get; private set; }

    [DataField(required: true)] public ProtoId<MartialRulesPrototype> Rules;
    [DataField(required: true)] public LocId Name;
    [DataField] public string? ExclusiveGroup;
    [DataField] public float? ComboWindow;
    [DataField] public int? HistorySize;
    [DataField] public MartialConsume? Consume;
    [DataField] public MartialReset[]? ResetOn;
    [DataField] public ProtoId<MartialMovePrototype>[] Moves = [];
    [DataField] public ProtoId<MartialPassivePrototype>[] Passives = [];
    [DataField] public MartialLearnCondition[] LearnConditions = [];
}
