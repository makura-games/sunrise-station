using Content.Shared.Weapons.Hitscan.Events;
using Robust.Shared.Maths;

namespace Content.Shared.Weapons.Hitscan.Systems;

public sealed partial class HitscanBasicRaycastSystem
{
    private bool StopHitscanForTimeDilation(EntityUid hitscan, ref HitscanTraceEvent args,
        float maxDistance, float hitDistance, bool hit)
    {
        if (args.SegmentDistance != null)
        {
            args.SegmentHit = hit;
            return !hit;
        }

        var before = new BeforeHitscanRaycastEvent
        {
            FromCoordinates = args.FromCoordinates,
            ShotDirection = args.ShotDirection,
            Gun = args.Gun,
            Shooter = args.Shooter,
            Target = args.Target,
            Hitscan = hitscan,
            MaxDistance = maxDistance,
            HitDistance = hitDistance,
        };
        RaiseLocalEvent(ref before);

        if (before.Cancel)
            return true;

        if (before.TruncateDistance is not { } distance)
            return false;

        FireEffects(args.FromCoordinates, distance, args.ShotDirection.ToAngle(), hitscan, beamOnly: true);
        return true;
    }
}
