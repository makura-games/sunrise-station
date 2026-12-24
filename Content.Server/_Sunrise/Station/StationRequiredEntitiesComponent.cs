using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Station;

/// <summary>
/// Сущности, без которых станция не обойдётся, даже если на её карте их нет.
/// </summary>
[RegisterComponent, Access(typeof(StationRequiredEntitiesSystem))]
public sealed partial class StationRequiredEntitiesComponent : Component
{
    /// <summary>
    /// Нужная сущность и ориентир, рядом с которым она встанет. Среди одинаковых ориентиров выбирается первый на карте.
    /// </summary>
    [DataField(required: true)]
    public Dictionary<EntProtoId, EntProtoId> Landmarks = new();
}
