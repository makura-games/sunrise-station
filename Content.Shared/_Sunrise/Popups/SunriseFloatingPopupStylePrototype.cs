using Content.Shared.Damage.Prototypes;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared._Sunrise.Popups;

/// <summary>
/// Оформление числовой плашки; не меняет суммы, получателей и игровую механику источника.
/// </summary>
[Prototype]
public sealed partial class SunriseFloatingPopupStylePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>
    /// Тип урона для автоматического выбора стиля. У лечения, энергии и запасного стиля отсутствует.
    /// </summary>
    [DataField]
    public ProtoId<DamageTypePrototype>? DamageType;

    [DataField]
    public Color AccentColor = Color.LightGray;

    /// <summary>
    /// Готовая иконка; при её отсутствии используется геометрический значок.
    /// </summary>
    [DataField]
    public SpriteSpecifier? Icon;

    [DataField]
    public SunriseFloatingPopupGlyph Glyph;

    /// <summary>
    /// Показывать ли знак «+» перед положительным значением.
    /// </summary>
    [DataField]
    public bool ShowPlusSign = true;

    /// <summary>
    /// Порядок строки внутри одной группы; одинаковые значения дополнительно упорядочиваются по ID типа.
    /// </summary>
    [DataField]
    public int Order;
}

/// <summary>
/// Статические геометрические значки для плашек без отдельной текстуры.
/// </summary>
public enum SunriseFloatingPopupGlyph : byte
{
    None,
    Impact,
    Slash,
    Pierce,
    Flame,
    Snowflake,
    Lightning,
    Poison,
    Radiation,
    Breathing,
    Blood,
    Cell,
    Acid,
    Crack,
    Star,
    Wound,
    Cross,
    Gear,
}
