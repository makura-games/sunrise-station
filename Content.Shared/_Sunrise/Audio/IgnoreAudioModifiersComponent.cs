using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.Audio;

/// <summary>
/// Помечает аудиопоток как невосприимчивый к указанным областям модификаторов слуха.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class IgnoreAudioModifiersComponent : Component
{
    /// <summary>
    /// Области модификаторов, которые игнорируются для данного потока.
    /// </summary>
    [DataField, AutoNetworkedField]
    public AudioModifierScope IgnoredScopes = AudioModifierScope.Gameplay;
}
