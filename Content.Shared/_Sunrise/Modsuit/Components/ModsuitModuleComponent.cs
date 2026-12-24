using Content.Shared._Sunrise.Modsuit.Systems;
using Content.Shared.Tag;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Sunrise.Modsuit.Components;

/// <summary>
/// Модуль модульного костюма: общие правила установки, питания и включения.
/// Сам эффект описывают соседние компоненты, которые слушают события модуля.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true), AutoGenerateComponentPause]
[Access(typeof(SharedModsuitSystem))]
public sealed partial class ModsuitModuleComponent : Component
{
    /// <summary>
    /// Способ включения модуля.
    /// </summary>
    [DataField]
    public ModsuitModuleType ModuleType = ModsuitModuleType.Passive;

    /// <summary>
    /// Сколько сложности костюма занимает модуль.
    /// </summary>
    [DataField]
    public int Complexity = 1;

    /// <summary>
    /// Потребление в ваттах, пока включён костюм.
    /// </summary>
    [DataField]
    public float IdleDraw;

    /// <summary>
    /// Дополнительное потребление в ваттах, пока работает сам модуль.
    /// </summary>
    [DataField]
    public float ActiveDraw;

    /// <summary>
    /// Разовый расход в джоулях при включении или применении.
    /// </summary>
    [DataField]
    public float UseCost;

    /// <summary>
    /// Перезарядка между применениями.
    /// </summary>
    [DataField]
    public TimeSpan Cooldown;

    /// <summary>
    /// Можно ли извлечь модуль из костюма.
    /// </summary>
    [DataField]
    public bool Removable = true;

    /// <summary>
    /// Работает ли модуль, пока костюм выключен.
    /// </summary>
    [DataField]
    public bool AllowInactive;

    /// <summary>
    /// Может ли владелец применить модуль, пока он оглушён или связан.
    /// </summary>
    [DataField]
    public bool AllowIncapacitated;

    /// <summary>
    /// Слоты деталей, без которых модуль не работает. Первая деталь несёт эффект модуля, при пустом списке это блок управления.
    /// </summary>
    [DataField]
    public List<string> RequiredParts = new();

    /// <summary>
    /// Метки несовместимости: модули с общей меткой нельзя установить вместе.
    /// </summary>
    [DataField]
    public HashSet<ProtoId<TagPrototype>> Conflicts = new();

    /// <summary>
    /// Действие, которое модуль выдаёт владельцу костюма. Пассивным модулям не выдаётся.
    /// </summary>
    [DataField]
    public EntProtoId Action = "SunriseActionModsuitModule";

    /// <summary>
    /// Слои на владельце, пока модуль не работает.
    /// </summary>
    [DataField]
    public List<PrototypeLayerData> IdleLayers = new();

    /// <summary>
    /// Слои на владельце, пока модуль работает.
    /// </summary>
    [DataField]
    public List<PrototypeLayerData> ActiveLayers = new();

    /// <summary>
    /// Костюм, в который установлен модуль.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntityUid? Modsuit;

    /// <summary>
    /// Работает ли эффект модуля прямо сейчас.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool Enabled;

    /// <summary>
    /// Вынесен ли модуль на панель действий владельца.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool Pinned = true;

    /// <summary>
    /// Время, когда закончится перезарядка.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan NextUse;

    /// <summary>
    /// Сущность действия модуля.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntityUid? ActionEntity;
}

/// <summary>
/// Способы включения модулей.
/// </summary>
public enum ModsuitModuleType : byte
{
    /// <summary>
    /// Работает всё время, пока включён костюм.
    /// </summary>
    Passive,

    /// <summary>
    /// Включается и выключается владельцем.
    /// </summary>
    Toggle,

    /// <summary>
    /// Срабатывает разово.
    /// </summary>
    Usable,

    /// <summary>
    /// Включается как инструмент: одновременно работает только один такой модуль.
    /// </summary>
    Tool,
}
