using Content.Shared.Roles;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.DmArena;

/// <summary>
/// Товар магазина арены. Название и описание берутся из прототипа <see cref="Sprite"/>.
/// </summary>
[DataDefinition, Serializable, NetSerializable]
public sealed partial class DmArenaStoreItem
{
    // Данные товара; правила покупки в DmArenaShop

    /// <summary>
    /// Что выдаётся при покупке.
    /// </summary>
    [DataField(required: true)]
    public ProtoId<StartingGearPrototype> Gear;

    /// <summary>
    /// Раздел магазина.
    /// </summary>
    [DataField(required: true)]
    public LocId Category;

    /// <summary>
    /// Подраздел магазина.
    /// </summary>
    [DataField]
    public LocId? Group;

    /// <summary>
    /// Прототип для иконки, названия и описания.
    /// </summary>
    [DataField(required: true)]
    public EntProtoId Sprite;

    /// <summary>
    /// Цена одной штуки.
    /// </summary>
    [DataField(required: true)]
    public int Cost;

    /// <summary>
    /// Надевать раньше остальных товаров.
    /// </summary>
    [DataField]
    public bool EquipFirst;

    /// <summary>
    /// Предмет выдаётся в руку.
    /// </summary>
    [DataField]
    public bool InHand;

    /// <summary>
    /// Сколько штук можно купить.
    /// </summary>
    [DataField]
    public int MaxCount = 1;

    /// <summary>
    /// Тип патронов этого оружия.
    /// </summary>
    [DataField]
    public string? AmmoType;

    // "base" доступно всегда

    /// <summary>
    /// Тип оружия для патронов; "base" доступны всегда.
    /// </summary>
    [DataField]
    public string? AmmoFor;
}
