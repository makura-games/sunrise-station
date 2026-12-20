using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Body.Components;
using Content.Server.Temperature.Systems;
using Content.Shared.Atmos.Components;
using Content.Shared.Bed.Cryostorage;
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

    [Dependency] private EntityQuery<BloodstreamComponent> _bloodstreamQuery = default!;
    [Dependency] private EntityQuery<FlammableComponent> _flammableQuery = default!;
    [Dependency] private EntityQuery<InsideCryoPodComponent> _cryoPodQuery = default!;

    private const float UpdateInterval = 1f;
    private const float ExtraWarmingJoules = 5000000f;
    private const float ExtraCoolingJoules = 70000f;
    private const float MinWarmingAmbientTemp = 290f;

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
                if (_cryoPodQuery.HasComp(uid) || HasActiveCryoReagents(uid))
                    continue;

                // Отогреваем только если персонаж находится в тёплой атмосфере (не на морозе и не в вакууме)
                var mixture = _atmosphere.GetContainingMixture((uid, xform), false, true);
                if (mixture == null || mixture.Temperature < MinWarmingAmbientTemp)
                    continue;

                var warming = MathF.Min(targetHeat, ExtraWarmingJoules * dt);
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
