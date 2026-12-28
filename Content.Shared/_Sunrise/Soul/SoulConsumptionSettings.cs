using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Soul;

/// <summary>Настройки переноса разума и поглощения исходного тела после успешного переноса.</summary>
[DataDefinition]
public sealed partial class SoulConsumptionSettings
{
    [DataField]
    public bool DeleteTarget;

    [DataField]
    public bool DropEquipment;

    [DataField]
    public EntProtoId? BodyRemainsPrototype;

    /// <summary>Размещает останки у сосуда вместо положения исходного тела.</summary>
    [DataField]
    public bool RemainsAtVessel;

    /// <summary>При false позволяет поглотить тело без разума, сохранив сосуд пустым.</summary>
    [DataField]
    public bool RequireMind = true;

    /// <summary>Для отключённого игрока запускает гостроль вместо переноса его разума.</summary>
    [DataField]
    public bool SearchForOfflineSoul;

    [DataField]
    public bool GhostCheckOverride;
}
