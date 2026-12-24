using Content.Shared._Sunrise.Modsuit.Systems;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Sunrise.Modsuit.Components;

/// <summary>
/// Есть у костюма, пока его детали герметизируются или разгерметизируются по очереди.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
[Access(typeof(SharedModsuitSystem))]
public sealed partial class ActiveModsuitSealComponent : Component
{
    /// <summary>
    /// Время, когда сменится состояние следующей детали.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan NextStep;
}
