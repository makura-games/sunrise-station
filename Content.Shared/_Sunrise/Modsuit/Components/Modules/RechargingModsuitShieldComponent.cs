using Content.Shared._Sunrise.Modsuit.Systems.Modules;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Sunrise.Modsuit.Components.Modules;

/// <summary>
/// Метка щита костюма, который перезаряжается и пока не держит удар.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
[Access(typeof(ShieldModsuitModuleSystem))]
public sealed partial class RechargingModsuitShieldComponent : Component
{
    /// <summary>
    /// Время, когда щит снова сможет поглотить удар.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan ReadyTime;
}
