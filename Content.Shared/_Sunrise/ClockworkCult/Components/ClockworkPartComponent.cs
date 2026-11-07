using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

[Serializable, NetSerializable]
public enum ClockworkPartType : byte
{
    Dial,
    Upper,
    Lower
}

/// <summary>
/// Component placed on lost parts of the celestial machinery needed to unseal the Heart of Ratvar.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ClockworkPartComponent : Component
{
    /// <summary>
    /// Which seal of the Heart this part breaks.
    /// </summary>
    [DataField, AutoNetworkedField]
    public ClockworkPartType PartType = ClockworkPartType.Dial;
}
