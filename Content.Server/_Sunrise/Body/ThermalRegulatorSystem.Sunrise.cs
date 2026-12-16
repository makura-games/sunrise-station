using Content.Server.Body.Components;

namespace Content.Server.Body.Systems;

/// <summary>
/// Серверное расширение терморегуляции для ускорения нормализации температуры тела после перегрева или переохлаждения.
/// </summary>
public sealed partial class ThermalRegulatorSystem
{
    /// <summary>
    /// Расширение системы терморегуляции Sunrise: усиливает потоотделение, дрожь и фоновую терморегуляцию.
    /// </summary>
    private const float SunriseRegulationMultiplier = 12.5f;

    /// <summary>
    /// Усиливает параметры терморегуляции сущности при инициализации компонента.
    /// </summary>
    public void ApplySunriseThermalBoost(ThermalRegulatorComponent component)
    {
        component.SweatHeatRegulation *= SunriseRegulationMultiplier;
        component.ShiveringHeatRegulation *= SunriseRegulationMultiplier;
        component.ImplicitHeatRegulation *= SunriseRegulationMultiplier;
    }
}
