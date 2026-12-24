using Content.Shared._Sunrise.Modsuit.Systems.Modules;
using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.Modsuit.Components.Modules;

/// <summary>
/// Есть у владельца работающего костюма с пружинными замками, чтобы они реагировали на попавшие на него вещества.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(SpringlockModsuitModuleSystem))]
public sealed partial class ModsuitSpringlockWearerComponent : Component
{
    /// <summary>
    /// Модуль с замками.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntityUid Module;
}
