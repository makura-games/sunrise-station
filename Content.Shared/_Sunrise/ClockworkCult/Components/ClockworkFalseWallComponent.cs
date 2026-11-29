using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>
/// Маркер ложной латунной стены, управляемой как потайная дверь только членами Заводного культа.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkFalseWallComponent : Component;
