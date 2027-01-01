namespace Content.Client._Sunrise.UserInterface.Systems.JoinWindowQueue;

/// <summary>
/// Стандартные приоритеты очереди входных окон.
/// Меньшее число означает более ранний показ.
/// </summary>
public static class JoinWindowPriority
{
    /// <summary>
    /// Критические уведомления сервера (например, предупреждение об экспериментальном билде).
    /// </summary>
    public const int Critical = 0;

    /// <summary>
    /// Уведомление о сборе данных: показывается сразу после правил.
    /// </summary>
    public const int Privacy = 50;

    /// <summary>
    /// Приглашение в обучение для новых игроков.
    /// </summary>
    public const int Tutorial = 100;

    /// <summary>
    /// Справочник для новичков.
    /// </summary>
    public const int Guidebook = 200;

    /// <summary>
    /// Опросы игроков.
    /// </summary>
    public const int Surveys = 300;

    /// <summary>
    /// Дорожная карта / список изменений.
    /// </summary>
    public const int Roadmap = 400;

    /// <summary>
    /// Объявления сообщества и набор в команду проекта.
    /// </summary>
    public const int Community = 500;

    /// <summary>
    /// Превью спонсорских уровней.
    /// </summary>
    public const int Sponsors = 600;

    /// <summary>
    /// Приоритет по умолчанию для остальных входных окон.
    /// </summary>
    public const int Default = 1000;
}
