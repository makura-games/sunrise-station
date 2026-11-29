using Content.Shared.Materials;
using Content.Shared.Stacks;
using Content.Shared.Whitelist;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>
/// Расширение <see cref="Content.Shared.Lathe.LatheComponent"/> для заводной мастерской:
/// доступ культистов, валюта ClockworkPower, превращение стопок в латунь и визуальные состояния.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class ClockworkWorkshopComponent : Component
{
    /// <summary>
    /// Кеш доступной ClockworkPower для клиентских проверок <see cref="Content.Shared.Lathe.SharedLatheSystem.CanProduce"/>.
    /// </summary>
    [DataField, AutoNetworkedField]
    public int CachedAvailablePower;

    /// <summary>
    /// Список допуска к открытию мастерской и загрузке материалов.
    /// </summary>
    [DataField]
    public EntityWhitelist? Whitelist;

    /// <summary>
    /// Материал, получаемый из стопок, отличных от латуни.
    /// </summary>
    [DataField]
    public ProtoId<MaterialPrototype> ConversionTargetMaterial = "Brass";

    /// <summary>
    /// Коэффициенты конверсии: StackTypeId и число единиц стопки на один лист.
    /// </summary>
    [DataField]
    public Dictionary<ProtoId<StackPrototype>, int> ConversionRatios = new();

    /// <summary>
    /// Единицы материала за один преобразованный лист.
    /// </summary>
    [DataField]
    public int UnitsPerSheet = 100;

    /// <summary>
    /// Длительность анимации загрузки (<c>workshop_b</c>) после ручного преобразования стопки.
    /// </summary>
    [DataField]
    public TimeSpan InsertingVisualDuration = TimeSpan.FromSeconds(1.5);

    /// <summary>
    /// Срок окончания анимации загрузки после ручного преобразования.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan? InsertingUntil;

    /// <summary>
    /// Звук превращения стопок в латунь.
    /// </summary>
    [DataField]
    public SoundSpecifier? ConvertSound;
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
