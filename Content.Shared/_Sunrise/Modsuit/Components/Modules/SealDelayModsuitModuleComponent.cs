using Content.Shared._Sunrise.Modsuit.Systems.Modules;
using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.Modsuit.Components.Modules;

/// <summary>
/// Модуль, который ускоряет герметизацию деталей. Действует, пока установлен.
/// </summary>
[RegisterComponent, NetworkedComponent]
[Access(typeof(SealDelayModsuitModuleSystem))]
public sealed partial class SealDelayModsuitModuleComponent : Component
{
    /// <summary>
    /// Множитель времени герметизации одной детали.
    /// </summary>
    [DataField]
    public float Modifier = 0.5f;
}
