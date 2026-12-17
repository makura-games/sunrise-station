using Content.Shared.Maps;
using Content.Shared.Tag;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.WorldConversion;

[Prototype]
public sealed partial class WorldConversionMapPrototype : IPrototype
{
    /// <summary>Схлопывать аномалии без сверхкритического события и выпадения ядра.</summary>
    [DataField]
    public bool CollapseAnomalies;

    /// <summary>Явные исключения из защиты родителей для разрушаемых вариантов; прямую защиту не отменяют.</summary>
    [DataField]
    public HashSet<EntProtoId> ProtectionExceptions = new();

    /// <summary>Приоритет родителей после прямого сопоставления.</summary>
    [DataField]
    public List<EntProtoId> ParentConversionPriority = new();

    /// <summary>Превращения только указанного прототипа, без его потомков.</summary>
    [DataField]
    public Dictionary<EntProtoId, EntProtoId> ExactEntityConversions = new();

    /// <summary>
    /// Прототипы и их потомки, исключённые из повторной конверсии.
    /// </summary>
    [DataField]
    public HashSet<EntProtoId> ProtectedPrototypes = new();

    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>
    /// Тайл пола по умолчанию, в который обращаются обычные тайлы пола.
    /// </summary>
    [DataField]
    public ProtoId<ContentTileDefinition>? DefaultFloorTile;

    /// <summary>
    /// Сопоставление тайлов пола: исходный тайл -> целевой тайл.
    /// </summary>
    [DataField]
    public Dictionary<ProtoId<ContentTileDefinition>, ProtoId<ContentTileDefinition>> TileConversions = new();

    /// <summary>
    /// Сопоставление стен: исходный прототип стены -> целевой прототип стены.
    /// </summary>
    [DataField]
    public Dictionary<EntProtoId, EntProtoId> WallConversions = new();

    /// <summary>
    /// Прямое сопоставление сущностей: исходный прототип сущности -> целевой прототип сущности.
    /// </summary>
    [DataField]
    public Dictionary<EntProtoId, EntProtoId> EntityConversions = new();

    /// <summary>
    /// Резервное сопоставление по тегам: тег сущности -> целевой прототип сущности.
    /// </summary>
    [DataField]
    public Dictionary<ProtoId<TagPrototype>, EntProtoId> TagConversions = new();

    /// <summary>
    /// Вероятность (0..1) обращения подходящего тайла пола за один импульс.
    /// </summary>
    [DataField]
    public float FloorConversionChance = 1f;

    /// <summary>
    /// Вероятность (0..1) обращения подходящей стены за один импульс.
    /// </summary>
    [DataField]
    public float WallConversionChance = 1f;

    /// <summary>
    /// Переопределение вероятности обращения для отдельных прототипов сущностей.
    /// </summary>
    [DataField]
    public Dictionary<EntProtoId, float> EntityConversionChances = new();

    /// <summary>
    /// Прототип визуального эффекта, спавнящегося при конвертации тайла пола.
    /// </summary>
    [DataField]
    public EntProtoId? FloorConvertEffect;

    /// <summary>
    /// Прототип визуального эффекта, спавнящегося при конвертации стены.
    /// </summary>
    [DataField]
    public EntProtoId? WallConvertEffect;

    /// <summary>
    /// Прототип визуального эффекта, спавнящегося при конвертации шлюза.
    /// </summary>
    [DataField]
    public EntProtoId? DoorConvertEffect;

    /// <summary>
    /// Прототип визуального эффекта, спавнящегося при конвертации окна.
    /// </summary>
    [DataField]
    public EntProtoId? WindowConvertEffect;

    /// <summary>
    /// Прототип визуального эффекта по умолчанию для прочих обращённых структур и предметов.
    /// </summary>
    [DataField]
    public EntProtoId? EntityConvertEffect;

    /// <summary>
    /// Удалять ли декали с тайла пола при его обращении в целевой тайл этой карты конверсии.
    /// </summary>
    [DataField]
    public bool ClearDecalsOnFloorConvert = true;
}
