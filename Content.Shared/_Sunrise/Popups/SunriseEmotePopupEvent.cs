using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Popups;

/// <summary>
/// Уведомление об эмоции или анимации без записи в окно чата (например, сальто, прыжок, танец).
/// </summary>
[Serializable, NetSerializable]
public sealed class SunriseEmotePopupEvent(NetEntity source, string message) : EntityEventArgs
{
    public readonly NetEntity Source = source;
    public readonly string Message = message;
}
