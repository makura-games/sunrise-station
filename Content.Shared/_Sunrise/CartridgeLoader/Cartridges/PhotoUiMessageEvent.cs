using Content.Shared._Sunrise.Photography;
using Content.Shared.CartridgeLoader;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.CartridgeLoader.Cartridges;

/// <summary>
/// Событие сообщения UI фото-картриджа
/// </summary>
[Serializable, NetSerializable]
public sealed class PhotoUiMessageEvent : CartridgeMessageEvent
{
    public readonly PhotoUiAction Action;
    public readonly string? PhotoId;
    public readonly PhotoAim? Aim;

    public PhotoUiMessageEvent(
        PhotoUiAction action,
        string? photoId = null,
        bool? flashEnabled = null,
        PhotoAim? aim = null)
    {
        Action = action;
        Aim = aim;
        PhotoId = photoId;
        FlashEnabled = flashEnabled;
    }

    public bool? FlashEnabled { get; }
}

/// <summary>
/// Действия UI фото-картриджа
/// </summary>
[Serializable, NetSerializable]
public enum PhotoUiAction
{
    CapturePhoto,
    RequestGallery,
    DeletePhoto,
    ToggleFlash
}
