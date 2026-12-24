using Content.Shared._Sunrise.Modsuit.Systems.Modules;
using Robust.Shared.Containers;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Modsuit.Components.Modules;

/// <summary>
/// Модуль, который при включении выдвигает в руки владельца встроенные инструменты.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(ItemModsuitModuleSystem))]
public sealed partial class ItemModsuitModuleComponent : Component
{
    public const string ContainerId = "modsuit_module_items";

    /// <summary>
    /// Прототипы инструментов. Каждому нужна своя свободная рука.
    /// </summary>
    [DataField(required: true)]
    public List<EntProtoId> Items = new();

    /// <summary>
    /// Созданные инструменты. Они переживают включения, поэтому сохраняют содержимое и состояние.
    /// </summary>
    [DataField, AutoNetworkedField]
    public List<EntityUid> ItemEntities = new();

    /// <summary>
    /// Контейнер убранных инструментов.
    /// </summary>
    [ViewVariables]
    public Container Container = default!;
}
