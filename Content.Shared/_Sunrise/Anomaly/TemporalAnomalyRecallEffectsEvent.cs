using Robust.Shared.Map;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Anomaly;

/// <summary>
/// Описание визуального эффекта возврата одной сущности временной аномалией.
/// </summary>
/// <param name="Arrival">Мировая позиция, в которую сущность вернулась или была воссоздана.</param>
/// <param name="Departure">Мировая позиция, из которой сущность исчезла перед возвратом (если она сместилась).</param>
/// <param name="Radius">Радиус визуального всплеска в метрах (тайлах).</param>
/// <param name="Respawned">Истина, если сущность была полностью воссоздана после удаления.</param>
[Serializable, NetSerializable]
public readonly record struct TemporalAnomalyRecallEffect(
    MapCoordinates Arrival,
    MapCoordinates? Departure,
    float Radius,
    bool Respawned);

/// <summary>
/// Сетевое событие запуска клиентских визуальных эффектов после возврата сущностей временной аномалией.
/// </summary>
[Serializable, NetSerializable]
public sealed class TemporalAnomalyRecallEffectsEvent : EntityEventArgs
{
    public List<TemporalAnomalyRecallEffect> Effects { get; }

    public TemporalAnomalyRecallEffectsEvent(List<TemporalAnomalyRecallEffect> effects)
    {
        Effects = effects;
    }
}
