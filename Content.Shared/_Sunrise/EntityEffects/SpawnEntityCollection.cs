using Content.Shared.EntityEffects;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.EntityEffects;

/// <summary>
/// Набор сущностей, которые эффект может создать за одно применение.
/// </summary>
[Prototype]
public sealed partial class EntitySpawnCollectionPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>
    /// Список сущностей и их количества.
    /// </summary>
    [DataField(required: true)]
    public List<EntitySpawnCollectionEntry> Entities = new();

    /// <summary>
    /// Прототипы, из которых система случайно выбирает сущности при спавне.
    /// </summary>
    [DataField]
    public List<EntProtoId> RandomEntities = new();

    /// <summary>
    /// Количество случайных сущностей, создаваемых при применении коллекции.
    /// </summary>
    [DataField]
    public int RandomAmount;
}

/// <summary>
/// Описывает один создаваемый тип сущности и диапазон его количества.
/// </summary>
[DataDefinition]
public sealed partial class EntitySpawnCollectionEntry
{
    /// <summary>
    /// Prototype идентификатор создаваемой сущности.
    /// </summary>
    [DataField(required: true)]
    public EntProtoId Entity;

    /// <summary>
    /// Точное количество, если диапазон не задан.
    /// </summary>
    [DataField]
    public int Amount = 1;

    /// <summary>
    /// Минимальное количество для случайного диапазона.
    /// </summary>
    [DataField]
    public int? MinAmount;

    /// <summary>
    /// Максимальное количество для случайного диапазона.
    /// </summary>
    [DataField]
    public int? MaxAmount;
}

/// <summary>
/// При применении создаёт сущности из указанного набора рядом с целью эффекта.
/// </summary>
public sealed partial class SpawnEntityCollection : EntityEffectBase<SpawnEntityCollection>
{
    [DataField(required: true)]
    public ProtoId<EntitySpawnCollectionPrototype> Collection;
}
