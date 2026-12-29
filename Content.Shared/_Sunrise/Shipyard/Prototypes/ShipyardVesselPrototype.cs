using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom.Prototype.Array;
using Robust.Shared.Utility;

namespace Content.Shared._Sunrise.Shipyard.Prototypes;

/// <summary>
/// Определяет шаттл, доступный для покупки через консоль верфи.
/// </summary>
[Prototype]
public sealed partial class ShipyardVesselPrototype : IPrototype, IInheritingPrototype
{
    /// <inheritdoc />
    [ParentDataField(typeof(AbstractPrototypeIdArraySerializer<ShipyardVesselPrototype>))]
    public string[]? Parents { get; private set; }

    /// <inheritdoc />
    [NeverPushInheritance, AbstractDataField]
    public bool Abstract { get; private set; }

    /// <summary>
    /// Уникальный идентификатор прототипа шаттла.
    /// </summary>
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>
    /// Ключ локализации названия шаттла в консоли верфи.
    /// </summary>
    [DataField(required: true)]
    public LocId Name { get; private set; } = default!;

    /// <summary>
    /// Ключ локализации описания шаттла в консоли верфи.
    /// </summary>
    [DataField]
    public LocId? Description { get; private set; }

    /// <summary>
    /// Стоимость судна в валюте, настроенной на консоли верфи.
    /// </summary>
    [DataField(required: true)]
    public int Price { get; private set; }

    /// <summary>
    /// Максимальная случайная скидка: 0.5 допускает снижение цены до 50%. Ноль отключает скидки.
    /// Скидка разыгрывается с шагом в один процент и действует на одну успешную покупку.
    /// </summary>
    [DataField]
    public float MaxDiscount { get; private set; }

    /// <summary>
    /// Доля цены покупки, возвращаемая при продаже до учёта состояния шаттла.
    /// Если не указана, используется доля возврата из настроек консоли.
    /// </summary>
    [DataField]
    public float? SellRate { get; private set; }

    /// <summary>
    /// Путь к карте грида, загружаемой при покупке шаттла.
    /// </summary>
    [DataField(required: true)]
    public ResPath GridPath { get; private set; } = default!;

    /// <summary>
    /// Группа шаттла, определяющая каталог доступных верфей.
    /// </summary>
    [DataField]
    public string Group { get; private set; } = "station";

    /// <summary>
    /// Поворот грида при загрузке карты шаттла.
    /// </summary>
    [DataField]
    public Angle Rotation { get; private set; } = Angle.Zero;
}
