using Content.Server._Sunrise.Modsuit.Systems;
using Robust.Shared.Map;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._Sunrise.Modsuit.Components;

/// <summary>
/// Модуль, который подбирает в своё хранилище подходящие вещи под ногами владельца, а по нажатию высыпает их.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
[Access(typeof(CollectorModsuitModuleSystem))]
public sealed partial class CollectorModsuitModuleComponent : Component
{
    /// <summary>
    /// Радиус сбора в тайлах.
    /// </summary>
    [DataField]
    public float Range = 1f;

    /// <summary>
    /// Насколько нужно отойти от высыпанной кучи, чтобы сбор продолжился.
    /// </summary>
    [DataField]
    public float DumpRadius = 2f;

    /// <summary>
    /// Время между проверками.
    /// </summary>
    [DataField]
    public TimeSpan ScanInterval = TimeSpan.FromSeconds(0.5);

    /// <summary>
    /// Время следующей проверки.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextScan;

    /// <summary>
    /// Место, куда высыпали содержимое. Пока владелец рядом, модуль ничего не подбирает.
    /// </summary>
    [ViewVariables]
    public EntityCoordinates? DumpCoordinates;
}
