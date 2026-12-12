using Content.Shared._Sunrise.Particles;
using Content.Shared.Throwing;

namespace Content.Client._Sunrise.Particles;

/// <summary>
/// Держит оркестры из <see cref="ParticleOnThrownComponent"/> включёнными, пока сущность летит после броска.
/// </summary>
public sealed partial class ParticleOnThrownSystem : EntitySystem
{
    [Dependency] private ParticleOrchestraSystem _orchestra = default!;
    [Dependency] private EntityQuery<ParticleOnThrownComponent> _particleOnThrownQuery = default!;
    [Dependency] private EntityQuery<ThrownItemComponent> _thrownItemQuery = default!;

    private readonly Dictionary<EntityUid, List<ActiveParticleOrchestra>> _active = [];
    private readonly List<EntityUid> _stale = [];

    public override void Shutdown()
    {
        base.Shutdown();

        foreach (var orchestras in _active.Values)
        {
            foreach (var orchestra in orchestras)
                _orchestra.Stop(orchestra);
        }

        _active.Clear();
        _stale.Clear();
    }

    // Приземление не поднимает событий на клиенте, поэтому состояние броска опрашивается каждый кадр.
    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var query = EntityQueryEnumerator<ParticleOnThrownComponent, ThrownItemComponent>();
        while (query.MoveNext(out var uid, out var particleOnThrown, out var thrownItem))
        {
            if (!thrownItem.Landed)
                StartOrchestras((uid, particleOnThrown));
        }

        _stale.Clear();
        foreach (var uid in _active.Keys)
        {
            if (!_particleOnThrownQuery.HasComp(uid) ||
                !_thrownItemQuery.TryComp(uid, out var thrownItem) ||
                thrownItem.Landed)
            {
                _stale.Add(uid);
            }
        }

        foreach (var uid in _stale)
            StopOrchestras(uid);
    }

    private void StartOrchestras(Entity<ParticleOnThrownComponent> ent)
    {
        if (_active.ContainsKey(ent))
            return;

        List<ActiveParticleOrchestra>? active = null;
        foreach (var specifier in ent.Comp.Orchestras)
        {
            if (_orchestra.Start(specifier, ent) is not { } orchestra)
                continue;

            active ??= new List<ActiveParticleOrchestra>(ent.Comp.Orchestras.Count);
            active.Add(orchestra);
        }

        if (active != null)
            _active[ent] = active;
    }

    private void StopOrchestras(EntityUid uid)
    {
        if (!_active.Remove(uid, out var orchestras))
            return;

        foreach (var orchestra in orchestras)
            _orchestra.Stop(orchestra);
    }
}
