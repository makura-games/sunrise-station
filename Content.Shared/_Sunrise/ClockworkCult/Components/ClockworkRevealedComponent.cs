using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>
/// Tracks which reveal visual states (power reveal glowing arms, crew reveal halo) are active on a Clockwork cultist.
/// Presence of this component also grants the revealed enchantment power discount.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class ClockworkRevealedComponent : Component
{
    /// <summary>
    /// Whether the cultist's hands/arms are glowing due to Power Reveal.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool PowerRevealed;

    /// <summary>
    /// Whether the cultist's halo is active due to Crew Reveal.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool CrewRevealed;
}
