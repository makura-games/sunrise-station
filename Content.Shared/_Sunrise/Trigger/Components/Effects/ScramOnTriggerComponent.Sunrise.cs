using Robust.Shared.GameStates;
using Robust.Shared.Localization;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Trigger.Components.Effects;

public sealed partial class ScramOnTriggerComponent
{
    [DataField, AutoNetworkedField]
    public LocId? FailurePopup;
}
