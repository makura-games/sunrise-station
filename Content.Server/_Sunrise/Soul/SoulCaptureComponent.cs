using Content.Shared.Whitelist;
using Content.Shared._Sunrise.Soul;

namespace Content.Server._Sunrise.Soul;

/// <summary>
/// Правила захвата разума в предмет. Хранение разума обеспечивает MindContainer.
/// </summary>
[RegisterComponent]
public sealed partial class SoulCaptureComponent : Component
{
    /// <summary>Кто может захватывать души этим сосудом.</summary>
    [DataField(required: true)]
    public EntityWhitelist UserWhitelist = new();

    /// <summary>Кому захват запрещён, даже если он подходит под UserWhitelist.</summary>
    [DataField]
    public EntityWhitelist? UserBlacklist;

    /// <summary>Допустимые цели захвата. null допускает любую цель.</summary>
    [DataField]
    public EntityWhitelist? TargetWhitelist;

    /// <summary>Запрещённые цели захвата, в том числе мозг внутри отделённой головы.</summary>
    [DataField]
    public EntityWhitelist? TargetBlacklist;

    /// <summary>Цели, которые считаются мозгом: их состояние не проверяется, а захват длится CaptureBrainTime.</summary>
    [DataField]
    public EntityWhitelist? BrainWhitelist;

    /// <summary>Разрешает захват из тела в критическом состоянии, а не только из мёртвого.</summary>
    [DataField]
    public bool AllowCritical;

    /// <summary>Разрешает захват из отделённой хирургией части тела с мозгом, например из головы.</summary>
    [DataField]
    public bool AllowDetachedBrain;

    /// <summary>Длительность захвата из тела в секундах.</summary>
    [DataField]
    public float CaptureBodyTime = 9f;

    /// <summary>Длительность захвата из мозга в секундах.</summary>
    [DataField]
    public float CaptureBrainTime = 4f;

    /// <summary>Что происходит с целью и её разумом после захвата.</summary>
    [IncludeDataField]
    public SoulConsumptionSettings Consumption = new();

    /// <summary>Пользователь не допущен к захвату.</summary>
    [DataField]
    public LocId? NotAllowedPopup;

    /// <summary>В сосуде уже есть разум.</summary>
    [DataField]
    public LocId? FullPopup;

    /// <summary>Сосуд уже ищет игрока.</summary>
    [DataField]
    public LocId? SearchingPopup;

    /// <summary>Цель ещё жива.</summary>
    [DataField]
    public LocId? TargetAlivePopup;

    /// <summary>У цели нет разума.</summary>
    [DataField]
    public LocId? NoSoulPopup;

    /// <summary>
    /// Разум цели не может попасть в сосуд, например из-за бана роли.
    /// Текст не должен раскрывать настоящую причину.
    /// </summary>
    [DataField]
    public LocId? UnsuitableSoulPopup = "soul-capture-unsuitable-soul";

    /// <summary>Захват начат.</summary>
    [DataField]
    public LocId? StartPopup;

    /// <summary>Захват завершён.</summary>
    [DataField]
    public LocId? SuccessPopup;
}
