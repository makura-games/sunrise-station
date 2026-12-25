using Content.Server.Atmos.EntitySystems;
using Content.Server.Body.Components;
using Content.Shared.Atmos.Components;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared.Medical.Cryogenics;
using Content.Shared.Temperature.Components;
using Robust.Shared.Prototypes;

namespace Content.Server.Body.Systems;

public sealed partial class ThermalRegulatorSystem
{
    [Dependency] private AtmosphereSystem _atmosphere = default!;
    [Dependency] private SharedSolutionContainerSystem _solutionContainer = default!;

    [Dependency] private EntityQuery<ActiveCryoPodComponent> _activeCryoPodQuery = default!;
    [Dependency] private EntityQuery<BloodstreamComponent> _bloodstreamQuery = default!;
    [Dependency] private EntityQuery<FlammableComponent> _flammableQuery = default!;
    [Dependency] private EntityQuery<InsideCryoPodComponent> _cryoPodQuery = default!;

    private const float ExtraWarmingJoules = 1100000f;
    private const float ExtraCoolingJoules = 95000f;
    private const float MinWarmingAmbientTemp = 290f;
    private const float FastWarmingThresholdTemp = 283.15f; // +10 °C в Кельвинах
    private const float CryoCoolingJoules = 1000000f;
    private const float CryoTargetTemp = 215f;

    private static readonly ProtoId<ReagentPrototype> CryoxadoneReagent = "Cryoxadone";
    private static readonly ProtoId<ReagentPrototype> DoxarubixadoneReagent = "Doxarubixadone";

    /// <summary>
    /// Выполняет ускоренную нормализацию температуры тела в комфортной среде и первичное охлаждение в активной криокапсуле.
    /// </summary>
    private void ProcessSunriseThermalNormalization(Entity<ThermalRegulatorComponent, TemperatureComponent> ent)
    {
        var (uid, regulator, temp) = ent;
        var dt = (float) regulator.UpdateInterval.TotalSeconds;
        var capacity = temp.HeatCapacity > 0f ? temp.HeatCapacity : temp.SpecificHeat;
        var parentUid = Transform(uid).ParentUid;

        // Быстрое начальное охлаждение внутри активной криокапсулы до рабочей температуры криореагентов
        if (_cryoPodQuery.HasComp(uid))
        {
            if (_activeCryoPodQuery.HasComp(parentUid) && temp.Temperature > CryoTargetTemp)
            {
                var cryoHeatToRemove = (temp.Temperature - CryoTargetTemp) * capacity;
                var cryoCooling = MathF.Min(cryoHeatToRemove, CryoCoolingJoules * dt);
                _tempSys.ChangeHeat((uid, temp), -cryoCooling, ignoreHeatResistance: true);
            }

            return;
        }

        var diff = temp.Temperature - regulator.NormalBodyTemperature;
        if (MathF.Abs(diff) <= regulator.ThermalRegulationTemperatureThreshold)
            return;

        var targetHeat = MathF.Abs(diff) * capacity;

        if (diff > 0f)
        {
            if (_flammableQuery.TryComp(uid, out var flammable) && flammable.OnFire)
                return;

            var cooling = MathF.Min(targetHeat, ExtraCoolingJoules * dt);
            _tempSys.ChangeHeat((uid, temp), -cooling, ignoreHeatResistance: true);
        }
        else
        {
            if (HasActiveCryoReagents(uid))
                return;

            // Отогреваем только если персонаж находится в тёплой атмосфере (не на морозе и не в вакууме)
            var mixture = _atmosphere.GetContainingMixture(uid, false, true);
            if (mixture == null || mixture.Temperature < MinWarmingAmbientTemp)
                return;

            // До +10 °C (283.15 K) греем на полной мощности, выше — в 4 раза медленнее
            var warmingRate = temp.Temperature < FastWarmingThresholdTemp
                ? ExtraWarmingJoules
                : ExtraWarmingJoules * 0.25f;

            var warming = MathF.Min(targetHeat, warmingRate * dt);
            _tempSys.ChangeHeat((uid, temp), warming, ignoreHeatResistance: true);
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
