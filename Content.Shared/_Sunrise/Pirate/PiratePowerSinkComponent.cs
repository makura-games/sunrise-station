using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.Pirate;

/// <summary>
/// Дополняет ограничение установки на станции запретом установки на пиратской бухте.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class PiratePowerSinkComponent : Component;
