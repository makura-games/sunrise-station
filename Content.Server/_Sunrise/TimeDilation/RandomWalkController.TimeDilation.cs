using Content.Server.Physics.Components;
using Content.Shared._Sunrise.TimeDilation;

namespace Content.Server.Physics.Controllers;

internal sealed partial class RandomWalkController
{
    [Dependency] private SharedTimeDilationSystem _timeDilation = default!;

    private bool DelayRandomWalk(EntityUid uid, RandomWalkComponent walk, float frameTime)
    {
        var speed = _timeDilation.GetTimerSpeed(uid);
        if (speed == 1f)
            return false;

        // Метод вызывается на каждом подшаге физики. Учитываем только время этого подшага.
        walk.NextStepTime += TimeSpan.FromSeconds(frameTime * (1f - speed));
        return speed == 0f;
    }

    private float GetWalkTimeSpeed(EntityUid uid) => _timeDilation.GetTimerSpeed(uid);
}
