using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.WorldConversion;

/// <summary>Запрашивает бюджетную волну от эпицентра; Started сообщает, принят ли запрос.</summary>
public sealed class WorldConversionWaveRequestedEvent(
    EntityCoordinates center,
    ProtoId<WorldConversionMapPrototype> mapId,
    WorldConversionWaveSettings? settings = null,
    EntityUid? user = null) : EntityEventArgs
{
    public readonly EntityCoordinates Center = center;
    public readonly ProtoId<WorldConversionMapPrototype> MapId = mapId;
    public readonly WorldConversionWaveSettings? Settings = settings;
    public readonly EntityUid? User = user;
    public bool Started;
}

/// <summary>
/// Серверное событие запроса конверсии области по карте <see cref="WorldConversionMapPrototype"/>.
/// </summary>
public sealed class WorldConversionRequestedEvent(
    EntityCoordinates center,
    float radius,
    ProtoId<WorldConversionMapPrototype> mapId,
    bool playEffect = true) : EntityEventArgs
{
    public readonly EntityCoordinates Center = center;
    public readonly float Radius = radius;
    public readonly ProtoId<WorldConversionMapPrototype> MapId = mapId;
    public readonly bool PlayEffect = playEffect;
}
