using Content.Shared._Sunrise.ItemEnchant;
using Robust.Shared.Prototypes;
using Content.Shared.DoAfter;
using Robust.Shared.Map;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.ClockworkCult.ItemEnchant;

/// <summary>Передаёт серверу личное сообщение о подготовке магии.</summary>
public sealed record ClockworkPreparationMessageEvent(EntityUid User, string Message);

/// <summary>
/// Завершение наложения чар Ратвара на предмет.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class ClockworkEnchantDoAfterEvent : SimpleDoAfterEvent
{
    public readonly ProtoId<ItemEnchantPrototype> EnchantId;
    public ClockworkEnchantDoAfterEvent(ProtoId<ItemEnchantPrototype> enchantId)
    {
        EnchantId = enchantId;
    }
}

/// <summary>
/// Завершение подготовки касания Мидаса.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class ClockworkMidasDoAfterEvent : SimpleDoAfterEvent;

/// <summary>
/// Завершение обращения живого борга или ИИ касанием Мидаса.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class ClockworkMidasSiliconDoAfterEvent : SimpleDoAfterEvent;

/// <summary>
/// Завершение ближнего телепорта плитой.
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
/// Завершение телепорта к закреплённому алтарю.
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
/// Ключи интерфейсов магии Ратвара.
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
/// Запрос обращения силикона в слугу Ратвара.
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
/// Название местоположения алтаря по ближайшему навигационному маяку.
/// </summary>
[ByRefEvent]
public record struct GetClockworkAltarLocationEvent(EntityUid Altar, string? Location = null);
