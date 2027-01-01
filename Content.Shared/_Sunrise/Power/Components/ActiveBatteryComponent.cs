using Content.Shared.Power.EntitySystems;

namespace Content.Shared._Sunrise.Power.Components;

/// <summary>
/// Маркер батареи с ненулевой скоростью заряда, ещё не достигшей граничного состояния (Full/Empty).
/// </summary>
[RegisterComponent]
[Access(typeof(SharedBatterySystem))]
public sealed partial class ActiveBatteryComponent : Component;
