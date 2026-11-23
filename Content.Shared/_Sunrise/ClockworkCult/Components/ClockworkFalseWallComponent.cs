using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>
/// Marks a false brass wall that behaves like a secret door controllable only by Clockwork Cult members.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkFalseWallComponent : Component;
