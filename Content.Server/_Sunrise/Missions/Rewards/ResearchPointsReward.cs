using Content.Server.Research.Systems;
using Content.Server.Station.Systems;
using Content.Shared.Research.Components;

namespace Content.Server._Sunrise.Missions.Rewards;

/// <summary>
/// Очки исследований на сервер станции.
/// </summary>
public sealed partial class ResearchPointsReward : StationMissionReward
{
    [DataField(required: true)]
    public int Points;

    public override void Apply(in StationMissionRewardArgs args)
    {
        var station = args.EntityManager.System<StationSystem>();
        var servers = args.EntityManager.EntityQueryEnumerator<ResearchServerComponent>();
        while (servers.MoveNext(out var uid, out var server))
        {
            if (station.GetOwningStation(uid) != args.Station)
                continue;

            args.EntityManager.System<ResearchSystem>().ModifyServerPoints(uid, Points, server);
            return;
        }
    }
}
