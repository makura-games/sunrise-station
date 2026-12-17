using Content.Server.Atmos.Components;
using Content.Server.Body.Components;
using Content.Server.Temperature.Systems;
using Content.Shared._Sunrise.SpaceEffects;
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
    /// <summary>
    /// Зависимости серверной системы ускоренной терморегуляции.
    /// </summary>
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private TemperatureSystem _temperature = default!;

    private EntityQuery<FlammableComponent> _flammableQuery;
    private EntityQuery<InsideCryoPodComponent> _cryoPodQuery;
    private EntityQuery<SpaceVacuumEffectComponent> _vacuumQuery;

    private const float UpdateInterval = 1f;
    private const float ExtraWarmingJoules = 10000000f;
    private const float ExtraCoolingJoules = 82250f;

    private float _accumulator;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();

        _flammableQuery = GetEntityQuery<FlammableComponent>();
        _cryoPodQuery = GetEntityQuery<InsideCryoPodComponent>();
        _vacuumQuery = GetEntityQuery<SpaceVacuumEffectComponent>();
    }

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

            var capacity = temp.HeatCapacity > 0f ? temp.HeatCapacity : temp.SpecificHeat;
            var targetHeat = MathF.Abs(diff) * capacity;

            if (diff > 0f)
            {
                if (_flammableQuery.TryComp(uid, out var flammable) && flammable.OnFire)
                    continue;

                var cooling = MathF.Min(targetHeat, ExtraCoolingJoules * dt);
                _temperature.ChangeHeat((uid, temp), -cooling, ignoreHeatResistance: true);
            }
            else
            {
                if (_cryoPodQuery.HasComp(uid))
                    continue;

                if (_vacuumQuery.TryComp(uid, out var vacuum) && vacuum.InVacuum && vacuum.FreezeStage > 0)
                    continue;

                var warming = MathF.Min(targetHeat, ExtraWarmingJoules * dt);
                _temperature.ChangeHeat((uid, temp), warming, ignoreHeatResistance: true);
            }
        }
    }
}
