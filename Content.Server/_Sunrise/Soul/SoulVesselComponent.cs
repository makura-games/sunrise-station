using Content.Shared.Roles;
using Content.Shared.Whitelist;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._Sunrise.Soul;

/// <summary>
/// Допуски к поиску игрока и стиранию разума, а также правила извлечения души из сосуда.
/// Поиск игрока и отображение заполненности обеспечивает ToggleableGhostRole.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class SoulVesselComponent : Component
{
    /// <summary>Когда закончится текущий поиск игрока. null означает, что поиска нет или он не ограничен по времени.</summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan? SearchUntil;

    /// <summary>
    /// Отсрочка для отключившегося игрока, чей разум сейчас в сосуде. По её истечении сосуд ищет ему замену.
    /// null, если игрок вернулся или захвачен подключённым.
    /// </summary>
    [ViewVariables]
    public TimeSpan? OfflineGracePeriod;

    /// <summary>Если включено, поиск замены возможен только после поглощения источника души.</summary>
    [DataField]
    public bool RequireSoulForSearch;

    /// <summary>Роль, которую получает захваченный разум. Игрока с её баном захватить нельзя.</summary>
    [DataField]
    public ProtoId<AntagPrototype>? CaptureRole;

    /// <summary>Поиск невозможен, потому что сосуд ещё не поглотил душу.</summary>
    [DataField]
    public LocId? MissingSoulPopup;

    /// <summary>Длительность поиска игрока. null означает поиск без ограничения по времени.</summary>
    [DataField]
    public TimeSpan? SearchDuration;

    /// <summary>Поиск закончился, никто не откликнулся.</summary>
    [DataField]
    public LocId? SearchExpiredPopup;

    /// <summary>Кто может запускать и останавливать поиск и стирать разум. null допускает всех.</summary>
    [DataField]
    public EntityWhitelist? UserWhitelist;

    /// <summary>Кому управление сосудом запрещено, даже если он подходит под UserWhitelist.</summary>
    [DataField]
    public EntityWhitelist? UserBlacklist;

    /// <summary>Разрешает администратору останавливать поиск и стирать разум в обход списков допуска.</summary>
    [DataField]
    public bool AdminCanManage;

    /// <summary>Пользователь не допущен к сосуду.</summary>
    [DataField]
    public LocId? NotAllowedPopup;

    /// <summary>В сосуде уже есть разум.</summary>
    [DataField]
    public LocId? FullPopup;

    /// <summary>Сосуд уже ищет игрока.</summary>
    [DataField]
    public LocId? SearchingPopup;

    /// <summary>Поиск игрока начат.</summary>
    [DataField]
    public LocId? StartSearchPopup;

    /// <summary>Инструменты для извлечения души. null запрещает извлечение.</summary>
    [DataField]
    public EntityWhitelist? ReleaseToolWhitelist;

    /// <summary>Кто может извлекать душу. null допускает всех.</summary>
    [DataField]
    public EntityWhitelist? ReleaseUserWhitelist;

    /// <summary>Кому извлечение запрещено, даже если он подходит под ReleaseUserWhitelist.</summary>
    [DataField]
    public EntityWhitelist? ReleaseUserBlacklist;

    /// <summary>Длительность извлечения.</summary>
    [DataField]
    public TimeSpan ReleaseDelay = TimeSpan.FromSeconds(4);

    /// <summary>Тело для извлечённого разума. null превращает игрока в призрака.</summary>
    [DataField]
    public EntProtoId? ReleasedBodyPrototype;

    /// <summary>Удаляет сосуд после извлечения души.</summary>
    [DataField]
    public bool DeleteOnRelease;

    /// <summary>Переносит разум при извлечении, даже если игрок сейчас управляет призраком.</summary>
    [DataField]
    public bool ReleaseGhostCheckOverride;

    /// <summary>Звук начала извлечения.</summary>
    [DataField]
    public SoundSpecifier? ReleaseSound;

    /// <summary>Извлекать нечего.</summary>
    [DataField]
    public LocId? ReleaseEmptyPopup;

    /// <summary>Извлечение начато.</summary>
    [DataField]
    public LocId? ReleaseStartPopup;

    /// <summary>Душа извлечена.</summary>
    [DataField]
    public LocId? ReleaseSuccessPopup;

    /// <summary>Извлечение остановило поиск игрока.</summary>
    [DataField]
    public LocId? ReleaseSearchStoppedPopup;
}
