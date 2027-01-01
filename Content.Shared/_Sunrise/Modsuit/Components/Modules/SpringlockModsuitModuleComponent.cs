using Content.Shared._Sunrise.Modsuit.Systems.Modules;
using Content.Shared.Damage;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Sunrise.Modsuit.Components.Modules;

/// <summary>
/// Пружинные замки, которые от попавшей на владельца жидкости или пара срываются и схлопывают костюм вместе с ним.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
[Access(typeof(SpringlockModsuitModuleSystem))]
public sealed partial class SpringlockModsuitModuleComponent : Component
{
    /// <summary>
    /// Время от намокания до срыва замков.
    /// </summary>
    [DataField]
    public TimeSpan SnapDelay = TimeSpan.FromSeconds(4);

    /// <summary>
    /// Урон владельцу при срыве замков. Броня от него не спасает.
    /// </summary>
    [DataField(required: true)]
    public DamageSpecifier Damage = default!;

    /// <summary>
    /// Звук намокших замков.
    /// </summary>
    [DataField]
    public SoundSpecifier? WarningSound = new SoundPathSpecifier("/Audio/Effects/snap.ogg");

    /// <summary>
    /// Звук сорвавшихся замков.
    /// </summary>
    [DataField]
    public SoundSpecifier? SnapSound = new SoundPathSpecifier("/Audio/Effects/hit_kick.ogg");

    /// <summary>
    /// Время, когда замки сорвутся. Пусто, пока они сухие.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan? SnapTime;
}
