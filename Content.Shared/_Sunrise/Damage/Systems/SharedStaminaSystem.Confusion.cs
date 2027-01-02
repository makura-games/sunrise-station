using Content.Shared._Sunrise.Confusion;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Damage.Systems;

public abstract partial class SharedStaminaSystem
{
    private void ApplySunriseStaminaConfusion(EntityUid target, EntityUid? weapon)
    {
        if (TryComp<ConfusionOnStaminaDamageComponent>(weapon, out var confusion))
            _status.TryUpdateStatusEffectDuration(target, "StatusEffectConfusion", confusion.Duration);
    }
}
