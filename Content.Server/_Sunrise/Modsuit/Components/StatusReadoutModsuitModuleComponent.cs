using Content.Server._Sunrise.Modsuit.Systems;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._Sunrise.Modsuit.Components;

/// <summary>
/// Модуль, который показывает владельцу его собственное состояние в окне анализатора здоровья.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
[Access(typeof(StatusReadoutModsuitModuleSystem))]
public sealed partial class StatusReadoutModsuitModuleComponent : Component
{
    /// <summary>
    /// Время между обновлениями показаний.
    /// </summary>
    [DataField]
    public TimeSpan UpdateInterval = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Время следующего обновления.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextUpdate;
}
