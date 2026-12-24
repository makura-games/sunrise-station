using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Missions.Rewards;

/// <summary>
/// Груз, который появляется на паллетах станции.
/// </summary>
public sealed partial class DeliveryReward : StationMissionReward
{
    [DataField(required: true)]
    public List<EntProtoId> Entities = new();

    public override void Apply(in StationMissionRewardArgs args)
    {
        var missions = args.EntityManager.System<StationMissionSystem>();
        foreach (var entity in Entities)
        {
            // Место ищется для каждого груза заново, иначе все они встали бы на один паллет.
            if (missions.TryGetDeliveryPoint(args.Station, out var point))
                args.EntityManager.SpawnEntity(entity, point);
        }
    }
}
