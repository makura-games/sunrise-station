using Content.Server._Sunrise.Missions.Components;
using Content.Server._Sunrise.OreVents;

namespace Content.Server._Sunrise.Missions.Targets;

/// <summary>
/// Засчитывает рудные жилы, которые вскрыли и отстояли.
/// </summary>
public sealed partial class MissionTargetVentTappedSystem : EntitySystem
{
    [Dependency] private StationMissionSystem _missions = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<MissionTargetVentTappedComponent, OreVentTappedEvent>(OnTapped);
    }

    private void OnTapped(Entity<MissionTargetVentTappedComponent> ent, ref OreVentTappedEvent args)
    {
        _missions.AddParticipants(ent, args.Defenders);
        _missions.CompleteTarget(ent);
    }
}
