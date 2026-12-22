using Robust.Shared.GameStates;
using Robust.Shared.Input;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Sunrise.Combat;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class SunriseGrabbedComponent : Component
{
    [DataField, AutoNetworkedField]
    public SunriseGrabStage Stage;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan NextEscape;

    [DataField]
    public int Failures;

    [DataField]
    public EntityUid? ExtraHand;
}

public enum SunriseGrabStage : byte
{
    Soft = 1,
    Hard,
    Suffocate,
}

[ByRefEvent]
public record struct SunriseGrabInputEvent(EntityUid Target)
{
    public bool Handled;
}

[KeyFunctions]
public static class SunriseCombatKeys
{
    public static readonly BoundKeyFunction ResistGrab = "ResistGrab";
}
