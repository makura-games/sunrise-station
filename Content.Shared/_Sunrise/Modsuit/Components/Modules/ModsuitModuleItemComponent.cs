using Content.Shared._Sunrise.Modsuit.Systems.Modules;
using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.Modsuit.Components.Modules;

/// <summary>
/// Инструмент, встроенный в модуль костюма.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(ItemModsuitModuleSystem))]
public sealed partial class ModsuitModuleItemComponent : Component
{
    /// <summary>
    /// Модуль, которому принадлежит инструмент.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntityUid? Module;
}
