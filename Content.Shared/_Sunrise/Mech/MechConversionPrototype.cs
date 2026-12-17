using Content.Shared.Damage.Prototypes;
using Content.Shared.Whitelist;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Mech;

/// <summary>Допуск пилотов, защита, оснащение и ремонт обращённой модели меха.</summary>
[Prototype]
public sealed partial class MechConversionPrototype : IPrototype
{
    [IdDataField] public string ID { get; private set; } = default!;
    [DataField] public EntityWhitelist? OperatorWhitelist;
    [DataField] public EntityWhitelist? Blacklist;
    [DataField] public LocId? ProtectionPopup;
    [DataField] public ComponentRegistry Components = new();
    [DataField] public ProtoId<DamageModifierSetPrototype>? DamageModifierSet;
    [DataField] public LocId? ExamineText;
    [DataField] public float RepairFraction = 0.5f;
    [DataField] public EntProtoId PilotSleepEffect = "StatusEffectForcedSleeping";
    [DataField] public TimeSpan PilotSleep;

    /// <summary>Особые длительности сна для моделей и их вариантов, в порядке приоритета.</summary>
    [DataField] public Dictionary<EntProtoId, TimeSpan> PilotSleepByModel = new();

    [DataField] public bool ClearAccess = true;
    [DataField] public bool UnlockEquipment = true;
    [DataField] public bool Emag = true;
}

/// <summary>Профиль обращения меха для последующих проверок доступа и сопротивлений.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ConvertedMechComponent : Component
{
    [DataField(required: true), AutoNetworkedField] public ProtoId<MechConversionPrototype> Profile;
}
