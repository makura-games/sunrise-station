using Content.Server._Sunrise.Planets;
using Content.Server._Sunrise.Weather;

namespace Content.Server._Sunrise.Missions.Rewards;

/// <summary>
/// До конца раунда предупреждения о буре приходят раньше.
/// </summary>
public sealed partial class StormWarningReward : StationMissionReward
{
    /// <summary>
    /// За сколько до бури экипаж узнаёт о ней.
    /// </summary>
    [DataField(required: true)]
    public TimeSpan Duration;

    public override void Apply(in StationMissionRewardArgs args)
    {
        if (args.EntityManager.System<PlanetSystem>().TryGetStationPlanet(args.Station, out var planet))
            args.EntityManager.System<WeatherScheduleSystem>().SetWarningDuration(planet.Owner, Duration);
    }
}
