using Content.Shared._Sunrise.Modsuit.Systems.Modules;
using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.Modsuit.Components.Modules;

/// <summary>
/// Модуль, который при применении открывает владельцу собственный интерфейс.
/// </summary>
[RegisterComponent, NetworkedComponent]
[Access(typeof(InterfaceModsuitModuleSystem))]
public sealed partial class InterfaceModsuitModuleComponent : Component
{
    /// <summary>
    /// Ключ интерфейса модуля.
    /// </summary>
    [DataField(required: true)]
    public Enum Key = default!;
}
