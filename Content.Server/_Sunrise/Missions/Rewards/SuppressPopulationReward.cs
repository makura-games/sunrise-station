using Content.Server._Sunrise.Planets;
using Content.Server._Sunrise.Planets.Population;

namespace Content.Server._Sunrise.Missions.Rewards;

/// <summary>
/// Новые животные какое-то время не появляются возле станции.
/// </summary>
public sealed partial class SuppressPopulationReward : StationMissionReward
{
    /// <summary>
    /// Расстояние в тайлах от корпуса станции, ближе которого никто не появится.
    /// </summary>
    [DataField(required: true)]
    public float Distance;

    /// <summary>
    /// Сколько длится передышка.
    /// </summary>
    [DataField(required: true)]
    public TimeSpan Duration;

    public override void Apply(in StationMissionRewardArgs args)
    {
        if (args.EntityManager.System<PlanetSystem>().TryGetStationPlanet(args.Station, out var planet))
            args.EntityManager.System<PlanetPopulationSystem>().Suppress(planet.Owner, Distance, Duration);
    }
}
