namespace Content.Server._Sunrise.Planets.Components;

/// <summary>
/// На планете ещё не все начальные точки интереса на месте.
/// </summary>
[RegisterComponent, Access(typeof(PlanetPoiSystem))]
public sealed partial class ActivePlanetGenerationComponent : Component
{
    /// <summary>
    /// Точки, для которых уже выбрано место. Они же записаны в <see cref="PlanetComponent.Pois"/>.
    /// </summary>
    [ViewVariables]
    public Queue<PlanetPoi> Pending = new();
}
