using Content.Shared.Tag;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>
/// Заводной голем, ремонтирующий себя латунью и оставляющий останки при разрушении.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkGolemComponent : Component
{
    /// <summary>
    /// Длительность DoAfter ремонта латунью в секундах.
    /// </summary>
    [DataField]
    public float HealTime = 1f;

    /// <summary>
    /// Число листов латуни на один ремонт.
    /// </summary>
    [DataField]
    public int HealBrassCost = 2;

    /// <summary>
    /// Бюджет восстановления физического урона за один ремонт.
    /// </summary>
    [DataField]
    public float BruteHealAmount = 40f;

    /// <summary>Бюджет восстановления ожогового урона за один ремонт.</summary>
    [DataField]
    public float BurnHealAmount = 40f;

    /// <summary>
    /// Прототип останков разрушенного голема.
    /// </summary>
    [DataField]
    public EntProtoId RemainsPrototype = "SunriseClockworkGolemRemains";

    /// <summary>
    /// Тег латунных листов для ремонта.
    /// </summary>
    [DataField]
    public ProtoId<TagPrototype> BrassSheetTag = "SunriseClockworkBrassSheet";
}
