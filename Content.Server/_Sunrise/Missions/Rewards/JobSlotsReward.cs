using Content.Server.Station.Components;
using Content.Server.Station.Systems;
using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Missions.Rewards;

/// <summary>
/// Дополнительные места для тех, кто прилетит на станцию посреди смены.
/// </summary>
public sealed partial class JobSlotsReward : StationMissionReward
{
    /// <summary>
    /// Сколько мест добавить каждой профессии.
    /// </summary>
    [DataField(required: true)]
    public Dictionary<ProtoId<JobPrototype>, int> Slots = new();

    public override void Apply(in StationMissionRewardArgs args)
    {
        if (!args.EntityManager.TryGetComponent<StationJobsComponent>(args.Station, out var stationJobs))
            return;

        var jobs = args.EntityManager.System<StationJobsSystem>();
        foreach (var (job, amount) in Slots)
        {
            jobs.TryAdjustJobSlot(args.Station, job.Id, amount, createSlot: true, stationJobs: stationJobs);
        }
    }
}
