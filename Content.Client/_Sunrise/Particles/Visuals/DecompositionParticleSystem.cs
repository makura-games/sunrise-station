using Content.Shared._Sunrise.Particles;
using Content.Shared._Sunrise.Particles.Prototypes;
using Content.Shared.Atmos.Rotting;
using Robust.Shared.Prototypes;

namespace Content.Client._Sunrise.Particles;

/// <summary>
/// Добавляет гниющим сущностям газ и мух.
/// </summary>
public sealed partial class DecompositionParticleSystem : EntitySystem
{
    [Dependency] private ParticleOrchestraSystem _orchestra = default!;

    private static readonly ProtoId<ParticleOrchestraPrototype> DecompositionOrchestra = "DecompositionAmbient";

    private readonly Dictionary<EntityUid, ActiveParticleOrchestra> _active = [];

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<RottingComponent, ComponentStartup>(OnStartup);
        // ComponentShutdown уже занят в SharedRottingSystem, а подписка на пару «компонент — событие» может быть только одна.
        SubscribeLocalEvent<RottingComponent, ComponentRemove>(OnRemove);
    }

    public override void Shutdown()
    {
        base.Shutdown();

        foreach (var orchestra in _active.Values)
            _orchestra.Stop(orchestra);

        _active.Clear();
    }

    private void OnStartup(Entity<RottingComponent> ent, ref ComponentStartup args)
    {
        if (_active.ContainsKey(ent))
            return;

        if (_orchestra.Start(new ParticleOrchestraSpecifier(DecompositionOrchestra), ent) is { } orchestra)
            _active.Add(ent, orchestra);
    }

    private void OnRemove(Entity<RottingComponent> ent, ref ComponentRemove args)
    {
        if (_active.Remove(ent, out var orchestra))
            _orchestra.Stop(orchestra);
    }
}
