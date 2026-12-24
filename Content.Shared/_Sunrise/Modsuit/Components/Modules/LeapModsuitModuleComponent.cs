using Content.Shared._Sunrise.Modsuit.Systems.Modules;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.Modsuit.Components.Modules;

/// <summary>
/// Модуль, который бросает владельца вперёд.
/// </summary>
[RegisterComponent, NetworkedComponent]
[Access(typeof(LeapModsuitModuleSystem))]
public sealed partial class LeapModsuitModuleComponent : Component
{
    /// <summary>
    /// Дальность прыжка в тайлах.
    /// </summary>
    [DataField]
    public float Distance = 5f;

    /// <summary>
    /// Скорость прыжка.
    /// </summary>
    [DataField]
    public float Speed = 9f;

    /// <summary>
    /// Звук прыжка.
    /// </summary>
    [DataField]
    public SoundSpecifier? Sound = new SoundPathSpecifier("/Audio/Effects/stealthoff.ogg", AudioParams.Default.WithVolume(-3f));
}
