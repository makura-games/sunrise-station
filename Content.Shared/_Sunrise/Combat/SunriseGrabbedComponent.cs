using Robust.Shared.GameStates;
using Robust.Shared.Input;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Combat;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class SunriseGrabbedComponent : Component
{
    /// <summary>Текущая стадия захвата.</summary>
    [AutoNetworkedField]
    public SunriseGrabStage Stage;

    /// <summary>Время, после которого можно повторить попытку освобождения.</summary>
    [AutoNetworkedField, AutoPausedField]
    public TimeSpan NextEscape;

    /// <summary>Количество последовательных неудачных попыток освобождения.</summary>
    [AutoNetworkedField]
    public int Failures;

}

[Serializable, NetSerializable]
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
