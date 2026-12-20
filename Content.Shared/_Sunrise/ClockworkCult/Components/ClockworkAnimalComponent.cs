using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>
/// Маркер заводного животного или питомца культа Ратвара.
/// Защищает существо от повторной перековки и латунного окаменения,
/// обеспечивает исцеление в ауре Ратвара и не учитывает его в счётчике культистов.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkAnimalComponent : Component;
