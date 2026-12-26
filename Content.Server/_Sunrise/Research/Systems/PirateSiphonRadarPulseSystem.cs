using Content.Server._Sunrise.Research.Components;
using Content.Shared.Shuttles.Components;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.Research.Systems;

/// <summary>
/// Меняет размер сигнала сифона в состоянии радаров в течение первых десяти секунд.
/// </summary>
public sealed partial class PirateSiphonRadarPulseSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;

    private static readonly TimeSpan PulseDuration = TimeSpan.FromSeconds(10);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PirateSiphonRadarPulseComponent, MapInitEvent>(OnMapInit);
    }

    private void OnMapInit(Entity<PirateSiphonRadarPulseComponent> ent, ref MapInitEvent args)
    {
        if (!TryComp<RadarBlipComponent>(ent, out var blip))
            return;

        ent.Comp.BaseScale = blip.Scale;
        ent.Comp.EndsAt = _timing.CurTime + PulseDuration;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<PirateSiphonRadarPulseComponent, RadarBlipComponent>();
        while (query.MoveNext(out var uid, out var pulse, out var blip))
        {
            var remaining = (pulse.EndsAt - _timing.CurTime).TotalSeconds;
            if (remaining <= 0)
            {
                blip.Scale = pulse.BaseScale;
                RemCompDeferred<PirateSiphonRadarPulseComponent>(uid);
                continue;
            }

            var elapsed = PulseDuration.TotalSeconds - remaining;
            var wave = Math.Sin(Math.PI * elapsed);
            blip.Scale = pulse.BaseScale * (1f + 1.5f * (float) (wave * wave));
        }
    }
}
