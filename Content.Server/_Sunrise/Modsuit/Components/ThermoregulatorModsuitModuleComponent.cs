using Content.Server._Sunrise.Modsuit.Systems;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._Sunrise.Modsuit.Components;

/// <summary>
/// Модуль, который удерживает температуру тела владельца около заданной.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
[Access(typeof(ThermoregulatorModsuitModuleSystem))]
public sealed partial class ThermoregulatorModsuitModuleComponent : Component
{
    /// <summary>
    /// Температура, к которой модуль приводит тело, в кельвинах.
    /// </summary>
    [DataField]
    public float TargetTemperature = 310.15f;

    /// <summary>
    /// Наибольшее изменение температуры за один шаг в кельвинах.
    /// </summary>
    [DataField]
    public float MaxStep = 5f;

    /// <summary>
    /// Время между шагами.
    /// </summary>
    [DataField]
    public TimeSpan UpdateInterval = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Время следующего шага.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextUpdate;
}
