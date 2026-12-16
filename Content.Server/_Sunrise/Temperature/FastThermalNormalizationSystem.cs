using Content.Server.Atmos.Components;
using Content.Server.Body.Components;
using Content.Server.Temperature.Systems;
using Content.Shared.Atmos.Components;
using Content.Shared.Bed.Cryostorage;
using Content.Shared.Medical.Cryogenics;  
using Content.Shared.Mobs.Systems;
using Content.Shared.Temperature.Components;

namespace Content.Server._Sunrise.Temperature;

/// <summary>
/// Серверная система ускорения возврата температуры тела к норме после перегрева или переохлаждения.
/// </summary>
public sealed partial class FastThermalNormalizationSystem : EntitySystem
{
    // Ускоряет остывание после перегрева и отогрев после холода (исключая пациентов внутри криокапсулы).

    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private TemperatureSystem _temperature = default!;

    [Dependency] private EntityQuery<FlammableComponent> _flammableQuery = default!;
    [Dependency] private EntityQuery<InsideCryoPodComponent> _cryoPodQuery = default!;

    private const float UpdateInterval = 1f;
    private const float ExtraWarmingJoules = 10000000f;
    private const float ExtraCoolingJoules = 82250f;

    private float _accumulator;

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        _accumulator += frameTime;
        if (_accumulator < UpdateInterval)
            return;

        var dt = _accumulator;
        _accumulator = 0f;

        var query = EntityQueryEnumerator<ThermalRegulatorComponent, TemperatureComponent>();
        while (query.MoveNext(out var uid, out var regulator, out var temp))
        {
            if (_mobState.IsDead(uid))
                continue;

            var diff = temp.Temperature - regulator.NormalBodyTemperature;
            if (MathF.Abs(diff) <= regulator.ThermalRegulationTemperatureThreshold)
                continue;

            var targetHeat = MathF.Abs(diff) * temp.HeatCapacity;

            if (diff > 0f)
            {
                if (_flammableQuery.TryComp(uid, out var flammable) && flammable.OnFire)
                    continue;

                var cooling = MathF.Min(targetHeat, ExtraCoolingJoules * dt);
                _temperature.ChangeHeat((uid, temp), -cooling, ignoreHeatResistance: true);
            }
            else
            {
                // Не отогреваем пациента внутри криокапсулы, чтобы не мешать лечению криоксадоном
                if (_cryoPodQuery.HasComp(uid))
                    continue;

                var warming = MathF.Min(targetHeat, ExtraWarmingJoules * dt);
                _temperature.ChangeHeat((uid, temp), warming, ignoreHeatResistance: true);
            }
        }
    }
}
