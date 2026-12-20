using Content.Shared._Sunrise.TimeDilation;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.Prototypes;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Nutrition.EntitySystems;

public abstract partial class SatiationSystem
{
    [Dependency] private SharedTimeDilationSystem _timeDilation = default!;
    [Dependency] private MetaDataSystem _metaData = default!;

    public override void Initialize()
    {
        base.Initialize();
        UpdatesAfter.Add(typeof(SharedTimeDilationSystem));
        SubscribeLocalEvent<SatiationComponent, EntityUnpausedEvent>(OnSatiationUnpaused);
    }

    private TimeSpan GetSatiationTime(EntityUid uid) => _timing.CurTime - _metaData.GetPauseTime(uid);

    private bool TryUpdateSatiationTimeDilation(
        Entity<SatiationComponent> entity,
        Satiation satiation,
        SatiationPrototype proto,
        float speed)
    {
        if (satiation.TimerSpeed == speed)
            return false;

        // Сначала фиксируем значение, рассчитанное по прежней скорости.
        SetAuthoritativeValue(entity, satiation, proto, CalculateCurrentValue(entity, satiation, proto));
        return true;
    }

    private void OnSatiationUnpaused(Entity<SatiationComponent> entity, ref EntityUnpausedEvent args)
    {
        foreach (var satiation in entity.Comp.Satiations.Values)
        {
            satiation.LastAuthoritativeChangeTime += args.PausedTime;
            satiation.NextChangeRateModUpdateTime += args.PausedTime;
            satiation.NextAlertUpdateTime += args.PausedTime;
        }

        // Производные эффекты заново вычисляют сроки достижения своих порогов.
        foreach (var type in entity.Comp.Satiations.Keys)
        {
            var update = new SatiationUpdateEvent(type);
            RaiseLocalEvent(entity, ref update);
        }

        DirtyField(entity.AsNullable(), SatiationComponent.SatiationFieldName);
    }
}
