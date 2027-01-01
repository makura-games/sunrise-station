using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.JoinNotices;

/// <summary>
/// Периодичность показа входного уведомления игроку.
/// </summary>
[Serializable, NetSerializable]
public enum JoinNoticeFrequency : byte
{
    /// <summary>
    /// Показать один раз; покажется снова, если изменится содержимое уведомления.
    /// </summary>
    OncePerContent,

    /// <summary>
    /// Показывать до тех пор, пока игрок не отметит «Не показывать снова» (сбрасывается при изменении содержимого).
    /// </summary>
    UntilDismissed,

    /// <summary>
    /// Показать один раз за текущую сессию клиента.
    /// </summary>
    OncePerSession,

    /// <summary>
    /// Показывать при каждом входе в подходящее состояние.
    /// </summary>
    Always
}
