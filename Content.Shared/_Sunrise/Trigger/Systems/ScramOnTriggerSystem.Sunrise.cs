using Content.Shared.Popups;
using Content.Shared.Trigger.Components.Effects;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Trigger.Systems;

public sealed partial class ScramOnTriggerSystem
{
    [Dependency] private SharedPopupSystem _popup = default!;

    private void PopupTeleportFailure(Entity<ScramOnTriggerComponent> ent, EntityUid target)
    {
        if (ent.Comp.FailurePopup is { } popup)
            _popup.PopupEntity(Loc.GetString(popup), target, target);
    }
}
