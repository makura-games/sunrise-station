using Content.Shared.DoAfter;
using Robust.Shared.Map;
using Robust.Shared.Serialization;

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
/// DoAfter event for converting a living cyborg or station AI with Midas Touch.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class ClockworkMidasSiliconDoAfterEvent : SimpleDoAfterEvent;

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
/// DoAfter event for teleporting to an anchored altar of credence.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class ClockworkSlabTeleportDoAfterEvent : SimpleDoAfterEvent
{
    public readonly NetEntity Destination;

    public ClockworkSlabTeleportDoAfterEvent(NetEntity destination)
    {
        Destination = destination;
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
/// Event raised to convert a silicon/borg/AI into a servant of Ratvar.
/// </summary>
public sealed class ConvertSiliconToClockworkEvent : EntityEventArgs
{
    public readonly EntityUid Target;
    public readonly EntityUid User;
    public readonly bool StunBorg;
    public readonly TimeSpan? StunDuration;
    public bool Success;

    public ConvertSiliconToClockworkEvent(EntityUid target, EntityUid user, bool stunBorg = false, TimeSpan? stunDuration = null)
    {
        Target = target;
        User = user;
        StunBorg = stunBorg;
        StunDuration = stunDuration;
    }
}

/// <summary>
/// Server-resolved location label (nearest nav beacon name) for a teleport target altar.
/// </summary>
[ByRefEvent]
public record struct GetClockworkAltarLocationEvent(EntityUid Altar, string? Location = null);
