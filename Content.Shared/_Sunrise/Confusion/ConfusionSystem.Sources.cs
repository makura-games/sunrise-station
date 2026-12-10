using Content.Shared.Flash;
using Content.Shared.Mobs.Components;
using Content.Shared.Slippery;

namespace Content.Shared._Sunrise.Confusion;

public sealed partial class ConfusionSystem
{
    private void InitializeSources()
    {
        SubscribeLocalEvent<MobStateComponent, AfterFlashedEvent>(OnFlashed);
        SubscribeLocalEvent<MobStateComponent, SlippedEvent>(OnSlipped);
    }

    private void OnFlashed(Entity<MobStateComponent> ent, ref AfterFlashedEvent args)
    {
        // Событие также приходит пользователю вспышки; смятение получает только её цель.
        if (ent.Owner != args.Target ||
            !_status.TryGetStatusEffect(ent, SharedFlashSystem.FlashedKey, out var effect) ||
            !_statusEffectQuery.TryComp(effect, out var status) || status.EndEffectTime is not { } end)
            return;

        var duration = TimeSpan.FromSeconds(Math.Clamp((end - _timing.CurTime).TotalSeconds * 2, 0, 10));
        _status.TryUpdateStatusEffectDuration(ent, "StatusEffectConfusion", duration);
    }

    private void OnSlipped(Entity<MobStateComponent> ent, ref SlippedEvent args)
    {
        _status.TryUpdateStatusEffectDuration(ent, "StatusEffectConfusion", TimeSpan.FromSeconds(8));
    }
}
