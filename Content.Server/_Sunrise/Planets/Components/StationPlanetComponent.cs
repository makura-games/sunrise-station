using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Planets.Components;

/// <summary>
/// Станция стоит на планете: карта станции становится поверхностью, описанной в профиле.
/// </summary>
[RegisterComponent, Access(typeof(PlanetSystem))]
public sealed partial class StationPlanetComponent : Component
{
    /// <summary>
    /// Описание планеты.
    /// </summary>
    [DataField(required: true)]
    public ProtoId<PlanetProfilePrototype> Profile;

    /// <summary>
    /// Сид ландшафта и точек интереса. Если не указан, выбирается случайно.
    /// </summary>
    [DataField]
    public int? Seed;

    /// <summary>
    /// Карта планеты.
    /// </summary>
    [ViewVariables]
    public EntityUid? Planet;
}
