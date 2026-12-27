using Content.Server.Atmos.EntitySystems;
using Content.Server.Atmos.Monitor.Components;
using Content.Server.Power.Components;
using Content.Server.Tesla.Components;
using Content.Shared._Sunrise.Storyteller.Prototypes;
using Content.Shared.Atmos.Monitor;
using Content.Shared.Materials;
using Content.Shared.Power.Components;
using Content.Shared.Research.Components;
using Content.Shared.Research.Prototypes;
using Content.Shared.Singularity.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.StationMetrics;

public sealed partial class StationMetricsSystem
{
    /*
     * Атмосфера, питание, удержание, материалы и технологии.
     */

    [Dependency] private AtmosphereSystem _atmosphere = default!;

    private const float MaterialStrengthPriceDivisor = 3f;
    private const float MaterialStrengthMinFallback = 0f;
    private const float MaterialStrengthUnknownFallback = 0.5f;

    private float _maxResearchStorytellerScore;
    private int _totalTechnologyCount;

    private float CalculateMaterialStrengthScore()
    {
        var aggregated = new Dictionary<ProtoId<MaterialPrototype>, int>();
        var storageQuery = EntityQueryEnumerator<MaterialStorageComponent, TransformComponent>();
        while (storageQuery.MoveNext(out var uid, out var storage, out var xform))
        {
            if (!IsOnMainStation(xform))
                continue;

            foreach (var (material, amount) in _materialStorage.GetStoredMaterials((uid, storage), localOnly: false))
            {
                aggregated[material] = aggregated.GetValueOrDefault(material) + amount;
            }
        }

        var score = 0f;
        foreach (var (material, amount) in aggregated)
        {
            score += amount * GetMaterialStrengthWeight(material);
        }

        return score;
    }

    private float GetMaterialStrengthWeight(ProtoId<MaterialPrototype> materialId)
    {
        if (_proto.TryIndex<StorytellerMaterialWeightPrototype>(materialId, out var weightOverride))
            return weightOverride.Weight;

        if (!_proto.TryIndex(materialId, out MaterialPrototype? proto))
            return MaterialStrengthUnknownFallback;

        if (proto.StorytellerStrengthWeight > 0f)
            return proto.StorytellerStrengthWeight;

        return MathF.Max(MaterialStrengthMinFallback, (float) (proto.Price / MaterialStrengthPriceDivisor));
    }

    private void CalculateGridAtmosMetrics(out float unsafeRatio, out int totalTiles)
    {
        unsafeRatio = 0f;
        totalTiles = 0;

        var totalSensors = 0;
        var unsafeSensors = 0;

        // Датчики точнее обхода тайлов: под стенами и вне симуляции их нет.
        var monitorQuery = EntityQueryEnumerator<AtmosMonitorComponent, TransformComponent>();
        while (monitorQuery.MoveNext(out var uid, out var monitor, out var xform))
        {
            if (monitor.MonitorsPipeNet)
                continue;

            if (xform.GridUid == null || _stationSystem.GetOwningStation(xform.GridUid.Value) == null)
                continue;

            if (monitor.IgnoreStress)
                continue;

            totalSensors++;

            // У обесточенного датчика TileGas пуст, поэтому читаем воздух тайла напрямую:
            // иначе блэкаут выглядел бы как разгерметизация.
            var air = monitor.TileGas ?? _atmosphere.GetContainingMixture(uid, true);

            if (air == null)
            {
                unsafeSensors++;
            }
            else
            {
                // Пороги берутся из настроек самого датчика.
                var state = AtmosAlarmType.Normal;

                if (monitor.PressureThreshold != null && monitor.PressureThreshold.CheckThreshold(air.Pressure, out var pressureState))
                {
                    if (pressureState > state)
                        state = pressureState;
                }

                if (monitor.TemperatureThreshold != null && monitor.TemperatureThreshold.CheckThreshold(air.Temperature, out var tempState))
                {
                    if (tempState > state)
                        state = tempState;
                }

                if (monitor.GasThresholds != null && air.TotalMoles > 1e-8f)
                {
                    foreach (var (gas, threshold) in monitor.GasThresholds)
                    {
                        var gasRatio = air.GetMoles(gas) / air.TotalMoles;
                        if (threshold.CheckThreshold(gasRatio, out var gasState))
                        {
                            if (gasState > state)
                                state = gasState;
                        }
                    }
                }

                // Живое состояние тревоги датчика важнее, если оно хуже.
                if (monitor.LastAlarmState > state)
                {
                    state = monitor.LastAlarmState;
                }

                if (state != AtmosAlarmType.Normal)
                    unsafeSensors++;
            }
        }

        if (totalSensors > 0)
        {
            unsafeRatio = (float) unsafeSensors / totalSensors;
            totalTiles = totalSensors;
        }
    }

    private void CalculatePowerGridMetrics(out float powerDeficitRatio)
    {
        var apcQuery = EntityQueryEnumerator<ApcComponent, BatteryComponent, TransformComponent>();
        var totalApcs = 0;
        var deadApcs = 0;
        while (apcQuery.MoveNext(out var uid, out _, out _, out var xform))
        {
            if (xform.GridUid == null || _stationSystem.GetOwningStation(xform.GridUid.Value) == null)
                continue;

            totalApcs++;

            var (charge, maxCharge) = _batterySystem.GetCharge(uid);
            if (charge <= maxCharge * 0.1f)
            {
                deadApcs++;
            }
        }
        powerDeficitRatio = totalApcs > 0 ? (float) deadApcs / totalApcs : 0f;
    }

    private void GetSingularityTeslaStatus(out bool singuloActive, out bool singuloContained, out bool teslaActive, out bool teslaContained)
    {
        singuloActive = false;
        singuloContained = true;
        teslaActive = false;
        teslaContained = true;

        var fieldsExist = false;
        var fieldQuery = EntityQueryEnumerator<ContainmentFieldComponent>();
        if (fieldQuery.MoveNext(out _, out _))
        {
            fieldsExist = true;
        }

        var singuloQuery = EntityQueryEnumerator<SingularityComponent, TransformComponent>();
        while (singuloQuery.MoveNext(out _, out _, out var xform))
        {
            if (!IsOnMainStation(xform))
                continue;

            singuloActive = true;
            if (!fieldsExist || !IsNearActiveContainmentField(xform))
                singuloContained = false;
        }

        var teslaQuery = EntityQueryEnumerator<TeslaEnergyBallComponent, TransformComponent>();
        while (teslaQuery.MoveNext(out _, out _, out var xform))
        {
            if (!IsOnMainStation(xform))
                continue;

            teslaActive = true;
            if (!fieldsExist || !IsNearActiveContainmentField(xform))
                teslaContained = false;
        }
    }

    private bool IsNearActiveContainmentField(TransformComponent entityXform)
    {
        var fieldQuery = EntityQueryEnumerator<ContainmentFieldComponent, TransformComponent>();
        while (fieldQuery.MoveNext(out _, out _, out var fieldXform))
        {
            if (entityXform.MapID == fieldXform.MapID)
            {
                var distance = (_transformSystem.GetWorldPosition(entityXform) - _transformSystem.GetWorldPosition(fieldXform)).Length();
                if (distance <= 10.0f)
                {
                    return true;
                }
            }
        }
        return false;
    }

    private void EnsureResearchStorytellerBoundsCache()
    {
        if (_maxResearchStorytellerScore > 0f)
            return;

        _maxResearchStorytellerScore = 1f;
        _totalTechnologyCount = 0;

        foreach (var tech in _proto.EnumeratePrototypes<TechnologyPrototype>())
        {
            if (tech.Hidden)
                continue;

            _totalTechnologyCount++;
            _maxResearchStorytellerScore += GetTechnologyStorytellerWeight(tech);
        }
    }

    private float GetTechnologyStorytellerWeight(TechnologyPrototype tech)
    {
        var tierWeight = tech.Tier switch
        {
            1 => 1f,
            2 => 3f,
            3 => 8f,
            _ => 1f,
        };

        var disciplineMult = 1f;
        if (_proto.TryIndex(tech.Discipline, out TechDisciplinePrototype? discipline))
            disciplineMult = discipline.StorytellerUsefulness;

        return tierWeight * disciplineMult;
    }

    private float CalculateResearchStorytellerScore(out int unlockedTechnologyCount)
    {
        var uniqueTechs = new HashSet<string>();
        var techQuery = EntityQueryEnumerator<TechnologyDatabaseComponent, TransformComponent>();
        while (techQuery.MoveNext(out _, out var techDb, out var techXform))
        {
            if (!IsOnMainStation(techXform))
                continue;

            foreach (var techId in techDb.UnlockedTechnologies)
            {
                uniqueTechs.Add(techId.Id);
            }
        }

        unlockedTechnologyCount = uniqueTechs.Count;

        var totalScore = 0f;
        foreach (var techId in uniqueTechs)
        {
            if (!_proto.TryIndex<TechnologyPrototype>(techId, out var techProto))
                continue;

            totalScore += GetTechnologyStorytellerWeight(techProto);
        }

        return totalScore;
    }
}
