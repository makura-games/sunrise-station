using Content.Server._Sunrise.TileLayouts;
using Content.Shared.Tag;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Planets;

/// <summary>
/// Содержимое точки интереса.
/// </summary>
[ImplicitDataDefinitionForInheritors]
public abstract partial class PlanetPoiSource;

/// <summary>
/// Одна сущность в центре площадки.
/// </summary>
public sealed partial class EntityPoiSource : PlanetPoiSource
{
    [DataField(required: true)]
    public EntProtoId Prototype;
}

/// <summary>
/// Постройка, нарисованная текстом. Целиком, вместе с углами, должна помещаться в круг площадки.
/// </summary>
public sealed partial class LayoutPoiSource : PlanetPoiSource
{
    [DataField(required: true)]
    public ProtoId<TileLayoutPrototype> Layout;
}

/// <summary>
/// Случайная комната подземелья, которая помещается в круг площадки.
/// </summary>
public sealed partial class RoomPoiSource : PlanetPoiSource
{
    /// <summary>
    /// Подходят комнаты хотя бы с одной из этих меток.
    /// </summary>
    [DataField(required: true)]
    public List<ProtoId<TagPrototype>> Tags = new();
}
