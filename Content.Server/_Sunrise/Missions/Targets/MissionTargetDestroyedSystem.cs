using Content.Server._Sunrise.Encounters;
using Content.Server._Sunrise.Missions.Components;
using Content.Shared.Mobs;

namespace Content.Server._Sunrise.Missions.Targets;

/// <summary>
/// Засчитывает цели, которые нужно уничтожить.
/// </summary>
public sealed partial class MissionTargetDestroyedSystem : EntitySystem
{
    [Dependency] private StationMissionSystem _missions = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<MissionTargetDestroyedComponent, MobStateChangedEvent>(OnMobStateChanged);
        SubscribeLocalEvent<MissionTargetDestroyedComponent, BossDefeatedEvent>(OnBossDefeated);
        SubscribeLocalEvent<MissionTargetDestroyedComponent, EntityTerminatingEvent>(OnTerminating);
    }

    private void OnMobStateChanged(Entity<MissionTargetDestroyedComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState == MobState.Dead)
            _missions.CompleteTarget(ent);
    }

    private void OnBossDefeated(Entity<MissionTargetDestroyedComponent> ent, ref BossDefeatedEvent args)
    {
        _missions.AddParticipants(ent, args.Participants);
        _missions.CompleteTarget(ent);
    }

    private void OnTerminating(Entity<MissionTargetDestroyedComponent> ent, ref EntityTerminatingEvent args)
    {
        // Вместе со своей картой цель просто исчезает, её никто не уничтожал.
        if (!TerminatingOrDeleted(Transform(ent).MapUid))
            _missions.CompleteTarget(ent);
    }
}
