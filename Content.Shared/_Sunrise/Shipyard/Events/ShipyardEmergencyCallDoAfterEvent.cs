using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Shipyard.Events;

/// <summary>
/// Завершение разговора с диспетчером; ссылки фиксируют выбранный шаттл до начала вызова.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class ShipyardEmergencyCallDoAfterEvent : DoAfterEvent
{
    [DataField]
    public NetEntity Console;

    [DataField]
    public NetEntity Shuttle;

    public override DoAfterEvent Clone() => new ShipyardEmergencyCallDoAfterEvent { Console = Console, Shuttle = Shuttle };
}
