using Content.Shared.Whitelist;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>
/// Расширение <see cref="Content.Shared.Lathe.LatheComponent"/> для заводной мастерской:
/// доступ культистов, валюта ClockworkPower и визуальные состояния.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class ClockworkWorkshopComponent : Component
{
    /// <summary>
    /// Запас энергии ClockworkPower для клиентской проверки доступности рецептов.
    /// </summary>
    [DataField, AutoNetworkedField]
    public int CachedAvailablePower;

    /// <summary>
    /// Список допуска к открытию мастерской и загрузке материалов.
    /// </summary>
    [DataField]
    public EntityWhitelist? Whitelist;

    /// <summary>
    /// Длительность анимации загрузки латуни (<c>workshop_b</c>).
    /// </summary>
    [DataField]
    public TimeSpan InsertingVisualDuration = TimeSpan.FromSeconds(1.5);

    /// <summary>
    /// Срок окончания анимации загрузки латуни.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan? InsertingUntil;
}

[Serializable, NetSerializable]
public enum ClockworkWorkshopLayers : byte
{
    Base,
}

[Serializable, NetSerializable]
public enum ClockworkWorkshopVisuals : byte
{
    State,
}

[Serializable, NetSerializable]
public enum ClockworkWorkshopVisualState : byte
{
    Off,
    Idle,
    Working,
    Inserting,
}

/// <summary>
/// Широковещательное событие изменения <c>ClockworkPower</c> культа,
/// позволяющее открытым мастерским сразу обновить кеш энергии и интерфейс.
/// </summary>
[ByRefEvent]
public readonly record struct ClockworkPowerChangedEvent(int AvailablePower);
