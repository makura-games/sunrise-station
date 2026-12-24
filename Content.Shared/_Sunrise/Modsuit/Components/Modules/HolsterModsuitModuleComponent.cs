using Content.Shared._Sunrise.Modsuit.Systems.Modules;
using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.Modsuit.Components.Modules;

/// <summary>
/// Модуль-кобура: убирает вещь из руки в свой слот и достаёт её обратно.
/// </summary>
[RegisterComponent, NetworkedComponent]
[Access(typeof(HolsterModsuitModuleSystem))]
public sealed partial class HolsterModsuitModuleComponent : Component
{
    /// <summary>
    /// ID слота в ItemSlots модуля.
    /// </summary>
    [DataField]
    public string SlotId = "holster";
}
