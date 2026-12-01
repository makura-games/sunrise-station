using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>
/// Зубчатый шлюз, бьющий током неправедников при отказе в доступе.
/// Параметры питания и шока задаются через <c>ElectrifiedComponent</c>.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class PinionDoorComponent : Component;
