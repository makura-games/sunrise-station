using System.Numerics;
using Content.Shared._Sunrise.Particles.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;

namespace Content.Client._Sunrise.Particles;

/// <summary>
/// Держит оркестры из <see cref="ParticleEmitterComponent"/> включёнными, пока сущность есть на клиенте.
/// </summary>
public sealed partial class ParticleEmitterSystem : EntitySystem
{
    [Dependency] private ParticleOrchestraSystem _orchestra = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private EntityQuery<PhysicsComponent> _physicsQuery = default!;

    private readonly Dictionary<EntityUid, List<ActiveParticleOrchestra>> _active = [];

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ParticleEmitterComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<ParticleEmitterComponent, ComponentShutdown>(OnShutdown);
    }

    public override void Shutdown()
    {
        base.Shutdown();

        foreach (var orchestras in _active.Values)
        {
            foreach (var orchestra in orchestras)
                _orchestra.Stop(orchestra);
        }

        _active.Clear();
    }

    private void OnStartup(Entity<ParticleEmitterComponent> ent, ref ComponentStartup args)
    {
        StopOrchestras(ent);

        // Снаряд появляется уже со скоростью, и первые частицы должны её унаследовать.
        var movement = _physicsQuery.TryComp(ent, out var physics)
            ? _physics.GetMapLinearVelocity(ent, physics)
            : Vector2.Zero;

        List<ActiveParticleOrchestra>? active = null;
        foreach (var specifier in ent.Comp.Orchestras)
        {
            if (_orchestra.Start(specifier, ent, movement: movement) is not { } orchestra)
                continue;

            active ??= new List<ActiveParticleOrchestra>(ent.Comp.Orchestras.Count);
            active.Add(orchestra);
        }

        if (active != null)
            _active[ent] = active;
    }

    private void OnShutdown(Entity<ParticleEmitterComponent> ent, ref ComponentShutdown args)
    {
        StopOrchestras(ent);
    }

    private void StopOrchestras(EntityUid uid)
    {
        if (!_active.Remove(uid, out var orchestras))
            return;

        foreach (var orchestra in orchestras)
            _orchestra.Stop(orchestra);
    }
}
