using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.JoinNotices;

/// <summary>
/// Прототип универсального входного уведомления, показываемого игроку через общую очередь входных окон.
/// </summary>
[Prototype]
public sealed partial class JoinNoticePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>
    /// Заголовок окна (FTL-ключ или обычный текст).
    /// </summary>
    [DataField(required: true)]
    public string Title = string.Empty;

    /// <summary>
    /// Опциональный подзаголовок под заголовком (RichText / FTL-ключ).
    /// </summary>
    [DataField]
    public string? Subtitle;

    /// <summary>
    /// Основной текст уведомления (RichText / FTL-ключ).
    /// </summary>
    [DataField(required: true)]
    public string Message = string.Empty;

    /// <summary>
    /// Текст опциональной кнопки действия (например, переход в Discord или на форум).
    /// </summary>
    [DataField]
    public string? ActionText;

    /// <summary>
    /// Ссылка, открываемая по нажатию на кнопку действия.
    /// </summary>
    [DataField]
    public string? ActionUrl;

    /// <summary>
    /// Текст кнопки закрытия. Если не указан, используется локализация по умолчанию.
    /// </summary>
    [DataField]
    public string? CloseButtonText;

    /// <summary>
    /// Задержка в секундах до активации кнопки закрытия (0 — без задержки).
    /// </summary>
    [DataField]
    public float CloseDelay;

    /// <summary>
    /// Приоритет показа в очереди входных окон (меньше — раньше).
    /// </summary>
    [DataField]
    public int Priority = 500;

    /// <summary>
    /// В каких состояниях клиента разрешён показ уведомления.
    /// </summary>
    [DataField]
    public JoinNoticeScope Scope = JoinNoticeScope.Lobby;

    /// <summary>
    /// Периодичность показа уведомления одному игроку.
    /// </summary>
    [DataField]
    public JoinNoticeFrequency Frequency = JoinNoticeFrequency.OncePerContent;

    /// <summary>
    /// Показывать ли чекбокс «Не показывать снова» (используется при <see cref="JoinNoticeFrequency.UntilDismissed"/>).
    /// </summary>
    [DataField]
    public bool ShowDontShowAgain;

    /// <summary>
    /// Минимальный общий playtime игрока в минутах (0 — без ограничения).
    /// </summary>
    [DataField]
    public int MinPlaytimeMinutes;

    /// <summary>
    /// Максимальный общий playtime игрока в минутах (0 — без ограничения).
    /// </summary>
    [DataField]
    public int MaxPlaytimeMinutes;
}

/// <summary>
/// Состояния клиента, в которых разрешён показ входного уведомления.
/// </summary>
[Serializable, NetSerializable]
public enum JoinNoticeScope : byte
{
    Lobby,
    Gameplay,
    Any
}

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
