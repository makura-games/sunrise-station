using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.WorldConversion;

/// <summary>
/// Event raised on the server to convert an area using <see cref="WorldConversionMapPrototype"/>.
/// </summary>
public sealed class WorldConversionRequestedEvent(
    EntityCoordinates center,
    float radius,
    ProtoId<WorldConversionMapPrototype> mapId) : EntityEventArgs
{
    public readonly EntityCoordinates Center = center;
    public readonly float Radius = radius;
    public readonly ProtoId<WorldConversionMapPrototype> MapId = mapId;
}
