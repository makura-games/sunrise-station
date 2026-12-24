using Content.Shared._Sunrise.Modsuit.Systems;
using Content.Shared.Inventory;
using Robust.Shared.Audio;
using Robust.Shared.Containers;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Modsuit.Components;

/// <summary>
/// Блок управления модульного костюма: раскладывает детали на владельца, питает их и держит модули.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
[Access(typeof(SharedModsuitSystem))]
public sealed partial class ModsuitComponent : Component
{
    public const string PartContainerId = "modsuit_parts";
    public const string ModuleContainerId = "modsuit_modules";

    /// <summary>
    /// Слоты инвентаря, из которых блок управления может разложить костюм.
    /// </summary>
    [DataField]
    public SlotFlags WornSlots = SlotFlags.BACK;

    /// <summary>
    /// Детали костюма в порядке раскладывания и герметизации.
    /// </summary>
    [DataField(required: true)]
    public List<ModsuitPartEntry> Parts = new();

    /// <summary>
    /// Модули, установленные с завода.
    /// </summary>
    [DataField]
    public List<EntProtoId> StartingModules = new();

    /// <summary>
    /// Суммарная сложность модулей, которую выдерживает костюм.
    /// </summary>
    [DataField, AutoNetworkedField]
    public int MaxComplexity = 15;

    /// <summary>
    /// ID слота ядра в ItemSlots.
    /// </summary>
    [DataField]
    public string CoreSlotId = "modsuit_core";

    /// <summary>
    /// Потребление включённого костюма в ваттах без учёта модулей.
    /// </summary>
    [DataField]
    public float BaseDraw = 0.3f;

    /// <summary>
    /// Время герметизации одной детали.
    /// </summary>
    [DataField]
    public TimeSpan SealDelay = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Множитель скорости владельца, пока детали разложены, а приводы обесточены.
    /// </summary>
    [DataField]
    public float UnpoweredSpeedModifier = 0.8f;

    /// <summary>
    /// Префикс спрайта включённого блока управления на владельце. Без него вид блока не меняется.
    /// </summary>
    [DataField]
    public string? SealedPrefix;

    /// <summary>
    /// Действие, раскладывающее и складывающее детали.
    /// </summary>
    [DataField]
    public EntProtoId DeployAction = "SunriseActionModsuitDeploy";

    /// <summary>
    /// Действие, включающее и выключающее костюм.
    /// </summary>
    [DataField]
    public EntProtoId ActivateAction = "SunriseActionModsuitActivate";

    /// <summary>
    /// Действие, открывающее панель управления.
    /// </summary>
    [DataField]
    public EntProtoId PanelAction = "SunriseActionModsuitPanel";

    /// <summary>
    /// Действие, открывающее круговое меню модулей.
    /// </summary>
    [DataField]
    public EntProtoId QuickMenuAction = "SunriseActionModsuitQuickMenu";

    /// <summary>
    /// Звук раскладывания деталей.
    /// </summary>
    [DataField]
    public SoundSpecifier? DeploySound = new SoundPathSpecifier("/Audio/_Sunrise/Modsuit/modsuit_equipsound.ogg");

    /// <summary>
    /// Звук складывания деталей.
    /// </summary>
    [DataField]
    public SoundSpecifier? RetractSound = new SoundPathSpecifier("/Audio/_Sunrise/Modsuit/modsuit_unequipsound.ogg");

    /// <summary>
    /// Звук герметизации или разгерметизации одной детали.
    /// </summary>
    [DataField]
    public SoundSpecifier? SealSound = new SoundPathSpecifier("/Audio/Mecha/mechmove03.ogg", AudioParams.Default.WithVolume(-6f));

    /// <summary>
    /// Звук завершённого включения.
    /// </summary>
    [DataField]
    public SoundSpecifier? ActivateSound = new SoundPathSpecifier("/Audio/_Sunrise/Mechs/mech_hello.ogg", AudioParams.Default.WithVolume(-6f));

    /// <summary>
    /// Звук аварийного отключения без питания.
    /// </summary>
    [DataField]
    public SoundSpecifier? PowerLossSound = new SoundPathSpecifier("/Audio/Machines/warning_buzzer.ogg", AudioParams.Default.WithVolume(-4f));

    /// <summary>
    /// Звук установки и извлечения модуля.
    /// </summary>
    [DataField]
    public SoundSpecifier? ModuleSound = new SoundPathSpecifier("/Audio/Machines/id_swipe.ogg", AudioParams.Default.WithVolume(-4f));

    /// <summary>
    /// Текущее состояние костюма.
    /// </summary>
    [DataField, AutoNetworkedField]
    public ModsuitState State = ModsuitState.Inactive;

    /// <summary>
    /// Кто носит блок управления в подходящем слоте.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntityUid? Wearer;

    /// <summary>
    /// Созданные детали по слотам инвентаря.
    /// </summary>
    [DataField, AutoNetworkedField]
    public Dictionary<string, EntityUid> PartEntities = new();

    /// <summary>
    /// Сущность действия раскладывания.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntityUid? DeployActionEntity;

    /// <summary>
    /// Сущность действия включения.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntityUid? ActivateActionEntity;

    /// <summary>
    /// Сущность действия открытия панели.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntityUid? PanelActionEntity;

    /// <summary>
    /// Сущность действия открытия кругового меню.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntityUid? QuickMenuActionEntity;

    /// <summary>
    /// Контейнер сложенных деталей.
    /// </summary>
    [ViewVariables]
    public Container PartContainer = default!;

    /// <summary>
    /// Контейнер установленных модулей.
    /// </summary>
    [ViewVariables]
    public Container ModuleContainer = default!;
}

/// <summary>
/// Описание одной детали костюма.
/// </summary>
[DataDefinition]
public sealed partial class ModsuitPartEntry
{
    /// <summary>
    /// Слот инвентаря, в который раскладывается деталь.
    /// </summary>
    [DataField(required: true)]
    public string Slot = default!;

    /// <summary>
    /// Прототип детали.
    /// </summary>
    [DataField(required: true)]
    public EntProtoId Prototype;

    /// <summary>
    /// Слоты, для которых у костюма нет отдельных деталей: их закрывает эта же деталь, и на ней держатся их модули.
    /// </summary>
    [DataField]
    public List<string> Covers = new();
}

/// <summary>
/// Состояния модульного костюма.
/// </summary>
[Serializable, NetSerializable]
public enum ModsuitState : byte
{
    /// <summary>
    /// Костюм выключен, модули обесточены.
    /// </summary>
    Inactive,

    /// <summary>
    /// Детали герметизируются по очереди.
    /// </summary>
    Sealing,

    /// <summary>
    /// Костюм загерметизирован и работает.
    /// </summary>
    Active,

    /// <summary>
    /// Детали разгерметизируются по очереди.
    /// </summary>
    Unsealing,
}
