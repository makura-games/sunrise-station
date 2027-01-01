using Content.Shared._Sunrise.Modsuit.Systems.Modules;
using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.Modsuit.Components.Modules;

/// <summary>
/// Модуль работает, только пока в его гнездо вставлен нужный предмет, например ядро аномалии.
/// </summary>
[RegisterComponent, NetworkedComponent]
[Access(typeof(SocketModsuitModuleSystem))]
public sealed partial class SocketModsuitModuleComponent : Component
{
    /// <summary>
    /// ID гнезда в ItemSlots модуля.
    /// </summary>
    [DataField]
    public string SlotId = "socket";

    /// <summary>
    /// Разрешить установку модуля с пустым гнездом.
    /// </summary>
    [DataField]
    public bool NoCoreInsert;

    /// <summary>
    /// Ключ локализации, который объясняет, чего не хватает в пустом гнезде.
    /// </summary>
    [DataField]
    public LocId EmptyReason = "modsuit-socket-empty";
}
