using Content.Shared._Sunrise.TimeDilation;
using Content.Shared.Body;
using Content.Shared.Body.Components;

namespace Content.Shared.Metabolism;

public sealed partial class MetabolizerSystem
{
    [Dependency] private EntityQuery<MetabolizerComponent> _dilatedMetabolizers = default!;

    public override void Initialize()
    {
        base.Initialize();
        UpdatesAfter.Add(typeof(SharedTimeDilationSystem));
        SubscribeLocalEvent<BodyComponent, TimeDilationTimerTickEvent>(OnBodyTimeTick);
        SubscribeLocalEvent<MetabolizerComponent, TimeDilationTimerTickEvent>(OnMetabolizerTimeTick);
    }

    private void OnBodyTimeTick(Entity<BodyComponent> body, ref TimeDilationTimerTickEvent args)
    {
        foreach (var organ in _body.EnumerateOrgans<MetabolizerComponent>(body.Owner, _dilatedMetabolizers))
            DelayMetabolism((organ.Owner, organ.Comp2), args.Speed);
    }

    private void OnMetabolizerTimeTick(Entity<MetabolizerComponent> ent, ref TimeDilationTimerTickEvent args)
    {
        // Установленные органы получают поправку вместе с телом.
        if (!_organQuery.TryComp(ent, out var organ) || organ.Body == null)
            DelayMetabolism(ent, args.Speed);
    }

    private void DelayMetabolism(Entity<MetabolizerComponent> ent, float speed)
    {
        if (Paused(ent.Owner))
            return;

        ent.Comp.NextUpdate += _gameTiming.TickPeriod * (1f - speed);
        Dirty(ent);
    }
}
