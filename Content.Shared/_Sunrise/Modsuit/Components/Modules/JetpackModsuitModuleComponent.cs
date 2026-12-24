using Content.Shared._Sunrise.Modsuit.Systems.Modules;
using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.Modsuit.Components.Modules;

/// <summary>
/// Модуль, который даёт владельцу тягу в невесомости.
/// </summary>
[RegisterComponent, NetworkedComponent]
[Access(typeof(JetpackModsuitModuleSystem))]
public sealed partial class JetpackModsuitModuleComponent : Component
{
    /// <summary>
    /// Ускорение владельца в невесомости.
    /// </summary>
    [DataField]
    public float Acceleration = 1f;

    /// <summary>
    /// Торможение владельца в невесомости.
    /// </summary>
    [DataField]
    public float Friction = 0.25f;

    /// <summary>
    /// Множитель скорости владельца в невесомости.
    /// </summary>
    [DataField]
    public float SpeedModifier = 1.2f;
}
