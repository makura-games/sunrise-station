using Content.Shared.DoAfter;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Utility;

namespace Content.Shared._Sunrise.ItemEnchant;

[Serializable, NetSerializable]
public sealed partial class ItemEnchantDoAfterEvent : SimpleDoAfterEvent;

/// <summary>
/// DoAfter event for applying Ratvar's magic to an item.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class ClockworkEnchantDoAfterEvent : SimpleDoAfterEvent
{
    public readonly string EnchantId;
    public readonly NetEntity TargetItem;

    public ClockworkEnchantDoAfterEvent(string enchantId, NetEntity targetItem)
    {
        EnchantId = enchantId;
        TargetItem = targetItem;
    }
}

/// <summary>
/// DoAfter event for preparing the Touch of Midas ability.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class ClockworkMidasDoAfterEvent : SimpleDoAfterEvent;

/// <summary>
/// DoAfter event for terraforming with a clockwork slab.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class ClockworkSlabReformDoAfterEvent : SimpleDoAfterEvent;

/// <summary>
/// DoAfter event for short range blink teleportation with a clockwork slab.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class ClockworkSlabShortTeleportDoAfterEvent : SimpleDoAfterEvent
{
    public readonly NetCoordinates Destination;

    public ClockworkSlabShortTeleportDoAfterEvent(NetCoordinates destination)
    {
        Destination = destination;
    }
}

/// <summary>
/// DoAfter event for teleporting to a herald beacon.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class ClockworkSlabTeleportDoAfterEvent : SimpleDoAfterEvent
{
    public readonly NetEntity Beacon;

    public ClockworkSlabTeleportDoAfterEvent(NetEntity beacon)
    {
        Beacon = beacon;
    }
}

/// <summary>
/// Raised on an item after an enchantment has been applied.
/// </summary>
[ByRefEvent]
public readonly record struct ItemEnchantedEvent(EntityUid User, string EnchantId);

/// <summary>
/// Raised on an item after an enchantment has expired or been removed.
/// </summary>
[ByRefEvent]
public readonly record struct ItemDisenchantedEvent(EntityUid User);

/// <summary>
/// UI keys for Ratvar magic and enchantment interfaces.
/// </summary>
[Serializable, NetSerializable]
public enum ClockworkMagicUiKey : byte
{
    Key,
    Teleport,
    Disguise,
    MidasChoice,
}

/// <summary>
/// Entry for an available herald beacon destination.
/// </summary>
[Serializable, NetSerializable]
public sealed record ClockworkBeaconEntry(NetEntity Beacon, string Name);

/// <summary>
/// Bound UI state for the clockwork slab teleportation menu.
/// </summary>
[Serializable, NetSerializable]
public sealed class ClockworkTeleportBuiState : BoundUserInterfaceState
{
    public readonly List<ClockworkBeaconEntry> Beacons;

    public ClockworkTeleportBuiState(List<ClockworkBeaconEntry> beacons)
    {
        Beacons = beacons;
    }
}

/// <summary>
/// Sent when the player selects a destination beacon for slab teleportation.
/// </summary>
[Serializable, NetSerializable]
public sealed class ClockworkTeleportSelectMessage : BoundUserInterfaceMessage
{
    public readonly NetEntity Beacon;

    public ClockworkTeleportSelectMessage(NetEntity beacon)
    {
        Beacon = beacon;
    }
}

/// <summary>
/// Entry for an available structure disguise prototype.
/// </summary>
[Serializable, NetSerializable]
public sealed record ClockworkDisguiseEntry(string PrototypeId, string Name);

/// <summary>
/// Bound UI state for structure disguise selection menu.
/// </summary>
[Serializable, NetSerializable]
public sealed class ClockworkDisguiseBuiState : BoundUserInterfaceState
{
    public readonly NetEntity Target;
    public readonly List<ClockworkDisguiseEntry> Disguises;

    public ClockworkDisguiseBuiState(NetEntity target, List<ClockworkDisguiseEntry> disguises)
    {
        Target = target;
        Disguises = disguises;
    }
}

/// <summary>
/// Sent when selecting a disguise prototype for a structure.
/// </summary>
[Serializable, NetSerializable]
public sealed class ClockworkDisguiseSelectMessage : BoundUserInterfaceMessage
{
    public readonly NetEntity Target;
    public readonly string PrototypeId;

    public ClockworkDisguiseSelectMessage(NetEntity target, string prototypeId)
    {
        Target = target;
        PrototypeId = prototypeId;
    }
}

/// <summary>
/// Event raised to convert a silicon/borg into a servant of Ratvar.
/// </summary>
public sealed class ConvertSiliconToClockworkEvent : EntityEventArgs
{
    public readonly EntityUid Target;
    public readonly EntityUid User;

    public ConvertSiliconToClockworkEvent(EntityUid target, EntityUid user)
    {
        Target = target;
        User = user;
    }
}
