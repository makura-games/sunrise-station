using Content.Server.Atmos.EntitySystems;
using Content.Server.Body.Components;
using Content.Server.Temperature.Systems;
using Content.Shared.Atmos.Components;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared.Medical.Cryogenics;
using Content.Shared.Mobs.Systems;
using Content.Shared.Temperature.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Temperature;

/// <summary>
/// Серверная система ускорения возврата температуры тела к норме в комфортной среде после перегрева или переохлаждения.
/// </summary>
public sealed partial class FastThermalNormalizationSystem : EntitySystem
{
    [Dependency] private AtmosphereSystem _atmosphere = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedSolutionContainerSystem _solutionContainer = default!;
    [Dependency] private TemperatureSystem _temperature = default!;
    [Dependency] private EntityQuery<ActiveCryoPodComponent> _activeCryoPodQuery = default!;

    [Dependency] private EntityQuery<BloodstreamComponent> _bloodstreamQuery = default!;
    [Dependency] private EntityQuery<FlammableComponent> _flammableQuery = default!;
    [Dependency] private EntityQuery<InsideCryoPodComponent> _cryoPodQuery = default!;

    private const float UpdateInterval = 1f;
    private const float ExtraWarmingJoules = 1100000f;
    private const float ExtraCoolingJoules = 95000f;
    private const float MinWarmingAmbientTemp = 290f;
    private const float FastWarmingThresholdTemp = 283.15f; // +10 °C в Кельвинах
    private const float CryoCoolingJoules = 1000000f; // Мощность быстрого охлаждения в криокапсуле (Дж/с). Не пугайтесь цифр, всё сделано так, чтобы быстро нагреваться и охлаждаться. Может баланс и не самый лучший, но это решает проблему и это намного лучше чем ничего.
    private const float CryoTargetTemp = 215f;      // Целевая температура охлаждения в криокапсуле (К)

    private static readonly ProtoId<ReagentPrototype> CryoxadoneReagent = "Cryoxadone";
    private static readonly ProtoId<ReagentPrototype> DoxarubixadoneReagent = "Doxarubixadone";

    private float _accumulator;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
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

        var query = EntityQueryEnumerator<ThermalRegulatorComponent, TemperatureComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var regulator, out var temp, out var xform))
        {
            if (_mobState.IsDead(uid))
                continue;

            var capacity = temp.HeatCapacity > 0f ? temp.HeatCapacity : temp.SpecificHeat;

            // Быстрое начальное охлаждение внутри криокапсулы до рабочей температуры криореагентов
            if (_cryoPodQuery.HasComp(uid))
            {
                if (_activeCryoPodQuery.HasComp(xform.ParentUid) && temp.Temperature > CryoTargetTemp)
                {
                    var cryoHeatToRemove = (temp.Temperature - CryoTargetTemp) * capacity;
                    var cryoCooling = MathF.Min(cryoHeatToRemove, CryoCoolingJoules * dt);
                    _temperature.ChangeHeat((uid, temp), -cryoCooling, ignoreHeatResistance: true);
                }

                continue;
            }

            var diff = temp.Temperature - regulator.NormalBodyTemperature;
            if (MathF.Abs(diff) <= regulator.ThermalRegulationTemperatureThreshold)
                continue;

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
                if (HasActiveCryoReagents(uid))
                    continue;

                // Отогреваем только если персонаж находится в тёплой атмосфере (не на морозе и не в вакууме)
                var mixture = _atmosphere.GetContainingMixture((uid, xform), false, true);
                if (mixture == null || mixture.Temperature < MinWarmingAmbientTemp)
                    continue;

                // До +10 °C (283.15 K) греем на полной мощности, выше — в 4 раза медленнее
                var warmingRate = temp.Temperature < FastWarmingThresholdTemp
                    ? ExtraWarmingJoules
                    : ExtraWarmingJoules * 0.25f;

                var warming = MathF.Min(targetHeat, warmingRate * dt);
                _temperature.ChangeHeat((uid, temp), warming, ignoreHeatResistance: true);
            }
        }
    }

    private bool HasActiveCryoReagents(EntityUid uid)
    {
        if (!_bloodstreamQuery.TryComp(uid, out var bloodstream))
            return false;

        if (!_solutionContainer.ResolveSolution(uid, bloodstream.BloodSolutionName, ref bloodstream.BloodSolution, out var bloodSolution))
            return false;

        return bloodSolution.GetTotalPrototypeQuantity(CryoxadoneReagent) > FixedPoint2.Zero
               || bloodSolution.GetTotalPrototypeQuantity(DoxarubixadoneReagent) > FixedPoint2.Zero;
    }
}
