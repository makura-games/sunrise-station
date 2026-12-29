using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Photography;

public static class PhotoLimits
{
    public static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(4);
}

/// <summary>
/// Идентификатор кадра и отдельный идентификатор конкретной ссылки на него.
/// Владелец и правила доступа остаются на сервере.
/// </summary>
[Serializable, NetSerializable]
public readonly record struct PhotoLink(Guid Id, Guid Reference);

[Serializable, NetSerializable]
public readonly record struct PhotoEntry(PhotoLink Link, TimeSpan Timestamp);

[Serializable, NetSerializable]
public sealed class RequestPhotoEvent(PhotoLink link, bool cached) : EntityEventArgs
{
    public readonly PhotoLink Link = link;
    public readonly bool Cached = cached;
}

[Serializable, NetSerializable]
public sealed class PhotoReplyEvent(PhotoLink link, bool allowed, byte[]? data) : EntityEventArgs
{
    public readonly PhotoLink Link = link;
    public readonly bool Allowed = allowed;
    public readonly byte[]? Data = data;
}

/// <summary>
/// Сервер сообщает автору, какую ссылку открыть после съёмки.
/// </summary>
[Serializable, NetSerializable]
public sealed class PhotoPreviewEvent(PhotoLink link, bool reload = false) : EntityEventArgs
{
    public readonly PhotoLink Link = link;
    public readonly bool Reload = reload;
}

[Serializable, NetSerializable]
public enum SunriseInstantCameraUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public sealed class SunriseTakePhotoMessage(PhotoAim aim, bool flash) : BoundUserInterfaceMessage
{
    public readonly PhotoAim Aim = aim;
    public readonly bool Flash = flash;
}

[Serializable, NetSerializable]
public sealed class SunriseInstantCameraState(int remaining, TimeSpan readyAt) : BoundUserInterfaceState
{
    public readonly int Remaining = remaining;
    public readonly TimeSpan ReadyAt = readyAt;
}
