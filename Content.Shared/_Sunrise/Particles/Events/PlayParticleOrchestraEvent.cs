using System.Numerics;
using Robust.Shared.Map;
using Robust.Shared.Serialization;
using Robust.Shared.Timing;

namespace Content.Shared._Sunrise.Particles.Events;

/// <summary>
/// Просит клиента проиграть одноразовый оркестр: по сети идёт один вызов, а не отдельные частицы.
/// </summary>
[Serializable, NetSerializable]
public sealed class PlayParticleOrchestraEvent(
    ParticleOrchestraSpecifier specifier,
    MapCoordinates coordinates,
    NetEntity? source,
    NetEntity? target,
    Vector2 movement,
    NetEntity? predictedBy,
    GameTick tick,
    int predictionKey) : EntityEventArgs
{
    /// <summary>Настройки одного запуска оркестра.</summary>
    public readonly ParticleOrchestraSpecifier Specifier = specifier;

    /// <summary>Позиция эффекта, если источник недоступен на клиенте или слой не привязан к нему.</summary>
    public readonly MapCoordinates Coordinates = coordinates;

    /// <summary>Сущность, к которой привязаны якоря и слои оркестра.</summary>
    public readonly NetEntity? Source = source;

    /// <summary>Вторая сущность для направленных слоёв и выборки цвета.</summary>
    public readonly NetEntity? Target = target;

    /// <summary>Направление движения или удара в мировых координатах.</summary>
    public readonly Vector2 Movement = movement;

    /// <summary>Игрок, чей клиент мог уже проиграть оркестр предсказанием.</summary>
    public readonly NetEntity? PredictedBy = predictedBy;

    /// <summary>Тик запуска на сервере.</summary>
    public readonly GameTick Tick = tick;

    /// <summary>Различает запуски одного оркестра от одного источника в одном тике.</summary>
    public readonly int PredictionKey = predictionKey;
}
