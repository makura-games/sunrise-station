using Content.Shared._Sunrise.Effects;

namespace Content.Server._Sunrise.Effects;

/// <summary>Показывает волну после выполнения штатного ЭМИ-триггера.</summary>
public sealed partial class SunriseEmpWaveSystem : EntitySystem
{
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedSunriseExpandingWaveSystem _expandingWave = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<EmpOnTriggerCompletedEvent>(OnEmpCompleted);
    }

    private void OnEmpCompleted(ref EmpOnTriggerCompletedEvent args)
    {
        if (!TerminatingOrDeleted(args.Target))
            _expandingWave.SpawnEmpWave(_transform.GetMapCoordinates(args.Target), args.Range);
    }
}
