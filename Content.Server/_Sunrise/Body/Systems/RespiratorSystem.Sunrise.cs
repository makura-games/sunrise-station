using Content.Server.Body.Components;
using Content.Shared._Sunrise.Combat;
using Content.Shared.StatusEffectNew;

// ReSharper disable once CheckNamespace
namespace Content.Server.Body.Systems;

public sealed partial class RespiratorSystem
{
    [Dependency] private StatusEffectsSystem _martialStatuses = default!;

    private bool IsChoked(EntityUid uid, RespiratorComponent respirator)
    {
        return !respirator.HasImmunity && (_martialStatuses.HasStatusEffect(uid, "SunriseMartialBreathless")
            || TryComp<SunriseGrabbedComponent>(uid, out var grab)
            && grab.Stage == SunriseGrabStage.Suffocate);
    }
}
