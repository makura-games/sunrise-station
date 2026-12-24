using Content.Server._Sunrise.Modsuit.Systems;
using Robust.Shared.Map;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._Sunrise.Modsuit.Components;

/// <summary>
/// Модуль, который заряжает костюм от ходьбы владельца.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
[Access(typeof(KineticChargerModsuitModuleSystem))]
public sealed partial class KineticChargerModsuitModuleComponent : Component
{
    /// <summary>
    /// Заряд в джоулях за каждый пройденный тайл.
    /// </summary>
    [DataField]
    public float ChargePerTile = 0.15f;

    /// <summary>
    /// Наибольший путь за один замер. Отсекает броски и телепортации.
    /// </summary>
    [DataField]
    public float MaxDistance = 5f;

    /// <summary>
    /// Время между замерами пути.
    /// </summary>
    [DataField]
    public TimeSpan UpdateInterval = TimeSpan.FromSeconds(0.5);

    /// <summary>
    /// Время следующего замера.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextUpdate;

    /// <summary>
    /// Положение владельца при прошлом замере.
    /// </summary>
    [ViewVariables]
    public EntityCoordinates? LastCoordinates;
}
