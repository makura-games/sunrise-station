using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkStructureComponent : Component
{
    /// <summary>
    /// Multiplier applied to enchantment cast time when near this structure.
    /// </summary>
    [DataField]
    public float CastTimeModifier = 0.5f;

    /// <summary>
    /// Radius around the structure where the cast time bonus applies.
    /// </summary>
    [DataField]
    public float BonusRadius = 2.0f;

    /// <summary>
    /// Whether this structure can be anchored or unanchored using a clockwork slab.
    /// </summary>
    [DataField]
    public bool CanAnchorWithSlab = true;
}
