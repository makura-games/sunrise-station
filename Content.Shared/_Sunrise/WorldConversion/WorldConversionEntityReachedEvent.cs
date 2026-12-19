using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.WorldConversion;

public enum WorldConversionEntityResult : byte
{
    Protected,
    AlreadyConverted,
    Replaced,
    NoAnalogue,
}

/// <summary>Бюджетируемое уведомление о сущности, достигнутой фронтом.</summary>
public sealed class WorldConversionEntityReachedEvent(
    EntityUid entity,
    ProtoId<WorldConversionMapPrototype> conversionMap,
    WorldConversionEntityResult result,
    bool applyEntityEffects) : EntityEventArgs
{
    public readonly EntityUid Entity = entity;
    public readonly ProtoId<WorldConversionMapPrototype> ConversionMap = conversionMap;
    public readonly WorldConversionEntityResult Result = result;
    public readonly bool ApplyEntityEffects = applyEntityEffects;

    /// <summary>Обработчик выполнил дорогую игровую конверсию, а не только окраску окружения.</summary>
    public bool HasExpensiveEffects;

    /// <summary>Локальные замеры окраски для итогового профиля волны, в тиках Stopwatch.</summary>
    public long LightProcessingTicks;
    public long TintProcessingTicks;
}
