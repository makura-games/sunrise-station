using Content.Shared.Whitelist;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Turrets;

/// <summary>Настройки временного перехвата турелей, независимые от способа взлома ИИ.</summary>
[Prototype]
public sealed partial class TurretControlPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>Приоритет при нескольких контроллерах в одной области.</summary>
    [DataField]
    public int Priority;

    /// <summary>Какие ИИ могут поддерживать этот контроль из ядра.</summary>
    [DataField]
    public EntityWhitelist? ControllerWhitelist;

    /// <summary>Разрешённые цели; отсутствие списка разрешает все уязвимые живые сущности.</summary>
    [DataField]
    public EntityWhitelist? TargetWhitelist;

    /// <summary>Сущности, по которым запрещено стрелять.</summary>
    [DataField]
    public EntityWhitelist? TargetBlacklist;

    /// <summary>Боеприпас требуемого режима; отсутствие значения сохраняет выбранный режим.</summary>
    [DataField]
    public EntProtoId? FireMode;

    /// <summary>Ключ оформления для GenericVisualizer.</summary>
    [DataField]
    public string VisualStyle = "None";
}
