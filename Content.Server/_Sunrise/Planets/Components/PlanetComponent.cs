using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Planets.Components;

/// <summary>
/// Карта, которую <see cref="PlanetSystem"/> превратил в планету со станцией.
/// </summary>
[RegisterComponent]
[Access(typeof(PlanetSystem), typeof(PlanetPoiSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class PlanetComponent : Component
{
    /// <summary>
    /// Описание, по которому создана планета.
    /// </summary>
    [ViewVariables]
    public ProtoId<PlanetProfilePrototype> Profile;

    /// <summary>
    /// Сид ландшафта и расстановки точек интереса.
    /// </summary>
    [ViewVariables]
    public int Seed;

    /// <summary>
    /// Станция, ради которой создана планета. Пусто, если станции больше нет.
    /// </summary>
    [ViewVariables]
    public EntityUid? Station;

    /// <summary>
    /// Прямоугольник главной сетки станции в тайлах карты. От него считаются все расстояния.
    /// </summary>
    [ViewVariables]
    public Box2i Bounds;

    /// <summary>
    /// Точки интереса. До <see cref="PlanetGeneratedEvent"/> часть из них ещё только запланирована,
    /// и сущностей у них нет.
    /// </summary>
    [ViewVariables]
    public List<PlanetPoi> Pois = new();

    /// <summary>
    /// Карта с сетками, которые не поместились в границы планеты. Живёт и стоит на паузе вместе с планетой.
    /// </summary>
    [ViewVariables]
    public EntityUid? DetachedMap;
}
