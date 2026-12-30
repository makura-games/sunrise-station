using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Soul;

/// <summary>Настройки переноса разума и поглощения исходного тела после успешного переноса.</summary>
[DataDefinition]
public sealed partial class SoulConsumptionSettings
{
    /// <summary>Удаляет источник души после захвата.</summary>
    [DataField]
    public bool DeleteTarget;

    /// <summary>Сбрасывает экипировку и предметы в руках перед удалением тела. Иначе они удаляются вместе с ним.</summary>
    [DataField]
    public bool DropEquipment;

    /// <summary>Останки, которые появляются на месте поглощённого тела.</summary>
    [DataField]
    public EntProtoId? BodyRemainsPrototype;

    /// <summary>Размещает останки у сосуда вместо положения исходного тела.</summary>
    [DataField]
    public bool RemainsAtVessel;

    /// <summary>При false позволяет поглотить тело без разума, сохранив сосуд пустым.</summary>
    [DataField]
    public bool RequireMind = true;

    /// <summary>
    /// Для отключённого игрока запускает гостроль вместо переноса его разума.
    /// Требует <see cref="DeleteTarget"/>, а также SoulVessel и ToggleableGhostRole на сосуде.
    /// </summary>
    [DataField]
    public bool SearchForOfflineSoul;

    /// <summary>
    /// Сколько ждать отключившегося игрока с момента обрыва связи, прежде чем искать ему замену.
    /// До истечения срока в сосуд попадает его собственный разум, и игрок может в него вернуться.
    /// </summary>
    [DataField]
    public TimeSpan OfflineGracePeriod = TimeSpan.FromMinutes(1);

    /// <summary>Переносит разум, даже если игрок сейчас управляет призраком и может вернуться в тело.</summary>
    [DataField]
    public bool GhostCheckOverride;
}
