using Content.Shared._Sunrise.Modsuit.Systems.Modules;
using Content.Shared.FixedPoint;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Sunrise.Modsuit.Components.Modules;

/// <summary>
/// Модуль, который полностью поглощает один удар, а затем перезаряжается.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
[Access(typeof(ShieldModsuitModuleSystem))]
public sealed partial class ShieldModsuitModuleComponent : Component
{
    /// <summary>
    /// Время без попаданий, за которое щит восстанавливается.
    /// </summary>
    [DataField]
    public TimeSpan RechargeDelay = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Урон, который щит гасит, не разряжаясь.
    /// </summary>
    [DataField]
    public FixedPoint2 FreeDamage = 3;

    /// <summary>
    /// Расход заряда костюма на одно поглощение в джоулях.
    /// </summary>
    [DataField]
    public float BlockCost = 7f;

    /// <summary>
    /// Звук поглощения удара.
    /// </summary>
    [DataField]
    public SoundSpecifier? BlockSound = new SoundPathSpecifier("/Audio/_Sunrise/Machines/energyshield_parry.ogg");

    /// <summary>
    /// Звук разрядки щита.
    /// </summary>
    [DataField]
    public SoundSpecifier? BreakSound = new SoundPathSpecifier("/Audio/_Sunrise/Machines/energyshield_down.ogg");

    /// <summary>
    /// Время, когда щит снова сможет поглотить удар.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan ReadyTime;
}
