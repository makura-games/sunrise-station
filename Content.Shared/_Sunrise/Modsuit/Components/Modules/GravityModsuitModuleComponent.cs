using Content.Shared._Sunrise.Modsuit.Systems.Modules;
using Content.Shared.Alert;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Modsuit.Components.Modules;

/// <summary>
/// Модуль, который прижимает владельца к полу или, наоборот, лишает его веса.
/// </summary>
[RegisterComponent, NetworkedComponent]
[Access(typeof(GravityModsuitModuleSystem))]
public sealed partial class GravityModsuitModuleComponent : Component
{
    /// <summary>
    /// Лишает ли модуль веса. Иначе он держит владельца на полу.
    /// </summary>
    [DataField]
    public bool Weightless;

    /// <summary>
    /// Множитель скорости владельца, пока модуль работает.
    /// </summary>
    [DataField]
    public float SpeedModifier = 1f;

    /// <summary>
    /// Индикатор, который владелец видит во время работы модуля.
    /// </summary>
    [DataField]
    public ProtoId<AlertPrototype>? Alert;
}
