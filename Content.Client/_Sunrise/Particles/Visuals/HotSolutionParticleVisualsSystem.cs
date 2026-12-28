using Content.Shared._Sunrise.Particles;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;

namespace Content.Client._Sunrise.Particles;

/// <summary>
/// Включает пар над сущностью, пока её раствор достаточно горячий.
/// </summary>
public sealed partial class HotSolutionParticleVisualsSystem : EntitySystem
{
    [Dependency] private ParticleOrchestraSystem _orchestra = default!;
    [Dependency] private SharedSolutionContainerSystem _solution = default!;

    private const float MinimumIntensity = 0.45f;
    private const float IntensityRange = 0.85f;

    /// <summary>Как часто перечитывается температура растворов, в секундах.</summary>
    private const float RefreshInterval = 1f;

    private readonly Dictionary<EntityUid, ActiveParticleOrchestra> _active = [];
    private float _refreshAccumulator;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<HotSolutionParticleVisualsComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<HotSolutionParticleVisualsComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<HotSolutionParticleVisualsComponent, SolutionChangedEvent>(OnSolutionChanged);
    }

    public override void Shutdown()
    {
        base.Shutdown();

        foreach (var orchestra in _active.Values)
            _orchestra.Stop(orchestra);

        _active.Clear();
    }

    // Состояние раствора с сервера не поднимает событие на его владельце, поэтому температура ещё и опрашивается.
    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        _refreshAccumulator += frameTime;
        if (_refreshAccumulator < RefreshInterval)
            return;

        _refreshAccumulator = 0f;
        var query = EntityQueryEnumerator<HotSolutionParticleVisualsComponent>();
        while (query.MoveNext(out var uid, out var visuals))
            Refresh((uid, visuals));
    }

    private void OnStartup(Entity<HotSolutionParticleVisualsComponent> ent, ref ComponentStartup args)
    {
        Refresh(ent);
    }

    private void OnShutdown(Entity<HotSolutionParticleVisualsComponent> ent, ref ComponentShutdown args)
    {
        Stop(ent);
    }

    private void OnSolutionChanged(Entity<HotSolutionParticleVisualsComponent> ent, ref SolutionChangedEvent args)
    {
        if (args.Solution.Comp.Id == ent.Comp.Solution)
            Refresh(ent, args.Solution.Comp.Solution);
    }

    private void Refresh(Entity<HotSolutionParticleVisualsComponent> ent, Solution? solution = null)
    {
        if (solution == null &&
            !_solution.TryGetSolution((ent.Owner, null), ent.Comp.Solution, out _, out solution))
        {
            Stop(ent);
            return;
        }

        if (solution.Volume.Float() <= 0f || solution.Temperature < ent.Comp.MinimumTemperature)
        {
            Stop(ent);
            return;
        }

        var temperatureRange = Math.Max(0.01f, ent.Comp.FullIntensityTemperature - ent.Comp.MinimumTemperature);
        var temperatureFactor = Math.Clamp(
            (solution.Temperature - ent.Comp.MinimumTemperature) / temperatureRange,
            0f,
            1f);
        var intensity = MinimumIntensity + temperatureFactor * IntensityRange;

        if (_active.TryGetValue(ent, out var active))
        {
            _orchestra.UpdateIntensity(active, intensity);
            return;
        }

        if (_orchestra.Start(
                new ParticleOrchestraSpecifier(ent.Comp.Orchestra)
                {
                    Intensity = intensity,
                },
                ent) is { } orchestra)
            _active.Add(ent, orchestra);
    }

    private void Stop(EntityUid uid)
    {
        if (_active.Remove(uid, out var orchestra))
            _orchestra.Stop(orchestra);
    }
}
