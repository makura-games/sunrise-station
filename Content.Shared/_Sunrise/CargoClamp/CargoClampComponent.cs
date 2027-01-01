using Content.Shared.DoAfter;
using Content.Shared.Whitelist;
using Robust.Shared.Audio;
using Robust.Shared.Containers;
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.CargoClamp;

/// <summary>
/// Захват, который поднимает ящики и хранит их в себе, пока их не поставят обратно.
/// </summary>
[RegisterComponent, NetworkedComponent]
[Access(typeof(CargoClampSystem))]
public sealed partial class CargoClampComponent : Component
{
    public const string ContainerId = "cargo_clamp";

    /// <summary>
    /// Что можно поднять захватом.
    /// </summary>
    [DataField(required: true)]
    public EntityWhitelist Whitelist = default!;

    /// <summary>
    /// Сколько ящиков помещается в захват.
    /// </summary>
    [DataField]
    public int Capacity = 3;

    /// <summary>
    /// Время, за которое захват поднимает или ставит ящик.
    /// </summary>
    [DataField]
    public TimeSpan Delay = TimeSpan.FromSeconds(3);

    /// <summary>
    /// Звук работы захвата.
    /// </summary>
    [DataField]
    public SoundSpecifier? Sound = new SoundPathSpecifier("/Audio/Mecha/sound_mecha_hydraulic.ogg", AudioParams.Default.WithVolume(-4f));

    /// <summary>
    /// Поднятые ящики.
    /// </summary>
    [ViewVariables]
    public Container Container = default!;
}

/// <summary>
/// Захват закончил поднимать ящик.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class CargoClampGrabDoAfterEvent : SimpleDoAfterEvent;

/// <summary>
/// Захват закончил ставить ящик.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class CargoClampPlaceDoAfterEvent : DoAfterEvent
{
    /// <summary>
    /// Куда ставят ящик.
    /// </summary>
    [DataField(required: true)]
    public NetCoordinates Location;

    public CargoClampPlaceDoAfterEvent(NetCoordinates location)
    {
        Location = location;
    }

    public override DoAfterEvent Clone()
    {
        return this;
    }
}
