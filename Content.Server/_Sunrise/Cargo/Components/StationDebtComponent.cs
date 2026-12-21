namespace Content.Server._Sunrise.Cargo.Components;

/// <summary>
/// Marks a station while at least one bank account has a negative balance.
/// </summary>
[RegisterComponent]
public sealed partial class StationDebtComponent : Component;

/// <summary>
/// Tracks bank balance changes independently of the current debt state.
/// </summary>
[RegisterComponent]
public sealed partial class StationDebtMonitorComponent : Component;

/// <summary>
/// Raised when a station enters or leaves debt.
/// </summary>
[ByRefEvent]
public readonly record struct StationDebtChangedEvent(EntityUid Station, bool InDebt);
