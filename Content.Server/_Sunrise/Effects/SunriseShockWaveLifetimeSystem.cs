using Content.Shared._Sunrise.Effects;
using Robust.Shared.Spawners;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.Effects;

public sealed partial class SunriseShockWaveLifetimeSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MetaDataSystem _metaData = default!;
    [Dependency] private EntityQuery<TimedDespawnComponent> _despawnQuery = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SunriseShockWaveComponent, ComponentStartup>(OnStartup);
    }

    private void OnStartup(Entity<SunriseShockWaveComponent> ent, ref ComponentStartup args)
    {
        if (!_despawnQuery.TryComp(ent, out var despawn))
            return;

        ent.Comp.StartTime = _timing.CurTime - _metaData.GetPauseTime(ent);
        ent.Comp.Duration = despawn.Lifetime;
        Dirty(ent);
    }
}
