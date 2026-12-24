using Content.Server._Sunrise.Modsuit.Components;
using Content.Shared._Sunrise.Modsuit.Components;
using Content.Shared._Sunrise.Modsuit.Systems;
using Content.Shared.Temperature.Components;
using Content.Shared.Temperature.Systems;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.Modsuit.Systems;

/// <summary>
/// Греет или охлаждает владельца костюма до нормальной температуры тела.
/// </summary>
public sealed partial class ThermoregulatorModsuitModuleSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedModsuitSystem _modsuit = default!;
    [Dependency] private SharedTemperatureSystem _temperature = default!;

    [Dependency] private EntityQuery<TemperatureComponent> _temperatureQuery;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<ThermoregulatorModsuitModuleComponent, ModsuitModuleComponent>();
        while (query.MoveNext(out var uid, out var regulator, out var module))
        {
            if (!module.Enabled || _timing.CurTime < regulator.NextUpdate)
                continue;

            regulator.NextUpdate = _timing.CurTime + regulator.UpdateInterval;

            if (_modsuit.TryGetModsuit((uid, module), out var modsuit) && modsuit.Value.Comp.Wearer is { } wearer)
                Regulate((uid, regulator), wearer);
        }
    }

    private void Regulate(Entity<ThermoregulatorModsuitModuleComponent> ent, EntityUid wearer)
    {
        if (!_temperatureQuery.TryComp(wearer, out var temperature))
            return;

        var difference = ent.Comp.TargetTemperature - temperature.Temperature;
        var step = Math.Clamp(difference, -ent.Comp.MaxStep, ent.Comp.MaxStep);
        _temperature.ChangeHeat((wearer, temperature), step * temperature.HeatCapacity, ignoreHeatResistance: true);
    }
}
