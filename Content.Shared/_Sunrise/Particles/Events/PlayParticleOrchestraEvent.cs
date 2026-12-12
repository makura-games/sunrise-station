using System.Numerics;
using Content.Shared._Sunrise.Particles;
using Content.Shared._Sunrise.Particles.Prototypes;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Particles.Events;

/// <summary>
/// Просит клиента проиграть одноразовый оркестр: по сети идёт один вызов, а не отдельные частицы.
/// </summary>
[Serializable, NetSerializable]
public sealed class PlayParticleOrchestraEvent(
    ProtoId<ParticleOrchestraPrototype> orchestra,
    MapCoordinates coordinates,
    NetEntity? source = null,
    NetEntity? target = null,
    Vector2 movement = default,
    Color? colorOverride = null,
    float intensity = 1f,
    ParticleVisualColorSource colorSource = ParticleVisualColorSource.None,
    Color? fallbackColor = null,
    Vector2 spawnOffset = default,
    NetEntity? predictedBy = null) : EntityEventArgs
{
    /// <summary>Оркестр, который нужно проиграть.</summary>
    public readonly ProtoId<ParticleOrchestraPrototype> Orchestra = orchestra;

    /// <summary>Позиция эффекта, если источник недоступен на клиенте или слой не привязан к нему.</summary>
    public readonly MapCoordinates Coordinates = coordinates;

    /// <summary>Сущность, к которой привязаны якоря и слои оркестра.</summary>
    public readonly NetEntity? Source = source;

    /// <summary>Вторая сущность для направленных слоёв и выборки цвета.</summary>
    public readonly NetEntity? Target = target;

    /// <summary>Направление движения или удара в мировых координатах.</summary>
    public readonly Vector2 Movement = movement;

    /// <summary>Оттенок, умножаемый на оттенки слоёв.</summary>
    public readonly Color? ColorOverride = colorOverride;

    /// <summary>Общий множитель интенсивности всех слоёв.</summary>
    public readonly float Intensity = intensity;

    /// <summary>Свойство сущности, из которого клиент берёт оттенок оркестра.</summary>
    public readonly ParticleVisualColorSource ColorSource = colorSource;

    /// <summary>Оттенок, если <see cref="ColorSource"/> не удалось получить.</summary>
    public readonly Color? FallbackColor = fallbackColor;

    /// <summary>Общее смещение слоёв в мировых координатах.</summary>
    public readonly Vector2 SpawnOffset = spawnOffset;

    /// <summary>
    /// Сущность игрока, чей клиент мог уже проиграть оркестр предсказанием; такой клиент пропускает эту копию.
    /// </summary>
    public readonly NetEntity? PredictedBy = predictedBy;
}
