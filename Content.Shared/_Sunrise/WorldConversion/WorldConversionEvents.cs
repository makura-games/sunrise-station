using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.WorldConversion;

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
