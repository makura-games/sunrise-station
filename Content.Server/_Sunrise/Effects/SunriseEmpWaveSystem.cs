using Content.Shared._Sunrise.Effects;
using Content.Shared.Trigger;
using Content.Shared.Trigger.Components.Effects;
using Content.Shared.Trigger.Systems;
using Robust.Shared.Map;

namespace Content.Server._Sunrise.Effects;

/// <summary>
/// Перехватывает срабатывание <see cref="EmpOnTriggerComponent"/> через маркер <see cref="SunriseEmpWaveSourceComponent"/>
/// и запускает универсальную ЭМИ-волну с точным радиусом триггера.
/// </summary>
public sealed partial class SunriseEmpWaveSystem : EntitySystem
{
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedSunriseExpandingWaveSystem _expandingWave = default!;
    [Dependency] private EntityQuery<EmpOnTriggerComponent> _empTriggerQuery = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<EmpOnTriggerComponent, ComponentStartup>(OnEmpTriggerStartup);
        SubscribeLocalEvent<EmpOnTriggerComponent, ComponentShutdown>(OnEmpTriggerShutdown);
        SubscribeLocalEvent<SunriseEmpWaveSourceComponent, TriggerEvent>(
            OnEmpOnTrigger,
            after: new[] { typeof(EmpOnTriggerSystem) },
            before: new[] { typeof(TriggerSystem) });
    }

    private void OnEmpTriggerStartup(Entity<EmpOnTriggerComponent> ent, ref ComponentStartup args)
    {
        EnsureComp<SunriseEmpWaveSourceComponent>(ent);
    }

    private void OnEmpTriggerShutdown(Entity<EmpOnTriggerComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            RemCompDeferred<SunriseEmpWaveSourceComponent>(ent);
    }

    private void OnEmpOnTrigger(Entity<SunriseEmpWaveSourceComponent> ent, ref TriggerEvent args)
    {
        if (!_empTriggerQuery.TryGetComponent(ent, out var empTrigger))
            return;

        if (args.Key != null && !empTrigger.KeysIn.Contains(args.Key))
            return;

        var target = empTrigger.TargetUser ? args.User : ent.Owner;
        if (target is not { } uid || TerminatingOrDeleted(uid))
            return;

        if (empTrigger.Range <= Content.Shared._Sunrise.Effects.SunriseWaveLimits.MinimumRadius)
            return;

        var mapCoords = _transform.GetMapCoordinates(uid);
        if (mapCoords.MapId == MapId.Nullspace)
            return;

        _expandingWave.SpawnEmpWave(mapCoords, empTrigger.Range);
    }
}
