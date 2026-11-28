using System.Numerics;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.WorldConversion;

/// <summary>
/// Параметры подготовленного фронта; потребитель может привязать управляемую визуальную волну.
/// </summary>
public sealed class WorldConversionWaveStartedEvent(
    ProtoId<WorldConversionMapPrototype> conversionMap, MapId mapId, Vector2 epicenter,
    float startRadius, float maxRadius, float speed, bool showVisual) : EntityEventArgs
{
    public readonly ProtoId<WorldConversionMapPrototype> ConversionMap = conversionMap;
    public readonly MapId MapId = mapId;
    public readonly Vector2 Epicenter = epicenter;
    public readonly float StartRadius = startRadius;
    public readonly float MaxRadius = maxRadius;
    public readonly float Speed = speed;
    public readonly bool ShowVisual = showVisual;
    public uint VisualWaveId;
}

/// <summary>
/// Продвижение фронта, включая разрешение дополнительных эффектов над сущностями.
/// </summary>
public sealed class WorldConversionWaveAdvancedEvent(
    ProtoId<WorldConversionMapPrototype> conversionMap, MapId mapId, Vector2 epicenter,
    float radiusSquared, bool applyEntityEffects, WorldConversionWorkBudget budget) : EntityEventArgs
{
    public readonly ProtoId<WorldConversionMapPrototype> ConversionMap = conversionMap;
    public readonly MapId MapId = mapId;
    public readonly Vector2 Epicenter = epicenter;
    public readonly float RadiusSquared = radiusSquared;
    public readonly bool ApplyEntityEffects = applyEntityEffects;
    public readonly WorldConversionWorkBudget Budget = budget;
    public bool HasPendingWork;
}

/// <summary>
/// Фронт впервые достиг игрока в текущей операции.
/// </summary>
public sealed class WorldConversionWavePlayerReachedEvent(
    ProtoId<WorldConversionMapPrototype> conversionMap, ICommonSession session) : EntityEventArgs
{
    public readonly ProtoId<WorldConversionMapPrototype> ConversionMap = conversionMap;
    public readonly ICommonSession Session = session;
}

/// <summary>
/// Очередь операции завершена или отменена, временное состояние потребителей следует очистить.
/// </summary>
public sealed class WorldConversionWaveStoppedEvent : EntityEventArgs;

/// <summary>
/// Разум перенесён в сущность, созданную конверсией.
/// </summary>
public sealed class WorldConversionMindTransferredEvent(EntityUid convertedEntity) : EntityEventArgs
{
    public readonly EntityUid ConvertedEntity = convertedEntity;
}
