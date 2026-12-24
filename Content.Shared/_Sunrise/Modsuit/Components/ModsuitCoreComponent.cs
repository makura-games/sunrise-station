using Content.Shared._Sunrise.Modsuit.Systems;
using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.Modsuit.Components;

/// <summary>
/// Ядро модульного костюма. Берёт энергию из батарейки в своём слоте или из собственной батареи.
/// </summary>
[RegisterComponent, NetworkedComponent]
[Access(typeof(SharedModsuitSystem))]
public sealed partial class ModsuitCoreComponent : Component
{
    /// <summary>
    /// Питает костюм без расхода энергии.
    /// </summary>
    [DataField]
    public bool Infinite;
}
