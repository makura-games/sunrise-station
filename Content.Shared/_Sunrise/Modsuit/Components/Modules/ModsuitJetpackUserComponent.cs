using Content.Shared._Sunrise.Modsuit.Systems.Modules;
using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.Modsuit.Components.Modules;

/// <summary>
/// Есть у владельца костюма, пока включён его джетпак.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(JetpackModsuitModuleSystem))]
public sealed partial class ModsuitJetpackUserComponent : Component
{
    /// <summary>
    /// Модуль, который даёт тягу.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntityUid Module;
}
