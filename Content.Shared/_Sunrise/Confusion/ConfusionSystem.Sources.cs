using Content.Shared.Flash;
using Content.Shared.Mobs.Components;
using Content.Shared.Slippery;
using Content.Shared.Trigger.Components.Effects;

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
        // В SS13 смятение даёт светошумовая граната (FlashOnTrigger), а не обычная ручная флешка.
        if (ent.Owner != args.Target ||
            args.Used is not { } used ||
            !HasComp<FlashOnTriggerComponent>(used) ||
            !_status.TryGetStatusEffect(ent, SharedFlashSystem.FlashedKey, out var effect) ||
            !_statusEffectQuery.TryComp(effect, out var status) || status.EndEffectTime is not { } end)
            return;

        var duration = TimeSpan.FromSeconds(Math.Clamp((end - _timing.CurTime).TotalSeconds * 2, 0, 10));
        _status.TryUpdateStatusEffectDuration(ent, ConfusionStatusEffect, duration);
    }

    private void OnSlipped(Entity<MobStateComponent> ent, ref SlippedEvent args)
    {
        // В SS13 смятение при поскальзывании даёт только космическая смазка (SuperSlippery).
        if (!args.SuperSlippery)
            return;

        _status.TryUpdateStatusEffectDuration(ent, ConfusionStatusEffect, TimeSpan.FromSeconds(8));
    }
}
