using Content.Server.Body.Components;
using Content.Server.Body.Systems;

namespace Content.Server._Sunrise.Body;

/// <summary>
/// Серверная система инициализации ускоренной терморегуляции для живых сущностей.
/// </summary>
public sealed partial class ThermalRegulatorBoostSystem : EntitySystem
{
    /// <summary>
    /// Система инициализации ускоренной терморегуляции Sunrise.
    /// </summary>
    [Dependency] private ThermalRegulatorSystem _thermalRegulator = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ThermalRegulatorComponent, ComponentStartup>(OnThermalRegulatorStartup);
    }

    private void OnThermalRegulatorStartup(Entity<ThermalRegulatorComponent> ent, ref ComponentStartup args)
    {
        _thermalRegulator.ApplySunriseThermalBoost(ent.Comp);
    }
}
