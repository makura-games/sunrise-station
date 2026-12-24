namespace Content.Server._Sunrise.Planets.Population;

/// <summary>
/// Животное, которое считается населением планеты. Мёртвые и запертые в контейнере эту метку теряют.
/// </summary>
[RegisterComponent, UnsavedComponent, Access(typeof(PlanetPopulationSystem))]
public sealed partial class PlanetAnimalComponent : Component
{
    /// <summary>
    /// Карта, которую оно населяет.
    /// </summary>
    [ViewVariables]
    public EntityUid Map;

    /// <summary>
    /// Зона, в которой оно появилось.
    /// </summary>
    [ViewVariables]
    public string Zone = string.Empty;
}
