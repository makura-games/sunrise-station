using Content.Server.Lathe;
using Content.Server.Lathe.Components;
using Content.Shared._Sunrise.Lathe;
using Content.Shared.Lathe;
using Content.Shared.Power;

namespace Content.Server._Sunrise.Lathe;

public sealed class SunriseLatheProgressSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<SunriseLatheProgressComponent, LatheStartPrintingEvent>(OnLatheStartPrinting);
        SubscribeLocalEvent<SunriseLatheProgressComponent, PowerChangedEvent>(OnPowerChanged, after: [typeof(LatheSystem)]);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<SunriseLatheProgressComponent, LatheComponent>();
        while (query.MoveNext(out var uid, out var progress, out var lathe))
        {
            if (progress.State == SunriseLatheProgressState.Idle || lathe.CurrentRecipe != null)
                continue;

            progress.State = SunriseLatheProgressState.Idle;
            Dirty(uid, progress);
        }
    }

    private void OnLatheStartPrinting(Entity<SunriseLatheProgressComponent> ent, ref LatheStartPrintingEvent args)
    {
        if (!TryComp<LatheProducingComponent>(ent, out var producing))
            return;

        ent.Comp.StartTime = producing.StartTime;
        ent.Comp.EndTime = producing.StartTime + producing.ProductionLength;
        ent.Comp.State = SunriseLatheProgressState.Running;
        Dirty(ent);
    }

    private void OnPowerChanged(Entity<SunriseLatheProgressComponent> ent, ref PowerChangedEvent args)
    {
        if (!args.Powered && ent.Comp.State == SunriseLatheProgressState.Running)
        {
            ent.Comp.State = SunriseLatheProgressState.Interrupted;
            Dirty(ent);
        }
    }
}
