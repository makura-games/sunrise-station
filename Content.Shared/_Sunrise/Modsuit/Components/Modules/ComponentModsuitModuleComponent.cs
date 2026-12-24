using Content.Shared._Sunrise.Modsuit.Systems.Modules;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Modsuit.Components.Modules;

/// <summary>
/// Модуль, который на время работы меняет набор компонентов детали костюма или его владельца.
/// </summary>
[RegisterComponent, NetworkedComponent]
[Access(typeof(ComponentModsuitModuleSystem))]
public sealed partial class ComponentModsuitModuleComponent : Component
{
    /// <summary>
    /// Компоненты, которые получает деталь, на которой держится модуль.
    /// </summary>
    [DataField]
    public ComponentRegistry PartComponents = new();

    /// <summary>
    /// Компоненты, которые получает владелец костюма.
    /// </summary>
    [DataField]
    public ComponentRegistry WearerComponents = new();

    /// <summary>
    /// Компоненты детали, которые модуль отключает на время работы.
    /// </summary>
    [DataField]
    public ComponentRegistry SuppressedComponents = new();

    /// <summary>
    /// Компоненты, добавленные детали именно этим модулем.
    /// </summary>
    [ViewVariables]
    public ComponentRegistry AddedToPart = new();

    /// <summary>
    /// Компоненты, добавленные владельцу именно этим модулем.
    /// </summary>
    [ViewVariables]
    public ComponentRegistry AddedToWearer = new();

    /// <summary>
    /// Компоненты, снятые с детали именно этим модулем.
    /// </summary>
    [ViewVariables]
    public ComponentRegistry RemovedFromPart = new();
}
