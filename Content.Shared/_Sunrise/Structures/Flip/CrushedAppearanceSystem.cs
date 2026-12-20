using Robust.Shared.Network;
using Robust.Shared.Timing;

namespace Content.Shared._Sunrise.Structures.Flip;

public sealed partial class CrushedAppearanceSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private IGameTiming _timing = default!;

    public void Apply(EntityUid victim, TimeSpan duration)
    {
        if (!_net.IsServer || TerminatingOrDeleted(victim) || duration <= TimeSpan.Zero)
            return;

        var crushed = EnsureComp<CrushedAppearanceComponent>(victim);
        crushed.EndTime = _timing.CurTime + duration;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (!_net.IsServer)
            return;

        var query = EntityQueryEnumerator<CrushedAppearanceComponent>();
        while (query.MoveNext(out var uid, out var crushed))
        {
            if (_timing.CurTime >= crushed.EndTime)
                RemCompDeferred<CrushedAppearanceComponent>(uid);
        }
    }
}
