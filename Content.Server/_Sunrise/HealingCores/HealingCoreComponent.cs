using Content.Shared.Atmos.Rotting;
using Content.Shared.Medical.Healing;

namespace Content.Server._Sunrise.HealingCores;

/// <summary>
/// Орган, который лечит через <see cref="HealingComponent"/>, пока не сгниёт по <see cref="PerishableComponent"/>.
/// </summary>
[RegisterComponent, Access(typeof(HealingCoreSystem))]
public sealed partial class HealingCoreComponent : Component;
