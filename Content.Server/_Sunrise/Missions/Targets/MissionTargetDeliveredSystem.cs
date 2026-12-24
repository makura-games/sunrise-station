using Content.Server._Sunrise.Missions.Components;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.Missions.Targets;

/// <summary>
/// Засчитывает цели, которые оказались на станции.
/// </summary>
public sealed partial class MissionTargetDeliveredSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private StationMissionSystem _missions = default!;

    private static readonly TimeSpan UpdateInterval = TimeSpan.FromSeconds(1);

    private TimeSpan _nextUpdate;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_timing.CurTime < _nextUpdate)
            return;

        _nextUpdate = _timing.CurTime + UpdateInterval;

        var targets = EntityQueryEnumerator<
            MissionTargetDeliveredComponent,
            MissionTargetComponent,
            TransformComponent>();
        while (targets.MoveNext(out var uid, out _, out var target, out var xform))
        {
            if (!target.Completed && !_mobState.IsDead(uid) && _missions.IsOnStation(xform, target.Station))
                _missions.CompleteTarget(uid);
        }
    }
}
