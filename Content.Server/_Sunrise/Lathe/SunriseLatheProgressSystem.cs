using Content.Server.Lathe;
using Content.Server.Lathe.Components;
using Content.Shared._Sunrise.Lathe;
using Content.Shared.Lathe;
using Content.Shared.Power;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.Lathe;

public sealed partial class SunriseLatheProgressSystem : EntitySystem
{
    // Эта часть системы отслеживает производство и срок отображения прерывания; InterruptedUntil клиенту не передаётся.
    private static readonly TimeSpan InterruptedDisplayDuration = TimeSpan.FromSeconds(2);

    [Dependency] private IGameTiming _timing = default!;

    /// <summary>
    /// Регистрирует обработчики начала печати и изменения питания принтера.
    /// </summary>
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<SunriseLatheProgressComponent, LatheStartPrintingEvent>(OnLatheStartPrinting);
        SubscribeLocalEvent<SunriseLatheProgressComponent, PowerChangedEvent>(OnPowerChanged, after: [typeof(LatheSystem)]);
    }

    /// <summary>
    /// Сбрасывает состояние печати, если рецепт завершился, либо истёк срок отображения прерывания.
    /// </summary>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var currentTime = _timing.CurTime;
        var query = EntityQueryEnumerator<SunriseLatheProgressComponent, LatheComponent>();
        while (query.MoveNext(out var uid, out var progress, out var lathe))
        {
            var shouldReset = progress.State switch
            {
                SunriseLatheProgressState.Running => lathe.CurrentRecipe == null,
                SunriseLatheProgressState.Interrupted => currentTime >= progress.InterruptedUntil,
                _ => false,
            };

            if (!shouldReset)
                continue;

            progress.State = SunriseLatheProgressState.Idle;
            progress.InterruptedUntil = default;
            Dirty(uid, progress);
        }
    }

    private void OnLatheStartPrinting(Entity<SunriseLatheProgressComponent> ent, ref LatheStartPrintingEvent args)
    {
        if (!TryComp<LatheProducingComponent>(ent, out var producing))
            return;

        ent.Comp.StartTime = producing.StartTime;
        ent.Comp.EndTime = producing.StartTime + producing.ProductionLength;
        ent.Comp.InterruptedUntil = default;
        ent.Comp.State = SunriseLatheProgressState.Running;
        Dirty(ent);
    }

    private void OnPowerChanged(Entity<SunriseLatheProgressComponent> ent, ref PowerChangedEvent args)
    {
        if (!args.Powered && ent.Comp.State == SunriseLatheProgressState.Running)
        {
            ent.Comp.InterruptedUntil = _timing.CurTime + InterruptedDisplayDuration;
            ent.Comp.State = SunriseLatheProgressState.Interrupted;
            Dirty(ent);
        }
    }
}
