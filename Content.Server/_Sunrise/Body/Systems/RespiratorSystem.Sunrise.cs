using Content.Server.Body.Components;
using Content.Shared._Sunrise.Combat;

// ReSharper disable once CheckNamespace
namespace Content.Server.Body.Systems;

public sealed partial class RespiratorSystem
{
    private bool IsChoked(EntityUid uid, RespiratorComponent respirator)
    {
        return !respirator.HasImmunity && TryComp<SunriseGrabbedComponent>(uid, out var grab)
            && grab.Stage == SunriseGrabStage.Suffocate;
    }
}
