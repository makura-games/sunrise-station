using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.JoinNotices;

/// <summary>
/// Прототип окна уведомления об экспериментальном билде.
/// Список нововведений собирается автоматически из прототипов <see cref="ExperimentalBuildFeaturePrototype"/>,
/// у которых указан идентификатор этого уведомления в <see cref="ExperimentalBuildFeaturePrototype.Notice"/>.
/// </summary>
[Prototype]
public sealed partial class ExperimentalBuildNoticePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>
    /// Заголовок в шапке окна. Если не задан, используется <see cref="Title"/>.
    /// </summary>
    [DataField]
    public string? WindowTitle;

    /// <summary>
    /// Большой заголовок сверху окна (FTL-ключ или обычный текст).
    /// </summary>
    [DataField(required: true)]
    public string Title = string.Empty;

    /// <summary>
    /// Описание экспериментального билда в рамочке под заголовком (RichText / FTL-ключ).
    /// </summary>
    [DataField(required: true)]
    public string Description = string.Empty;

    /// <summary>
    /// Задержка в секундах до активации кнопки закрытия (0 — без задержки).
    /// </summary>
    [DataField]
    public float CloseDelay;

    /// <summary>
    /// Периодичность показа окна. По умолчанию показывается при каждом подключении к серверу.
    /// </summary>
    [DataField]
    public JoinNoticeFrequency Frequency = JoinNoticeFrequency.OncePerSession;
}

/// <summary>
/// Прототип отдельной карточки нововведения/механики для окна экспериментального билда.
/// </summary>
[Prototype]
public sealed partial class ExperimentalBuildFeaturePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>
    /// Группа (ID прототипа <see cref="ExperimentalBuildNoticePrototype"/>), к которой относится эта карточка.
    /// </summary>
    [DataField(required: true)]
    public ProtoId<ExperimentalBuildNoticePrototype> Notice;

    /// <summary>
    /// Порядок сортировки карточек в сетке (меньше — раньше; при равенстве сортируется по ID).
    /// </summary>
    [DataField]
    public int Order;

    /// <summary>
    /// Название механики (FTL-ключ или обычный текст).
    /// </summary>
    [DataField(required: true)]
    public string Name = string.Empty;

    /// <summary>
    /// Подробное описание механики, раскрываемое по клику на карточку (RichText / FTL-ключ).
    /// </summary>
    [DataField(required: true)]
    public string Description = string.Empty;

    /// <summary>
    /// Опциональный короткий тег справа от названия (например, «Новое» или «Реворк»).
    /// </summary>
    [DataField]
    public string? Tag;

    /// <summary>
    /// Опциональный цвет вертикальной акцентной полоски справа от карточки.
    /// </summary>
    [DataField]
    public Color? AccentColor;
}
