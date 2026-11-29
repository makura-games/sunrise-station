using Content.Shared.Damage;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>
/// Зубчатый шлюз, бьющий током и отталкивающий неправедников при попытке прохода.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentPause]
public sealed partial class PinionDoorComponent : Component
{
    /// <summary>
    /// Урон током чужакам.
    /// </summary>
    [DataField]
    public DamageSpecifier ShockDamage = new()
    {
        DamageDict = { { "Heat", 10 } }
    };

    /// <summary>
    /// Длительность паралича чужаков при контакте в секундах.
    /// </summary>
    [DataField]
    public float ParalyzeTime = 2.0f;

    /// <summary>
    /// Задержка между ударами током для предотвращения непрерывного оглушения и повторов анимации.
    /// </summary>
    [DataField]
    public TimeSpan ShockCooldown = TimeSpan.FromSeconds(2.5);

    /// <summary>
    /// Время следующего допустимого удара током по чужаку.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextShockTime = TimeSpan.Zero;

    [DataField]
    public SoundSpecifier? ShockSound = new SoundPathSpecifier("/Audio/Items/Defib/defib_zap.ogg");
}
